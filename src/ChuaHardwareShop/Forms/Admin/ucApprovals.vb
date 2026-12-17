Option Strict On
Option Explicit On

''' <summary>
''' Approvals inbox (Plan.md 8.1; section 5 rows 2, 4–5): purchase requests, purchase orders and stock adjustments waiting for
''' an Admin, one tab each with its count, plus sale voids of the last 30 days for review (they were already authorized
''' with an Admin PIN at the counter, so that tab has no Approve / Reject; double-click opens the sale). Approve or reject opens <see cref="frmApprovalDecision"/> with the lines and a
''' remarks box (optional to approve, required to reject). Decisions run through the owning module's service, so the
''' header bell and the other pages see them at once.
''' </summary>
Public Class ucApprovals
    Inherits ListPageBase

    Private Shared ReadOnly TabNames As String() = {"Purchase requests", "Purchase orders", "Stock adjustments", "Sale voids"}

    ''' <summary>Set before navigating here to open a tab; Nothing = the first tab with something waiting.</summary>
    Public Shared Property RequestedTab As ApprovalKind?

    Private ReadOnly _service As New AdminService()
    Private ReadOnly _tabs As New ChipGroup With {.Margin = New Padding(0, 10, 8, 0)}
    Private ReadOnly _btnReject As Button
    Private ReadOnly _btnApprove As Button
    Private ReadOnly _lists As New Dictionary(Of ApprovalKind, List(Of ApprovalItem))
    Private _chipsReady As Boolean
    Private _updatingTabs As Boolean
    Private _selectId As Integer

    Public Sub New()
        _tabs.SetItems(TabNames)
        Filters.Controls.Add(_tabs)
        AddHandler _tabs.SelectedIndexChanged,
            Sub(s, e)
                If Not _updatingTabs Then ShowTab()
            End Sub

        _btnReject = AddButton("Reject", False, Sub() Decide(False))
        _btnApprove = AddButton("Approve", True, Sub() Decide(True))

        Card.Title = TabNames(0)
        Card.EmptyMessage = "Nothing is waiting for approval."
        Dim g = Card.Grid
        UiHelpers.AddColumn(g, "DocumentNo", "Document", 105)
        UiHelpers.AddColumn(g, "Subject", "Details", 230)
        UiHelpers.AddColumn(g, "RequestedBy", "Requested by", 130)
        UiHelpers.AddColumn(g, "RequestedAt", "Requested", 135, "date")
        UiHelpers.AddColumn(g, "AgeText", "Waiting", 80)
        UiHelpers.AddColumn(g, "Amount", "Amount", 95, "peso", alignRight:=True)
        UiHelpers.AddColumn(g, "Remarks", "Remarks / reason", 230)

        Card.Preview.Icon = Icons.Approvals
        Card.Preview.Actions.Add(New PreviewAction("Open sale", Sub(o) frmSaleDetails.ShowFor(OwnerWindow, DirectCast(o, ApprovalItem).Id),
                                                   primary:=True, isAvailable:=Function(o) DirectCast(o, ApprovalItem).Kind = ApprovalKind.SaleVoid))
        Card.Preview.Actions.Add(New PreviewAction("Reject", Sub(o) Decide(False), danger:=True,
                                                   isAvailable:=Function(o) IsDecision(DirectCast(o, ApprovalItem).Kind) AndAlso Not ReadOnlyMode))
        Card.Preview.Actions.Add(New PreviewAction("Approve", Sub(o) Decide(True), primary:=True,
                                                   isAvailable:=Function(o) IsDecision(DirectCast(o, ApprovalItem).Kind) AndAlso Not ReadOnlyMode))
    End Sub

    Protected Overrides Sub OnLoad(e As EventArgs)
        If RequestedTab.HasValue Then
            WithTabsQuiet(Sub() _tabs.SelectedIndex = CInt(RequestedTab.Value))
            _chipsReady = True
            RequestedTab = Nothing
        End If
        MyBase.OnLoad(e)
    End Sub

    Private ReadOnly Property CurrentKind As ApprovalKind
        Get
            Return CType(Math.Max(0, _tabs.SelectedIndex), ApprovalKind)
        End Get
    End Property

    Private Sub WithTabsQuiet(change As Action)
        _updatingTabs = True
        Try
            change()
        Finally
            _updatingTabs = False
        End Try
    End Sub

    ''' <summary>Loads all four lists (they are short), so every tab shows its count.</summary>
    Protected Overrides Function BeginLoad() As Func(Of Action)
        Dim current = SelectedItem(Of ApprovalItem)()
        Dim keep = If(_selectId <> 0, _selectId, If(current Is Nothing, 0, current.Id))
        _selectId = 0
        Return Function()
                   Dim loaded As New Dictionary(Of ApprovalKind, List(Of ApprovalItem))
                   For Each k In {ApprovalKind.PurchaseRequest, ApprovalKind.PurchaseOrder, ApprovalKind.StockAdjustment, ApprovalKind.SaleVoid}
                       loaded(k) = _service.GetPendingApprovals(k)
                   Next
                   Return Sub()
                              _lists.Clear()
                              For Each kv In loaded
                                  _lists(kv.Key) = kv.Value
                              Next
                              UpdateTabs()
                              ShowTab()
                              If keep <> 0 Then SelectWhere(Of ApprovalItem)(Function(a) a.Id = keep)
                          End Sub
               End Function
    End Function

    Private Sub UpdateTabs()
        Dim index = _tabs.SelectedIndex
        If Not _chipsReady Then
            ' First load without a requested tab: open the first tab that has something waiting.
            Dim firstBusy = Enumerable.Range(0, TabNames.Length).FirstOrDefault(Function(i) IsDecision(CType(i, ApprovalKind)) AndAlso _lists(CType(i, ApprovalKind)).Count > 0)
            index = firstBusy
            _chipsReady = True
        End If
        Dim labels = Enumerable.Range(0, TabNames.Length).Select(
            Function(i)
                Dim n = _lists(CType(i, ApprovalKind)).Count
                Return If(n > 0 AndAlso IsDecision(CType(i, ApprovalKind)), TabNames(i) & "  " & n, TabNames(i))
            End Function).ToArray()
        WithTabsQuiet(Sub()
                          _tabs.SetItems(labels)
                          _tabs.SelectedIndex = Math.Max(0, index)
                      End Sub)
    End Sub

    Private Sub ShowTab()
        Dim kind = CurrentKind
        Dim list As List(Of ApprovalItem) = Nothing
        If Not _lists.TryGetValue(kind, list) Then Return
        Card.Title = TabNames(CInt(kind))
        Card.SetList(list)
        Dim total = _lists.Where(Function(kv) IsDecision(kv.Key)).Sum(Function(kv) kv.Value.Count)
        Dim waiting = If(IsDecision(kind), list.Count, 0)
        If IsDecision(kind) Then
            Card.Subtitle = If(list.Count = 0, "Nothing waiting here", list.Count & " waiting, oldest first")
        Else
            Card.Subtitle = list.Count & " in the last " & AdminService.VoidReviewDays & " days · authorized with an Admin PIN, for review"
        End If
        If total > waiting Then Card.Subtitle &= " · " & total & " waiting in all tabs"
        Card.Grid.Columns("Amount").Visible = kind <> ApprovalKind.StockAdjustment
        Card.Grid.Columns("RequestedBy").HeaderText = If(kind = ApprovalKind.SaleVoid, "Cashier", "Requested by")
        Card.Grid.Columns("RequestedAt").HeaderText = If(kind = ApprovalKind.SaleVoid, "Sale date", "Requested")
        Card.Grid.Columns("AgeText").HeaderText = If(kind = ApprovalKind.SaleVoid, "Age", "Waiting")
        Card.EmptyMessage = Choose(kind, "No purchase requests are waiting for approval.",
                                         "No purchase orders are waiting for approval.",
                                         "No stock adjustments are waiting for approval.",
                                         "No sales were voided in the last " & AdminService.VoidReviewDays & " days.")
        _btnApprove.Visible = IsDecision(kind)
        _btnReject.Visible = IsDecision(kind)
        OnSelectionChanged()
    End Sub

    Private Shared Function Choose(kind As ApprovalKind, pr As String, po As String, adj As String, void As String) As String
        Select Case kind
            Case ApprovalKind.PurchaseRequest : Return pr
            Case ApprovalKind.PurchaseOrder : Return po
            Case ApprovalKind.SaleVoid : Return void
            Case Else : Return adj
        End Select
    End Function

    ''' <summary>False for the review-only Sale voids tab.</summary>
    Private Shared Function IsDecision(kind As ApprovalKind) As Boolean
        Return kind <> ApprovalKind.SaleVoid
    End Function

    Protected Overrides Sub OnSelectionChanged()
        Dim item = SelectedItem(Of ApprovalItem)()
        Dim canDecide = item IsNot Nothing AndAlso IsDecision(item.Kind)
        _btnApprove.Enabled = canDecide
        _btnReject.Enabled = canDecide
    End Sub


    Private Async Sub Decide(approve As Boolean)
        Dim item = SelectedItem(Of ApprovalItem)()
        If item Is Nothing OrElse Not IsDecision(item.Kind) Then Return
        Dim details As ApprovalDetails
        UseWaitCursor = True
        Try
            details = Await Task.Run(Function() _service.GetApprovalDetails(item.Kind, item.Id))
        Catch ex As Exception
            UseWaitCursor = False
            UiHelpers.ShowFailure("The item could not be opened.", ex)
            ReloadData(quiet:=True)
            Return
        End Try
        UseWaitCursor = False
        If IsDisposed Then Return

        Using dlg As New frmApprovalDecision(_service, details, approve)
            If dlg.ShowDialog(OwnerWindow) <> DialogResult.OK Then Return
            UiHelpers.ShowSuccess(item.DocumentNo & If(dlg.Approved, " was approved.", " was rejected.") & NextStep(item.Kind, dlg.Approved))
        End Using
        ReloadData(quiet:=True)
    End Sub

    Private Shared Function NextStep(kind As ApprovalKind, approved As Boolean) As String
        Dim nl = Environment.NewLine & Environment.NewLine
        Select Case kind
            Case ApprovalKind.PurchaseRequest
                Return If(approved, nl & "Procurement can now convert it to purchase orders.", "")
            Case ApprovalKind.PurchaseOrder
                Return If(approved, nl & "Procurement can print it and send it to the supplier.", nl & "It went back to Draft for Procurement to fix and resubmit.")
            Case Else
                Return If(approved, nl & "The stock was updated.", nl & "The stock did not change.")
        End Select
    End Function

End Class
