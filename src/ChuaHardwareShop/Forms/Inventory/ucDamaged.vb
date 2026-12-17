Option Strict On
Option Explicit On

''' <summary>
''' Damaged stock (Plan.md 8.3): report damage found in storage, write damaged units off, or return them
''' to the supplier (Procurement, SRET). Records from receiving and POS returns show up here too.
''' </summary>
Public Class ucDamaged
    Inherits ListPageBase

    Private Shared ReadOnly StatusFilters As String() = {"Reported (open)", "Returned to supplier", "Written off", "All statuses"}

    Private ReadOnly _service As New InventoryService()
    Private ReadOnly _search As ModernTextBox
    Private ReadOnly _status As ModernComboBox
    Private ReadOnly _btnWriteOff As Button
    Private ReadOnly _btnReturn As Button
    Private ReadOnly _btnReport As Button
    Private _selectId As Integer

    Public Sub New()
        _search = AddSearch("Search product, SKU or reason", 280)
        _status = AddFilter(190, StatusFilters)
        _btnWriteOff = AddButton("Write off", False, AddressOf WriteOffSelected)
        _btnReturn = AddButton("Return to supplier", False, AddressOf ReturnSelected)
        _btnReport = AddButton("Report damage", True, AddressOf ReportNew)

        Card.Title = "Damaged stock"
        Card.BadgeColumn = "StatusText"
        Card.EmptyMessage = "No damage records with this status."
        Dim g = Card.Grid
        UiHelpers.AddColumn(g, "CreatedAt", "Reported", 150, "date")
        UiHelpers.AddColumn(g, "ProductName", "Product", 220)
        Card.Preview.TitleColumn = "ProductName"
        Card.Preview.Icon = Icons.Damaged
        UiHelpers.AddColumn(g, "Qty", "Qty", 60, "qty", alignRight:=True)
        UiHelpers.AddColumn(g, "Unit", "Unit", 45)
        UiHelpers.AddColumn(g, "SourceText", "Source", 95)
        UiHelpers.AddColumn(g, "Reason", "Reason", 200)
        UiHelpers.AddColumn(g, "LossValue", "Loss (cost)", 85, "peso", alignRight:=True)
        UiHelpers.AddColumn(g, "ReportedByName", "Reported by", 105)
        UiHelpers.AddColumn(g, "SupplierReturnNo", "Supplier return", 110)
        UiHelpers.AddColumn(g, "StatusText", "Status", 135)
    End Sub

    Protected Overrides Sub OnLoad(e As EventArgs)
        If ReadOnlyMode Then
            For Each b In {_btnWriteOff, _btnReturn, _btnReport}
                b.Visible = False
            Next
        End If
        MyBase.OnLoad(e)
    End Sub

    Private Function StatusFilter() As DamageStatus?
        Select Case _status.SelectedIndex
            Case 0 : Return DamageStatus.Reported
            Case 1 : Return DamageStatus.ReturnedToSupplier
            Case 2 : Return DamageStatus.WrittenOff
            Case Else : Return Nothing
        End Select
    End Function

    Protected Overrides Function BeginLoad() As Func(Of Action)
        Dim search = _search.Text
        Dim status = StatusFilter()
        Dim current = SelectedItem(Of DamagedStock)()
        Dim keep = If(_selectId <> 0, _selectId, If(current Is Nothing, 0, current.DamageId))
        _selectId = 0
        Return Function()
                   Dim list = _service.GetDamaged(status, search)
                   Return Sub()
                              Card.SetList(list)
                              Dim open = list.Where(Function(d) d.IsOpen).ToList()
                              Card.Subtitle = list.Count & " record(s)" &
                                              If(open.Count > 0, " · " & open.Count & " open, " & UiHelpers.FormatPeso(open.Sum(Function(d) d.LossValue)) & " at cost", "")
                              If keep <> 0 Then SelectWhere(Of DamagedStock)(Function(d) d.DamageId = keep)
                          End Sub
               End Function
    End Function

    Protected Overrides Sub OnSelectionChanged()
        Dim d = SelectedItem(Of DamagedStock)()
        Dim open = d IsNot Nothing AndAlso d.IsOpen
        _btnWriteOff.Enabled = open
        _btnReturn.Enabled = open
    End Sub

    Private Async Sub ReportNew()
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

        Using dlg As New frmDamageReport(_service, products)
            If dlg.ShowDialog(OwnerWindow) <> DialogResult.OK Then Return
            _selectId = dlg.SavedId
            If _status.SelectedIndex <> 0 AndAlso _status.SelectedIndex <> 3 Then WithoutReload(Sub() _status.SelectedIndex = 0)
            ReloadData(quiet:=True)
        End Using
    End Sub

    Private Async Sub WriteOffSelected()
        Dim d = SelectedItem(Of DamagedStock)()
        If d Is Nothing OrElse Not d.IsOpen Then Return
        If Not UiHelpers.Confirm("Write off damage #" & d.DamageId & "?" & Environment.NewLine & Environment.NewLine &
                                 d.ProductName & ": " & UiHelpers.FormatQty(d.Qty) & " " & d.Unit & Environment.NewLine &
                                 "Loss at cost: " & UiHelpers.FormatPeso(d.LossValue) & Environment.NewLine & Environment.NewLine &
                                 "The units are thrown away. This cannot be undone.") Then Return
        _selectId = d.DamageId
        Await RunWriteAsync(Sub() _service.WriteOffDamage(d.DamageId), "The damage record was not written off.")
    End Sub

    Private Async Sub ReturnSelected()
        Dim d = SelectedItem(Of DamagedStock)()
        If d Is Nothing OrElse Not d.IsOpen Then Return
        Dim suppliers As List(Of LookupItem)
        UseWaitCursor = True
        Try
            suppliers = Await Task.Run(Function() _service.GetSupplierLookups())
        Catch ex As Exception
            UseWaitCursor = False
            UiHelpers.ShowFailure("The supplier list could not be loaded.", ex)
            Return
        End Try
        UseWaitCursor = False
        If IsDisposed Then Return

        Using dlg As New frmSupplierReturn(_service, d, suppliers)
            If dlg.ShowDialog(OwnerWindow) <> DialogResult.OK Then Return
            UiHelpers.ShowInfo("Supplier return " & dlg.SavedNo & " was created for " & UiHelpers.FormatQty(d.Qty) & " " & d.Unit &
                               " of " & d.ProductName & ".")
            _selectId = d.DamageId
            ReloadData(quiet:=True)
        End Using
    End Sub

End Class
