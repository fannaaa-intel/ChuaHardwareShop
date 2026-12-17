Option Strict On
Option Explicit On

''' <summary>
''' Stock adjustment (Plan.md 8.3): adjustments and physical counts are requested as Pending; an Admin
''' approves (stock posts through StockService as ADJUST_IN / ADJUST_OUT) or rejects them.
''' </summary>
Public Class ucStockAdjust
    Inherits ListPageBase

    Private Shared ReadOnly StatusFilters As String() = {"Pending", "Approved", "Rejected", "All statuses"}

    Private ReadOnly _service As New InventoryService()
    Private ReadOnly _search As ModernTextBox
    Private ReadOnly _status As ModernComboBox
    Private ReadOnly _btnApprove As Button
    Private ReadOnly _btnReject As Button
    Private ReadOnly _btnCount As Button
    Private ReadOnly _btnNew As Button
    Private _selectId As Integer

    Public Sub New()
        _search = AddSearch("Search product, SKU or reason", 280)
        _status = AddFilter(170, StatusFilters)
        _btnReject = AddButton("Reject", False, AddressOf RejectSelected)
        _btnApprove = AddButton("Approve", False, AddressOf ApproveSelected)
        _btnCount = AddButton("Physical count", False, Sub() OpenEditor(True))
        _btnNew = AddButton("New adjustment", True, Sub() OpenEditor(False))

        Card.Title = "Stock adjustments"
        Card.BadgeColumn = "Status"
        Card.EmptyMessage = "No adjustments with this status."
        Dim g = Card.Grid
        UiHelpers.AddColumn(g, "CreatedAt", "Requested", 150, "date")
        UiHelpers.AddColumn(g, "ProductName", "Product", 220)
        Card.Preview.TitleColumn = "ProductName"
        Card.Preview.Icon = Icons.Adjust
        UiHelpers.AddColumn(g, "QtyText", "Change", 70, alignRight:=True)
        UiHelpers.AddColumn(g, "Unit", "Unit", 45)
        UiHelpers.AddColumn(g, "CurrentStock", "Stock now", 75, "qty", alignRight:=True)
        UiHelpers.AddColumn(g, "Reason", "Reason", 230)
        UiHelpers.AddColumn(g, "RequestedByName", "Requested by", 110)
        UiHelpers.AddColumn(g, "ApprovedByName", "Approved by", 110)
        UiHelpers.AddColumn(g, "Status", "Status", 85)
        UiHelpers.AddColumn(g, "Remarks", "Admin remarks", 160)
        ColorSignedColumn("QtyText")
    End Sub

    Protected Overrides Sub OnLoad(e As EventArgs)
        If ReadOnlyMode Then
            For Each b In {_btnApprove, _btnReject, _btnCount, _btnNew}
                b.Visible = False
            Next
        ElseIf Not Session.IsAdmin Then
            _btnApprove.Visible = False
            _btnReject.Visible = False
        End If
        MyBase.OnLoad(e)
    End Sub

    Protected Overrides Function BeginLoad() As Func(Of Action)
        Dim search = _search.Text
        Dim status = If(_status.SelectedIndex >= 0 AndAlso _status.SelectedIndex < 3, StatusFilters(_status.SelectedIndex), Nothing)
        Dim current = SelectedItem(Of StockAdjustment)()
        Dim keep = If(_selectId <> 0, _selectId, If(current Is Nothing, 0, current.AdjustmentId))
        _selectId = 0
        Return Function()
                   Dim list = _service.GetAdjustments(status, search)
                   Return Sub()
                              Card.SetList(list)
                              Dim pending = list.Where(Function(a) a.IsPending).Count()
                              Card.Subtitle = list.Count & " adjustment(s)" & If(pending > 0, " · " & pending & " waiting for Admin approval", "")
                              If keep <> 0 Then SelectWhere(Of StockAdjustment)(Function(a) a.AdjustmentId = keep)
                          End Sub
               End Function
    End Function

    Protected Overrides Sub OnSelectionChanged()
        Dim a = SelectedItem(Of StockAdjustment)()
        Dim canDecide = a IsNot Nothing AndAlso a.IsPending
        _btnApprove.Enabled = canDecide
        _btnReject.Enabled = canDecide
    End Sub

    Private Async Sub OpenEditor(physicalCount As Boolean)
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

        Using dlg As New frmAdjustmentEdit(_service, products, physicalCount)
            If dlg.ShowDialog(OwnerWindow) <> DialogResult.OK Then Return
            If physicalCount AndAlso dlg.SavedId = 0 Then
                UiHelpers.ShowInfo("The count matches the system stock of " & dlg.SavedProduct.StockText & ". No adjustment was needed.")
                Return
            End If
            _selectId = dlg.SavedId
            ' Show the new request: it is Pending.
            If _status.SelectedIndex <> 0 AndAlso _status.SelectedIndex <> 3 Then
                WithoutReload(Sub() _status.SelectedIndex = 0)
            End If
            ReloadData(quiet:=True)
        End Using
    End Sub

    Private Async Sub ApproveSelected()
        Dim a = SelectedItem(Of StockAdjustment)()
        If a Is Nothing OrElse Not a.IsPending Then Return
        Dim msg = "Approve adjustment #" & a.AdjustmentId & "?" & Environment.NewLine & Environment.NewLine &
                  a.ProductName & ": " & a.QtyText & " " & a.Unit & Environment.NewLine &
                  "Stock " & UiHelpers.FormatQty(a.CurrentStock) & " → " & UiHelpers.FormatQty(a.StockAfter) & " " & a.Unit & Environment.NewLine &
                  "Reason: " & a.Reason
        If Not UiHelpers.Confirm(msg) Then Return
        Dim balance As Decimal
        _selectId = a.AdjustmentId
        Await RunWriteAsync(Sub() balance = _service.ApproveAdjustment(a.AdjustmentId), "The adjustment was not approved.",
                            Function() "Approved. " & a.ProductName & " stock is now " & UiHelpers.FormatQty(balance) & " " & a.Unit & ".")
    End Sub

    Private Async Sub RejectSelected()
        Dim a = SelectedItem(Of StockAdjustment)()
        If a Is Nothing OrElse Not a.IsPending Then Return
        If Not UiHelpers.Confirm("Reject adjustment #" & a.AdjustmentId & " (" & a.ProductName & ", " & a.QtyText & " " & a.Unit & ")?" &
                                 Environment.NewLine & "Stock does not change.") Then Return
        _selectId = a.AdjustmentId
        Await RunWriteAsync(Sub() _service.RejectAdjustment(a.AdjustmentId), "The adjustment was not rejected.")
    End Sub

End Class
