Option Strict On
Option Explicit On

''' <summary>
''' Return a damage record's units to the supplier (Plan.md section 5, row 7): creates the supplier return
''' (SRET number) and closes the record as Returned to supplier.
''' </summary>
Public Class frmSupplierReturn
    Inherits DialogBase

    Private ReadOnly _service As InventoryService
    Private ReadOnly _damage As DamagedStock
    Private ReadOnly _cboSupplier As New ModernComboBox With {.Searchable = True}
    Private ReadOnly _txtReason As ModernTextBox = NewTextBox("Reason shown on the supplier return", 255)

    ''' <summary>The SRET number of the saved return (after OK).</summary>
    Public Property SavedNo As String

    Public Sub New(service As InventoryService, damage As DamagedStock, suppliers As IEnumerable(Of LookupItem))
        MyBase.New("Return to supplier",
                   "Damage #" & damage.DamageId & " · " & damage.ProductName & " · " & UiHelpers.FormatQty(damage.Qty) & " " & damage.Unit,
                   New Size(560, 400), "Create return")
        _service = service
        _damage = damage

        Dim grid = AddFieldGrid(1, 2)
        AddField(grid, "Supplier", _cboSupplier, 0, 0)
        AddField(grid, "Reason", _txtReason, 0, 1)
        AddNote("The units leave the damaged count and a supplier return (SRET) document is created. " &
                "Loss at cost: " & UiHelpers.FormatPeso(damage.LossValue) & ".", 48)

        _cboSupplier.SetItems(If(suppliers, Enumerable.Empty(Of LookupItem)()).ToList(), -1)
        If damage.PreferredSupplierId.HasValue Then
            _cboSupplier.SelectWhere(Function(o) DirectCast(o, LookupItem).Id = damage.PreferredSupplierId.Value)
        End If
        _txtReason.Text = If(damage.Reason, "")
    End Sub

    Protected Overrides Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        _cboSupplier.Focus()
    End Sub

    Protected Overrides Function PrepareSave() As Action
        Dim supplier = TryCast(_cboSupplier.SelectedItem, LookupItem)
        If supplier Is Nothing OrElse supplier.Id = 0 Then
            ErrorText = "Pick the supplier from the list."
            _cboSupplier.Focus()
            Return Nothing
        End If
        Dim reason = _txtReason.Text.Trim()
        Dim damageId = _damage.DamageId
        Return Sub() SavedNo = _service.ReturnDamageToSupplier(damageId, supplier.Id, reason)
    End Function

End Class
