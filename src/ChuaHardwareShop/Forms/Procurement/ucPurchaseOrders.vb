Option Strict On
Option Explicit On

''' <summary>
''' Purchase orders (Plan.md 8.4): created from approved PRs or directly; Draft → Submit → For approval → Approve
''' (Admin) → Approved; print the PO for the supplier; cancel before anything is received.
''' </summary>
Public Class ucPurchaseOrders
    Inherits ListPageBase

    Private Shared ReadOnly StatusFilters As String() = {"Open", "For approval", "Draft", "Approved", "Partially received", "Received", "Cancelled", "All statuses"}
    Private Shared ReadOnly StatusValues As String()() = {
        ProcurementStatus.OpenPoStatuses,
        New String() {ProcurementStatus.PoForApproval}, New String() {ProcurementStatus.PoDraft}, New String() {ProcurementStatus.PoApproved},
        New String() {ProcurementStatus.PoPartiallyReceived}, New String() {ProcurementStatus.PoReceived}, New String() {ProcurementStatus.PoCancelled},
        Nothing}

    ''' <summary>Set before opening the page (dashboard) to start on a filter index; consumed on load.</summary>
    Public Shared Property RequestedFilter As Integer?

    ''' <summary>Set before opening the page (dashboard) to open one PO right away; consumed on load.</summary>
    Public Shared Property RequestedPoId As Integer?

    Private ReadOnly _service As New ProcurementService()
    Private ReadOnly _search As ModernTextBox
    Private ReadOnly _status As ModernComboBox
    Private ReadOnly _supplier As ModernComboBox
    Private ReadOnly _btnCancel As Button
    Private ReadOnly _btnApprove As Button
    Private ReadOnly _btnSubmit As Button
    Private ReadOnly _btnPrint As Button
    Private ReadOnly _btnOpen As Button
    Private ReadOnly _btnNew As Button
    Private _selectId As Integer

    Public Sub New()
        _search = AddSearch("Search PO, PR, supplier or product", 260)
        _status = AddFilter(170, StatusFilters)
        _supplier = AddFilter(210, New LookupItem(0, "All suppliers"))
        _btnCancel = AddButton("Cancel PO", False, AddressOf CancelSelected)
        _btnApprove = AddButton("Approve", False, AddressOf ApproveSelected)
        _btnSubmit = AddButton("Submit", False, AddressOf SubmitSelected)
        _btnPrint = AddButton("Print", False, AddressOf PrintSelected)
        _btnOpen = AddButton("Open", False, AddressOf OpenSelected)
        _btnNew = AddButton("New PO", True, Sub() OpenEditor(Nothing))

        Card.Title = "Purchase orders"
        Card.BadgeColumn = "StatusText"
        Card.BadgeKindResolver = AddressOf ProcurementStatus.BadgeKindFor
        Card.EmptyMessage = "No purchase orders with this status."
        Dim g = Card.Grid
        UiHelpers.CompactGrid(g)
        UiHelpers.AddColumn(g, "PoNo", "PO", 100)
        UiHelpers.AddColumn(g, "OrderDate", "Ordered", 90, "MMM d, yyyy")
        UiHelpers.AddColumn(g, "SupplierName", "Supplier", 170)
        UiHelpers.AddColumn(g, "PrNo", "From PR", 100)
        UiHelpers.AddColumn(g, "ExpectedDate", "Expected", 92, "MMM d, yyyy")
        UiHelpers.AddColumn(g, "ItemCount", "Lines", 45, alignRight:=True)
        UiHelpers.AddColumn(g, "TotalAmount", "Total", 100, "peso", alignRight:=True)
        UiHelpers.AddColumn(g, "ReceivedText", "Received", 68, alignRight:=True)
        UiHelpers.AddColumn(g, "ApprovedByName", "Approved by", 110)
        UiHelpers.AddColumn(g, "StatusText", "Status", 150)
        UiHelpers.AddColumn(g, "Remarks", "Remarks", 160)
        AddHandler g.CellToolTipTextNeeded,
            Sub(s, e)
                If e.RowIndex < 0 Then Return
                Dim po = TryCast(g.Rows(e.RowIndex).DataBoundItem, PurchaseOrder)
                If po IsNot Nothing Then e.ToolTipText = po.PoNo & " · created by " & po.CreatedByName & " · " & po.SupplierName
            End Sub
        AddHandler g.CellFormatting,
            Sub(s, e)
                If e.RowIndex < 0 OrElse e.ColumnIndex < 0 OrElse g.Columns(e.ColumnIndex).Name <> "ExpectedDate" Then Return
                Dim po = TryCast(g.Rows(e.RowIndex).DataBoundItem, PurchaseOrder)
                If po IsNot Nothing AndAlso po.IsOverdue Then
                    e.CellStyle.ForeColor = Theme.Danger
                    e.CellStyle.SelectionForeColor = Theme.Danger
                End If
            End Sub
    End Sub

    Protected Overrides Sub OnLoad(e As EventArgs)
        If RequestedFilter.HasValue Then
            Dim index = RequestedFilter.Value
            WithoutReload(Sub() _status.SelectedIndex = index)
            RequestedFilter = Nothing
        End If
        If ReadOnlyMode Then
            For Each b In {_btnCancel, _btnApprove, _btnSubmit, _btnNew}
                b.Visible = False
            Next
        End If
        If Not Session.IsAdmin Then _btnApprove.Visible = False
        MyBase.OnLoad(e)
        LoadSuppliers()
        Dim requested = RequestedPoId
        RequestedPoId = Nothing
        If requested.HasValue Then OpenPo(requested.Value)
    End Sub

    Private Async Sub LoadSuppliers()
        Try
            Dim list = Await Task.Run(Function() _service.GetSupplierLookups())
            If IsDisposed Then Return
            Dim items As New List(Of LookupItem) From {New LookupItem(0, "All suppliers")}
            items.AddRange(list)
            WithoutReload(Sub() _supplier.SetItems(items, 0))
        Catch ex As Exception
            ' The filter keeps "All suppliers"; the list itself still loads.
            Trace.TraceWarning("Supplier filter: " & ex.Message)
        End Try
    End Sub

    Protected Overrides Function BeginLoad() As Func(Of Action)
        Dim search = _search.Text
        Dim statuses = StatusValues(Math.Max(0, _status.SelectedIndex))
        Dim sup = TryCast(_supplier.SelectedItem, LookupItem)
        Dim supplierId = If(sup Is Nothing OrElse sup.Id = 0, CType(Nothing, Integer?), sup.Id)
        Dim current = SelectedItem(Of PurchaseOrder)()
        Dim keep = If(_selectId <> 0, _selectId, If(current Is Nothing, 0, current.PoId))
        _selectId = 0
        Return Function()
                   Dim list = _service.GetPurchaseOrders(statuses, supplierId, search)
                   Return Sub()
                              Card.SetList(list)
                              Dim forApproval = list.Where(Function(p) p.IsForApproval).Count()
                              Dim overdue = list.Where(Function(p) p.IsOverdue).Count()
                              Card.Subtitle = list.Count & " PO(s) · " & UiHelpers.FormatPeso(list.Where(Function(p) p.Status <> ProcurementStatus.PoCancelled).Sum(Function(p) p.TotalAmount), 0) &
                                              If(forApproval > 0, " · " & forApproval & " waiting for Admin approval", "") &
                                              If(overdue > 0, " · " & overdue & " overdue", "")
                              If keep <> 0 Then SelectWhere(Of PurchaseOrder)(Function(p) p.PoId = keep)
                          End Sub
               End Function
    End Function

    Protected Overrides Sub OnSelectionChanged()
        Dim po = SelectedItem(Of PurchaseOrder)()
        _btnOpen.Enabled = po IsNot Nothing
        _btnSubmit.Enabled = po IsNot Nothing AndAlso po.IsDraft
        _btnApprove.Enabled = po IsNot Nothing AndAlso po.IsForApproval
        _btnPrint.Enabled = po IsNot Nothing AndAlso po.CanPrint
        _btnCancel.Enabled = po IsNot Nothing AndAlso po.CanCancel AndAlso (po.Status <> ProcurementStatus.PoApproved OrElse Session.IsAdmin)
    End Sub

    Protected Overrides Sub OnRowActivated()
        OpenSelected()
    End Sub

    Private Async Function LoadFull(poId As Integer) As Task(Of PurchaseOrder)
        UseWaitCursor = True
        Try
            Dim po = Await Task.Run(Function() _service.GetPurchaseOrder(poId))
            If po Is Nothing Then UiHelpers.ShowWarning("This purchase order no longer exists.")
            Return po
        Catch ex As Exception
            UiHelpers.ShowFailure("The purchase order could not be loaded.", ex)
            Return Nothing
        Finally
            UseWaitCursor = False
        End Try
    End Function

    Private Sub OpenSelected()
        Dim row = SelectedItem(Of PurchaseOrder)()
        If row IsNot Nothing Then OpenPo(row.PoId)
    End Sub

    Private Async Sub OpenPo(poId As Integer)
        Dim po = Await LoadFull(poId)
        If po Is Nothing OrElse IsDisposed Then Return
        OpenEditor(po)
    End Sub

    Private Async Sub OpenEditor(po As PurchaseOrder)
        Dim products As List(Of Product) = Nothing
        Dim suppliers As List(Of LookupItem) = Nothing
        UseWaitCursor = True
        Try
            Await Task.Run(Sub()
                               products = _service.GetProductPicker()
                               suppliers = _service.GetSupplierLookups(If(po Is Nothing, CType(Nothing, Integer?), po.SupplierId))
                           End Sub)
        Catch ex As Exception
            UseWaitCursor = False
            UiHelpers.ShowFailure("The purchase order could not be opened.", ex)
            Return
        End Try
        UseWaitCursor = False
        If IsDisposed Then Return

        Dim canEdit = Not ReadOnlyMode AndAlso (po Is Nothing OrElse po.IsDraft)
        Using dlg As New frmPurchaseOrderEdit(_service, po, products, suppliers, canEdit)
            Dim result = dlg.ShowDialog(OwnerWindow)
            If dlg.Saved IsNot Nothing Then
                _selectId = dlg.Saved.PoId
                If _status.SelectedIndex <> 0 AndAlso _status.SelectedIndex <> 7 Then WithoutReload(Sub() _status.SelectedIndex = 0)
                UiHelpers.ShowInfo(dlg.Saved.PoNo & " (" & dlg.Saved.SupplierName & ", " & UiHelpers.FormatPeso(dlg.Saved.TotalAmount) & ") " &
                                   If(dlg.Saved.IsForApproval, "was sent for Admin approval.", "was saved as a draft."))
                ReloadData(quiet:=True)
            ElseIf result = DialogResult.OK OrElse dlg.Changed Then
                ReloadData(quiet:=True)
            End If
        End Using
    End Sub

    Private Async Sub SubmitSelected()
        Dim po = SelectedItem(Of PurchaseOrder)()
        If po Is Nothing OrElse Not po.IsDraft Then Return
        If Not UiHelpers.Confirm("Submit " & po.PoNo & " (" & po.SupplierName & ", " & UiHelpers.FormatPeso(po.TotalAmount) & ") for Admin approval?" &
                                 Environment.NewLine & "It can no longer be edited after that.") Then Return
        _selectId = po.PoId
        Await RunWriteAsync(Sub() _service.SubmitPurchaseOrder(po.PoId), "The purchase order was not submitted.",
                            Function() po.PoNo & " is now waiting for Admin approval.")
    End Sub

    Private Async Sub ApproveSelected()
        Dim row = SelectedItem(Of PurchaseOrder)()
        If row Is Nothing OrElse Not row.IsForApproval Then Return
        Dim po = Await LoadFull(row.PoId)
        If po Is Nothing OrElse IsDisposed Then Return
        Dim lines = String.Join(Environment.NewLine, po.Items.Take(12).Select(
            Function(i) "• " & UiHelpers.FormatQty(i.QtyOrdered) & " " & i.Unit & "  " & i.ProductName & "  @ " & UiHelpers.FormatPeso(i.UnitCost)))
        If po.Items.Count > 12 Then lines &= Environment.NewLine & "… and " & (po.Items.Count - 12) & " more"
        If Not UiHelpers.Confirm("Approve " & po.PoNo & " for " & po.SupplierName & "?" & Environment.NewLine & Environment.NewLine & lines &
                                 Environment.NewLine & Environment.NewLine & "Total: " & UiHelpers.FormatPeso(po.TotalAmount)) Then Return
        _selectId = po.PoId
        If Await RunWriteAsync(Sub() _service.ApprovePurchaseOrder(po.PoId), "The purchase order was not approved.") Then
            If UiHelpers.Confirm(po.PoNo & " is approved. Print it for the supplier now?") Then
                Dim approved = Await LoadFull(po.PoId)
                If approved IsNot Nothing AndAlso Not IsDisposed Then PrintPo(approved)
            End If
        End If
    End Sub

    Private Sub CancelSelected()
        Dim po = SelectedItem(Of PurchaseOrder)()
        If po Is Nothing OrElse Not po.CanCancel Then Return
        Dim poId = po.PoId
        Using dlg As New frmReasonPrompt("Cancel " & po.PoNo, po.SupplierName & " · " & UiHelpers.FormatPeso(po.TotalAmount) & " · " & po.StatusText,
                                         "Cancel purchase order", "e.g. Supplier out of stock; ordering elsewhere",
                                         If(po.Status = ProcurementStatus.PoApproved, "This PO is approved and may already be with the supplier. Tell them it is cancelled.", ""),
                                         Sub(reason) _service.CancelPurchaseOrder(poId, reason))
            If dlg.ShowDialog(OwnerWindow) <> DialogResult.OK Then Return
        End Using
        _selectId = poId
        ReloadData(quiet:=True)
    End Sub

    Private Async Sub PrintSelected()
        Dim row = SelectedItem(Of PurchaseOrder)()
        If row Is Nothing OrElse Not row.CanPrint Then Return
        Dim po = Await LoadFull(row.PoId)
        If po Is Nothing OrElse IsDisposed Then Return
        PrintPo(po)
    End Sub

    Private Sub PrintPo(po As PurchaseOrder)
        Try
            _service.LogPrint(po)
            PurchaseOrderPrinter.ShowPreview(po, OwnerWindow)
        Catch ex As Exception
            UiHelpers.ShowFailure("The purchase order could not be printed.", ex)
        End Try
    End Sub

End Class
