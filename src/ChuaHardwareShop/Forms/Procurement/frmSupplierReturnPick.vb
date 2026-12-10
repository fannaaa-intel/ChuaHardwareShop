Option Strict On
Option Explicit On

''' <summary>
''' Pick an open damage record and return it to a supplier. For damage on arrival the supplier defaults to the one that
''' delivered it (from the goods receipt); otherwise to the product's preferred supplier.
''' </summary>
Public Class frmSupplierReturnPick
    Inherits DialogBase

    Private ReadOnly _service As ProcurementService
    Private ReadOnly _damage As List(Of ReturnableDamage)
    Private ReadOnly _grid As New DataGridView With {.Dock = DockStyle.Fill, .ReadOnly = True}
    Private ReadOnly _cboSupplier As New ModernComboBox With {.Searchable = True}
    Private ReadOnly _txtReason As ModernTextBox = NewTextBox("Reason shown on the supplier return", 255)

    ''' <summary>The SRET number (after OK).</summary>
    Public Property SavedNo As String

    Public Sub New(service As ProcurementService, damage As List(Of ReturnableDamage), suppliers As List(Of LookupItem))
        MyBase.New("Return damaged stock to a supplier",
                   "Pick the damage record. The units leave the damaged count and a supplier return (SRET) is created.",
                   New Size(920, 620), "Create return")
        _service = service
        _damage = damage

        Dim fields = AddFieldGrid(2, 1)
        AddField(fields, "Supplier", _cboSupplier, 0, 0)
        AddField(fields, "Reason", _txtReason, 1, 0)
        Dim host As New Panel With {.Dock = DockStyle.Fill, .BackColor = Theme.Card, .Padding = New Padding(4, 0, 4, 8)}
        host.Controls.Add(_grid)
        Body.Controls.Add(host)
        host.BringToFront()

        UiHelpers.StyleGrid(_grid, AppModule.Procurement)
        _grid.AutoGenerateColumns = False
        UiHelpers.CompactGrid(_grid)
        _grid.MultiSelect = False
        UiHelpers.AddColumn(_grid, "DamageId", "#", 40)
        UiHelpers.AddColumn(_grid, "CreatedAt", "Reported", 90, "MMM d, yyyy")
        UiHelpers.AddColumn(_grid, "ProductName", "Product", 200)
        UiHelpers.AddColumn(_grid, "Qty", "Qty", 50, "qty", alignRight:=True)
        UiHelpers.AddColumn(_grid, "Unit", "Unit", 42)
        UiHelpers.AddColumn(_grid, "LossValue", "Value", 75, "peso", alignRight:=True)
        UiHelpers.AddColumn(_grid, "OriginText", "Source", 230)
        UiHelpers.AddColumn(_grid, "Reason", "Reason", 150)
        _grid.DataSource = damage

        _cboSupplier.SetItems(suppliers, -1)
        AddHandler _grid.SelectionChanged, Sub(s, e) SuggestSupplier()
        AddHandler Shown, Sub(s, e)
                              If _grid.Rows.Count > 0 Then
                                  _grid.Rows(0).Selected = True
                                  _grid.CurrentCell = _grid.Rows(0).Cells(2)
                              End If
                              SuggestSupplier()
                          End Sub
    End Sub

    Private ReadOnly Property Selected As ReturnableDamage
        Get
            If _grid.SelectedRows.Count = 0 Then Return Nothing
            Return TryCast(_grid.SelectedRows(0).DataBoundItem, ReturnableDamage)
        End Get
    End Property

    Private Sub SuggestSupplier()
        Dim d = Selected
        If d Is Nothing Then Return
        Dim id = d.SuggestedSupplierId
        If id.HasValue Then
            If Not _cboSupplier.SelectWhere(Function(o) DirectCast(o, LookupItem).Id = id.Value) Then _cboSupplier.SelectedIndex = -1
        End If
        _txtReason.Text = If(d.Reason, "")
        Subtitle = "Damage #" & d.DamageId & " · " & d.ProductName & " · " & UiHelpers.FormatQty(d.Qty) & " " & d.Unit &
                   " · " & UiHelpers.FormatPeso(d.LossValue) & " at cost"
    End Sub

    Protected Overrides Function PrepareSave() As Action
        Dim d = Selected
        If d Is Nothing Then
            ErrorText = "Pick the damage record in the list."
            Return Nothing
        End If
        Dim supplier = TryCast(_cboSupplier.SelectedItem, LookupItem)
        If supplier Is Nothing OrElse supplier.Id = 0 Then
            ErrorText = "Pick the supplier from the list."
            _cboSupplier.Focus()
            Return Nothing
        End If
        Dim damageId = d.DamageId
        Dim reason = _txtReason.Text.Trim()
        Return Sub() SavedNo = _service.ReturnDamageToSupplier(damageId, supplier.Id, reason)
    End Function

End Class
