Option Strict On
Option Explicit On

''' <summary>
''' Suppliers (Plan.md 8.4): add, edit and deactivate suppliers (contact details, terms), with open POs, total
''' purchased and the last order per supplier. "History" shows the supplier's purchase orders and last costs.
''' </summary>
Public Class ucSuppliers
    Inherits ListPageBase

    Private Shared ReadOnly ActiveFilters As String() = {"Active", "Inactive", "All suppliers"}

    Private ReadOnly _service As New ProcurementService()
    Private ReadOnly _search As ModernTextBox
    Private ReadOnly _active As ModernComboBox
    Private ReadOnly _btnHistory As Button
    Private ReadOnly _btnToggle As Button
    Private ReadOnly _btnEdit As Button
    Private ReadOnly _btnAdd As Button
    Private _selectId As Integer

    Public Sub New()
        _search = AddSearch("Search name, contact, phone or e-mail", 300)
        _active = AddFilter(160, ActiveFilters)
        _btnHistory = AddButton("History", False, AddressOf ShowHistory)
        _btnToggle = AddButton("Deactivate", False, AddressOf ToggleActive)
        _btnEdit = AddButton("Edit", False, AddressOf EditSelected)
        _btnAdd = AddButton("Add supplier", True, Sub() OpenEditor(Nothing))

        Card.Title = "Suppliers"
        Card.BadgeColumn = "StatusText"
        Card.BadgeKindResolver = AddressOf ProcurementStatus.BadgeKindFor
        Card.EmptyMessage = "No suppliers match."
        Dim g = Card.Grid
        UiHelpers.CompactGrid(g)
        UiHelpers.AddColumn(g, "Name", "Supplier", 210)
        UiHelpers.AddColumn(g, "ContactPerson", "Contact", 120)
        UiHelpers.AddColumn(g, "Phone", "Phone", 105)
        UiHelpers.AddColumn(g, "Email", "E-mail", 150)
        UiHelpers.AddColumn(g, "Terms", "Terms", 70)
        UiHelpers.AddColumn(g, "OpenPoCount", "Open POs", 70, alignRight:=True)
        UiHelpers.AddColumn(g, "TotalPurchased", "Purchased", 100, "peso", alignRight:=True)
        UiHelpers.AddColumn(g, "LastOrderDate", "Last order", 90, "MMM d, yyyy")
        UiHelpers.AddColumn(g, "StatusText", "Status", 80)

        Card.Preview.Icon = Icons.Supplier
        Card.Preview.ExtraFields =
            Function(o)
                Dim s = DirectCast(o, Supplier)
                Return {New PreviewField("Purchase orders", s.PoCount.ToString(Globalization.CultureInfo.InvariantCulture)),
                        New PreviewField("Address", s.Address, wide:=True)}
            End Function
        Card.Preview.Actions.Add(New PreviewAction("History", Sub(o) ShowHistory()))
        Card.Preview.Actions.Add(New PreviewAction("Edit supplier", Sub(o) OpenEditor(DirectCast(o, Supplier)), primary:=True,
                                                   isAvailable:=Function(o) Not ReadOnlyMode))
    End Sub

    Protected Overrides Sub OnLoad(e As EventArgs)
        If ReadOnlyMode Then
            For Each b In {_btnToggle, _btnEdit, _btnAdd}
                b.Visible = False
            Next
        End If
        MyBase.OnLoad(e)
    End Sub

    Protected Overrides Function BeginLoad() As Func(Of Action)
        Dim search = _search.Text
        Dim active As Boolean? = If(_active.SelectedIndex = 0, True, If(_active.SelectedIndex = 1, False, CType(Nothing, Boolean?)))
        Dim current = SelectedItem(Of Supplier)()
        Dim keep = If(_selectId <> 0, _selectId, If(current Is Nothing, 0, current.SupplierId))
        _selectId = 0
        Return Function()
                   Dim list = _service.GetSuppliers(active, search)
                   Return Sub()
                              Card.SetList(list)
                              Card.Subtitle = list.Count & " supplier(s) · " & list.Sum(Function(s) s.OpenPoCount) & " open PO(s) · " &
                                              UiHelpers.FormatPeso(list.Sum(Function(s) s.TotalPurchased), 0) & " received in total"
                              If keep <> 0 Then SelectWhere(Of Supplier)(Function(s) s.SupplierId = keep)
                          End Sub
               End Function
    End Function

    Protected Overrides Sub OnSelectionChanged()
        Dim s = SelectedItem(Of Supplier)()
        _btnHistory.Enabled = s IsNot Nothing
        _btnEdit.Enabled = s IsNot Nothing
        _btnToggle.Enabled = s IsNot Nothing
        _btnToggle.Text = If(s IsNot Nothing AndAlso Not s.IsActive, "Activate", "Deactivate")
    End Sub

    Private Sub EditSelected()
        Dim s = SelectedItem(Of Supplier)()
        If s IsNot Nothing Then OpenEditor(s)
    End Sub

    Private Sub OpenEditor(s As Supplier)
        Using dlg As New frmSupplierEdit(_service, s)
            If dlg.ShowDialog(OwnerWindow) <> DialogResult.OK Then Return
            _selectId = dlg.SavedId
            ReloadData(quiet:=True)
        End Using
    End Sub

    Private Async Sub ToggleActive()
        Dim s = SelectedItem(Of Supplier)()
        If s Is Nothing Then Return
        Dim activate = Not s.IsActive
        If Not UiHelpers.Confirm(If(activate, "Activate ", "Deactivate ") & s.Name & "?" &
                                 If(activate, "", Environment.NewLine & "It will no longer be offered for new purchase orders. Its history is kept.")) Then Return
        _selectId = s.SupplierId
        Await RunWriteAsync(Sub() _service.SetSupplierActive(s.SupplierId, activate), "The supplier was not changed.")
    End Sub

    Private Async Sub ShowHistory()
        Dim s = SelectedItem(Of Supplier)()
        If s Is Nothing Then Return
        Dim orders As List(Of PurchaseOrder) = Nothing
        Dim prices As List(Of PriceHistoryRow) = Nothing
        Dim returns As List(Of SupplierReturnRow) = Nothing
        UseWaitCursor = True
        Try
            Await Task.Run(Sub()
                               orders = _service.GetSupplierOrders(s.SupplierId)
                               prices = _service.GetPriceHistory(Nothing, s.SupplierId)
                               returns = _service.GetSupplierReturns(Nothing, Nothing, s.SupplierId)
                           End Sub)
        Catch ex As Exception
            UseWaitCursor = False
            UiHelpers.ShowFailure("The supplier history could not be loaded.", ex)
            Return
        End Try
        UseWaitCursor = False
        If IsDisposed Then Return
        Using dlg As New frmSupplierHistory(s, orders, prices, returns)
            dlg.ShowDialog(OwnerWindow)
        End Using
    End Sub

End Class
