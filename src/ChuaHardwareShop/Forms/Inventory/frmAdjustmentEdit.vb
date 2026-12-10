Option Strict On
Option Explicit On

''' <summary>
''' Request a stock adjustment (Plan.md 8.3). Two modes:
''' <list type="bullet">
''' <item>Adjustment: add or remove a quantity, with a reason.</item>
''' <item>Physical count: enter the counted quantity; the difference to the system stock becomes the adjustment.</item>
''' </list>
''' Either way the adjustment is saved as Pending: stock changes only when an Admin approves it.
''' </summary>
Public Class frmAdjustmentEdit
    Inherits DialogBase

    Private Shared ReadOnly Directions As String() = {"Add to stock (+)", "Remove from stock (" & ChrW(&H2212) & ")"}

    Private ReadOnly _service As InventoryService
    Private ReadOnly _physicalCount As Boolean
    Private ReadOnly _cboProduct As New ModernComboBox With {.Searchable = True}
    Private ReadOnly _cboDirection As New ModernComboBox()
    Private ReadOnly _txtQty As ModernTextBox = NewTextBox("0", 16)
    Private ReadOnly _txtSystem As ModernTextBox = NewTextBox("", 30)
    Private ReadOnly _txtReason As ModernTextBox = NewTextBox("e.g. Found 2 extra bags in the back room", 255)
    Private ReadOnly _note As Label

    ''' <summary>The id of the saved adjustment (after OK); 0 when a physical count matched the system stock.</summary>
    Public Property SavedId As Integer

    ''' <summary>The product the adjustment was saved for (after OK).</summary>
    Public Property SavedProduct As Product

    Public Sub New(service As InventoryService, products As IEnumerable(Of Product), physicalCount As Boolean,
                   Optional selectProductId As Integer = 0)
        MyBase.New(If(physicalCount, "Physical count", "New stock adjustment"),
                   If(physicalCount, "Enter what is on the shelf. The difference is sent to an Admin for approval.",
                                     "Add or remove stock with a reason. Stock changes when an Admin approves it."),
                   New Size(620, 470), If(physicalCount, "Submit count", "Submit for approval"))
        _service = service
        _physicalCount = physicalCount

        Dim grid = AddFieldGrid(2, 3)
        AddField(grid, "Product", _cboProduct, 0, 0, 2)
        If physicalCount Then
            AddField(grid, "Counted quantity", _txtQty, 0, 1)
            AddField(grid, "System stock", _txtSystem, 1, 1)
            _txtReason.PlaceholderText = "Optional, e.g. Year-end count, aisle 3"
            AddField(grid, "Note", _txtReason, 0, 2, 2)
            _txtSystem.Enabled = False
        Else
            AddField(grid, "Direction", _cboDirection, 0, 1)
            AddField(grid, "Quantity", _txtQty, 1, 1)
            AddField(grid, "Reason", _txtReason, 0, 2, 2)
            _cboDirection.SetItems(Directions)
        End If
        _note = AddNote("", 48)

        _cboProduct.SetItems(If(products, Enumerable.Empty(Of Product)()).ToList(), -1)
        If selectProductId <> 0 Then _cboProduct.SelectWhere(Function(o) DirectCast(o, Product).ProductId = selectProductId)

        AddHandler _cboProduct.SelectedIndexChanged, Sub(s, e) UpdatePreview()
        AddHandler _cboDirection.SelectedIndexChanged, Sub(s, e) UpdatePreview()
        AddHandler _txtQty.TextChanged, Sub(s, e) UpdatePreview()
        UpdatePreview()
    End Sub

    Protected Overrides Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        If _cboProduct.SelectedItem Is Nothing Then _cboProduct.Focus() Else _txtQty.Focus()
    End Sub

    Private ReadOnly Property SelectedProduct As Product
        Get
            Return TryCast(_cboProduct.SelectedItem, Product)
        End Get
    End Property

    ''' <summary>Signed change from the fields, or Nothing when the quantity is not a number yet.</summary>
    Private Function CurrentChange(p As Product) As Decimal?
        Dim qty As Decimal
        If Not UiHelpers.TryParseDecimal(_txtQty.Text, qty) Then Return Nothing
        If _physicalCount Then Return qty - p.StockQty
        Return If(_cboDirection.SelectedIndex = 1, -Math.Abs(qty), Math.Abs(qty))
    End Function

    ''' <summary>The live "System stock … after approval …" line.</summary>
    Private Sub UpdatePreview()
        Dim p = SelectedProduct
        If p Is Nothing Then
            _txtSystem.Text = ""
            _note.ForeColor = Theme.Muted
            _note.Text = "Pick a product to see its current stock."
            Return
        End If
        _txtSystem.Text = p.StockText
        Dim change = CurrentChange(p)
        Dim lines As New List(Of String) From {"System stock: " & p.StockText & "   ·   reorder level " & UiHelpers.FormatQty(p.ReorderLevel)}
        If change.HasValue Then
            Dim after = p.StockQty + change.Value
            lines.Add("Change " & UiHelpers.FormatQtySigned(change.Value) & " " & p.Unit & "  →  after approval: " &
                      UiHelpers.FormatQty(after) & " " & p.Unit)
            _note.ForeColor = If(after < 0D, Theme.Danger, Theme.Muted)
            If after < 0D Then lines(1) &= " (below zero)"
        Else
            _note.ForeColor = Theme.Muted
        End If
        _note.Text = String.Join(Environment.NewLine, lines)
    End Sub

    Protected Overrides Function PrepareSave() As Action
        Dim p = SelectedProduct
        If p Is Nothing Then Return Fail("Pick the product from the list.", _cboProduct)

        Dim qty As Decimal
        If Not ReadDecimal(_txtQty, If(_physicalCount, "Counted quantity", "Quantity"), qty) Then Return Nothing
        Dim reason = _txtReason.Text.Trim()
        Dim productId = p.ProductId

        If _physicalCount Then
            If qty = p.StockQty AndAlso Not UiHelpers.Confirm("The count matches the system stock (" & p.StockText & "). " &
                                                              "Nothing needs adjusting. Close anyway?") Then Return Nothing
            Return Sub()
                       SavedId = _service.RequestPhysicalCount(productId, qty, reason)
                       SavedProduct = p
                   End Sub
        End If

        If qty = 0D Then Return Fail("Enter a quantity other than zero.", _txtQty)
        If reason.Length = 0 Then Return Fail("Enter the reason for the adjustment.", _txtReason)
        Dim change = If(_cboDirection.SelectedIndex = 1, -qty, qty)
        Return Sub()
                   SavedId = _service.RequestAdjustment(productId, change, reason)
                   SavedProduct = p
               End Sub
    End Function

    Private Function Fail(message As String, focusTarget As Control) As Action
        ErrorText = message
        focusTarget.Focus()
        Return Nothing
    End Function

End Class
