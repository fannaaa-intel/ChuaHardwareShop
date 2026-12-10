Option Strict On
Option Explicit On

''' <summary>
''' Purchase requests (Plan.md 8.4 and section 5, links 4–5): manual requests and the ones Inventory raised from
''' Low stock (Manual / Low stock badge). Draft → Submit → Pending; an Admin approves or rejects; an approved PR is
''' converted into purchase orders, one per preferred supplier.
''' </summary>
Public Class ucPurchaseRequests
    Inherits ListPageBase

    Private Shared ReadOnly StatusFilters As String() = {"Open", "Pending", "Approved", "Draft", "Rejected", "Converted", "All statuses"}
    Private Shared ReadOnly StatusValues As String()() = {
        New String() {ProcurementStatus.PrDraft, ProcurementStatus.PrPending, ProcurementStatus.PrApproved},
        New String() {ProcurementStatus.PrPending}, New String() {ProcurementStatus.PrApproved}, New String() {ProcurementStatus.PrDraft},
        New String() {ProcurementStatus.PrRejected}, New String() {ProcurementStatus.PrConverted}, Nothing}

    ''' <summary>Set before opening the page (dashboard KPI) to start on a filter index; consumed on load.</summary>
    Public Shared Property RequestedFilter As Integer?

    Private ReadOnly _service As New ProcurementService()
    Private ReadOnly _search As ModernTextBox
    Private ReadOnly _status As ModernComboBox
    Private ReadOnly _btnReject As Button
    Private ReadOnly _btnApprove As Button
    Private ReadOnly _btnSubmit As Button
    Private ReadOnly _btnConvert As Button
    Private ReadOnly _btnOpen As Button
    Private ReadOnly _btnNew As Button
    Private _selectId As Integer

    Public Sub New()
        _search = AddSearch("Search PR, product, remarks", 215)
        _status = AddFilter(150, StatusFilters)
        _btnReject = AddButton("Reject", False, AddressOf RejectSelected)
        _btnApprove = AddButton("Approve", False, AddressOf ApproveSelected)
        _btnSubmit = AddButton("Submit", False, AddressOf SubmitSelected)
        _btnConvert = AddButton("Convert to PO", False, AddressOf ConvertSelected)
        _btnOpen = AddButton("Open", False, AddressOf OpenSelected)
        _btnNew = AddButton("New request", True, Sub() OpenEditor(Nothing))

        Card.Title = "Purchase requests"
        Card.BadgeColumn = "StatusText"
        Card.BadgeKindResolver = AddressOf ProcurementStatus.BadgeKindFor
        UiHelpers.UseBadgeColumn(Card.Grid, "SourceText", AddressOf ProcurementStatus.BadgeKindFor)
        Card.EmptyMessage = "No purchase requests with this status."
        Dim g = Card.Grid
        UiHelpers.CompactGrid(g)
        UiHelpers.AddColumn(g, "PrNo", "PR", 100)
        UiHelpers.AddColumn(g, "CreatedAt", "Requested", 90, "MMM d, yyyy")
        UiHelpers.AddColumn(g, "SourceText", "Source", 92)
        UiHelpers.AddColumn(g, "RequestedByName", "Requested by", 105)
        UiHelpers.AddColumn(g, "ItemCount", "Items", 52, alignRight:=True)
        UiHelpers.AddColumn(g, "EstimatedTotal", "Est. value", 95, "peso", alignRight:=True)
        UiHelpers.AddColumn(g, "Remarks", "Remarks", 145)
        UiHelpers.AddColumn(g, "DecidedText", "Decided by", 110)
        UiHelpers.AddColumn(g, "PoNos", "Purchase orders", 105)
        UiHelpers.AddColumn(g, "StatusText", "Status", 105)
        AddHandler g.CellToolTipTextNeeded,
            Sub(s, e)
                If e.RowIndex < 0 Then Return
                Dim pr = TryCast(g.Rows(e.RowIndex).DataBoundItem, PurchaseRequest)
                If pr IsNot Nothing Then e.ToolTipText = pr.PrNo & " · " & pr.CreatedAt.ToString("MMM d, yyyy h:mm tt", Globalization.CultureInfo.InvariantCulture) &
                                                         If(pr.Remarks Is Nothing, "", Environment.NewLine & pr.Remarks) &
                                                         If(pr.PoNos Is Nothing, "", Environment.NewLine & pr.PoNos)
            End Sub
    End Sub

    Protected Overrides Sub OnLoad(e As EventArgs)
        If RequestedFilter.HasValue Then
            Dim index = RequestedFilter.Value
            WithoutReload(Sub() _status.SelectedIndex = index)
            RequestedFilter = Nothing
        End If
        If ReadOnlyMode Then
            For Each b In {_btnReject, _btnApprove, _btnSubmit, _btnConvert, _btnNew}
                b.Visible = False
            Next
        End If
        ' Approve / reject: Admin only (Plan.md section 4).
        If Not Session.IsAdmin Then
            _btnApprove.Visible = False
            _btnReject.Visible = False
        End If
        MyBase.OnLoad(e)
    End Sub

    Protected Overrides Function BeginLoad() As Func(Of Action)
        Dim search = _search.Text
        Dim statuses = StatusValues(Math.Max(0, _status.SelectedIndex))
        Dim current = SelectedItem(Of PurchaseRequest)()
        Dim keep = If(_selectId <> 0, _selectId, If(current Is Nothing, 0, current.PrId))
        _selectId = 0
        Return Function()
                   Dim list = _service.GetPurchaseRequests(statuses, search)
                   Return Sub()
                              Card.SetList(list)
                              Dim pending = list.Where(Function(p) p.IsPending).Count()
                              Dim approved = list.Where(Function(p) p.IsApproved).Count()
                              Card.Subtitle = list.Count & " request(s)" &
                                              If(pending > 0, " · " & pending & " waiting for Admin approval", "") &
                                              If(approved > 0, " · " & approved & " approved, ready to convert", "")
                              If keep <> 0 Then SelectWhere(Of PurchaseRequest)(Function(p) p.PrId = keep)
                          End Sub
               End Function
    End Function

    Protected Overrides Sub OnSelectionChanged()
        Dim pr = SelectedItem(Of PurchaseRequest)()
        _btnOpen.Enabled = pr IsNot Nothing
        _btnSubmit.Enabled = pr IsNot Nothing AndAlso pr.IsDraft
        _btnApprove.Enabled = pr IsNot Nothing AndAlso pr.IsPending
        _btnReject.Enabled = pr IsNot Nothing AndAlso pr.IsPending
        _btnConvert.Enabled = pr IsNot Nothing AndAlso pr.IsApproved
    End Sub

    Protected Overrides Sub OnRowActivated()
        OpenSelected()
    End Sub

    Private Async Function LoadFull(prId As Integer) As Task(Of PurchaseRequest)
        UseWaitCursor = True
        Try
            Dim pr = Await Task.Run(Function() _service.GetPurchaseRequest(prId))
            If pr Is Nothing Then UiHelpers.ShowWarning("This purchase request no longer exists.")
            Return pr
        Catch ex As Exception
            UiHelpers.ShowFailure("The purchase request could not be loaded.", ex)
            Return Nothing
        Finally
            UseWaitCursor = False
        End Try
    End Function

    Private Async Sub OpenSelected()
        Dim row = SelectedItem(Of PurchaseRequest)()
        If row Is Nothing Then Return
        Dim pr = Await LoadFull(row.PrId)
        If pr Is Nothing OrElse IsDisposed Then Return
        OpenEditor(pr)
    End Sub

    Private Async Sub OpenEditor(pr As PurchaseRequest)
        Dim products As List(Of Product)
        UseWaitCursor = True
        Try
            products = Await Task.Run(Function() _service.GetProductPicker())
        Catch ex As Exception
            UseWaitCursor = False
            UiHelpers.ShowFailure("The product list could not be loaded.", ex)
            Return
        End Try
        UseWaitCursor = False
        If IsDisposed Then Return

        Dim canEdit = Not ReadOnlyMode AndAlso (pr Is Nothing OrElse pr.IsDraft)
        Using dlg As New frmPurchaseRequestEdit(_service, pr, products, canEdit)
            If dlg.ShowDialog(OwnerWindow) <> DialogResult.OK OrElse dlg.Saved Is Nothing Then Return
            _selectId = dlg.Saved.PrId
            If _status.SelectedIndex <> 0 AndAlso _status.SelectedIndex <> 6 Then WithoutReload(Sub() _status.SelectedIndex = 0)
            UiHelpers.ShowInfo(dlg.Saved.PrNo & If(dlg.Saved.Status = ProcurementStatus.PrPending,
                                                    " was sent for Admin approval.", " was saved as a draft. Submit it when it is complete."))
            ReloadData(quiet:=True)
        End Using
    End Sub

    Private Async Sub SubmitSelected()
        Dim pr = SelectedItem(Of PurchaseRequest)()
        If pr Is Nothing OrElse Not pr.IsDraft Then Return
        If Not UiHelpers.Confirm("Submit " & pr.PrNo & " (" & pr.ItemCount & " item(s), est. " & UiHelpers.FormatPeso(pr.EstimatedTotal) &
                                 ") for Admin approval?" & Environment.NewLine & "It can no longer be edited after that.") Then Return
        _selectId = pr.PrId
        Await RunWriteAsync(Sub() _service.SubmitPurchaseRequest(pr.PrId), "The request was not submitted.",
                            Function() pr.PrNo & " is now Pending.")
    End Sub

    Private Async Sub ApproveSelected()
        Dim row = SelectedItem(Of PurchaseRequest)()
        If row Is Nothing OrElse Not row.IsPending Then Return
        Dim pr = Await LoadFull(row.PrId)
        If pr Is Nothing OrElse IsDisposed Then Return
        Dim lines = String.Join(Environment.NewLine, pr.Items.Take(12).Select(
            Function(i) "• " & UiHelpers.FormatQty(i.QtyRequested) & " " & i.Unit & "  " & i.ProductName & "  (stock " & UiHelpers.FormatQty(i.StockNow) & ")"))
        If pr.Items.Count > 12 Then lines &= Environment.NewLine & "… and " & (pr.Items.Count - 12) & " more"
        If Not UiHelpers.Confirm("Approve " & pr.PrNo & " (" & pr.SourceText & ")?" & Environment.NewLine & Environment.NewLine & lines &
                                 Environment.NewLine & Environment.NewLine & "Estimated value: " & UiHelpers.FormatPeso(pr.EstimatedTotal)) Then Return
        _selectId = pr.PrId
        Await RunWriteAsync(Sub() _service.ApprovePurchaseRequest(pr.PrId), "The request was not approved.",
                            Function() pr.PrNo & " is approved. Procurement can now convert it to purchase orders.")
    End Sub

    Private Sub RejectSelected()
        Dim pr = SelectedItem(Of PurchaseRequest)()
        If pr Is Nothing OrElse Not pr.IsPending Then Return
        Dim prId = pr.PrId
        Using dlg As New frmReasonPrompt("Reject " & pr.PrNo, pr.ItemCount & " item(s) · requested by " & pr.RequestedByName, "Reject request",
                                         "e.g. Enough stock in the bodega; order next month", "The requester sees the reason in the remarks.",
                                         Sub(reason) _service.RejectPurchaseRequest(prId, reason))
            If dlg.ShowDialog(OwnerWindow) <> DialogResult.OK Then Return
        End Using
        _selectId = prId
        ReloadData(quiet:=True)
    End Sub

    Private Async Sub ConvertSelected()
        Dim row = SelectedItem(Of PurchaseRequest)()
        If row Is Nothing OrElse Not row.IsApproved Then Return
        Dim pr = Await LoadFull(row.PrId)
        If pr Is Nothing OrElse IsDisposed Then Return
        Dim preview As List(Of ConvertPreviewLine)
        Dim suppliers As List(Of LookupItem)
        UseWaitCursor = True
        Try
            preview = Await Task.Run(Function() _service.PreviewConversion(pr.PrId, Nothing))
            suppliers = Await Task.Run(Function() _service.GetSupplierLookups())
        Catch ex As Exception
            UseWaitCursor = False
            UiHelpers.ShowFailure("The conversion could not be prepared.", ex)
            Return
        End Try
        UseWaitCursor = False
        If IsDisposed Then Return

        Using dlg As New frmConvertPr(_service, pr, preview, suppliers)
            If dlg.ShowDialog(OwnerWindow) <> DialogResult.OK OrElse dlg.Result Is Nothing Then Return
            Dim r = dlg.Result
            UiHelpers.ShowInfo(r.PrNo & " was converted into " & r.Orders.Count & " purchase order(s):" & Environment.NewLine & Environment.NewLine &
                               String.Join(Environment.NewLine, r.Orders.Select(Function(o) "• " & o.PoNo & "  " & o.SupplierName & "  ·  " &
                                                                                o.ItemCount & " item(s)  ·  " & UiHelpers.FormatPeso(o.Total))) &
                               Environment.NewLine & Environment.NewLine & "Open Purchase orders to review, approve and print them.")
            _selectId = pr.PrId
            ReloadData(quiet:=True)
        End Using
    End Sub

End Class
