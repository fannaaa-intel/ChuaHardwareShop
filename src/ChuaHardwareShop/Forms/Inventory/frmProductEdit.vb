Option Strict On
Option Explicit On

''' <summary>
''' Add or edit a product (Plan.md 8.3): SKU, barcode, category, unit, prices, reorder level/qty, preferred
''' supplier and variations (parent + variant label). A new product's opening stock is posted as an OPENING
''' movement; an existing product's stock is shown read-only (it changes only through adjustments, sales, receipts).
''' </summary>
Public Class frmProductEdit
    Inherits DialogBase

    Private Shared ReadOnly NoParent As New LookupItem(0, "None (standalone product)")
    Private Shared ReadOnly NoSupplier As New LookupItem(0, "None")

    Private ReadOnly _service As InventoryService
    Private ReadOnly _data As ProductEditData

    Private ReadOnly _txtName As ModernTextBox = NewTextBox("e.g. Portland Cement Type 1 40 kg", 150)
    Private ReadOnly _txtSku As ModernTextBox = NewTextBox("e.g. CEM-PC40", 30)
    Private ReadOnly _txtBarcode As ModernTextBox = NewTextBox("Scan or type (optional)", 50)
    Private ReadOnly _cboCategory As New ModernComboBox()
    Private ReadOnly _cboUnit As New ModernComboBox()
    Private ReadOnly _cboParent As New ModernComboBox With {.Searchable = True}
    Private ReadOnly _txtVariant As ModernTextBox = NewTextBox("e.g. 1/2 in, 4 x 8 ft", 50)
    Private ReadOnly _txtCost As ModernTextBox = NewTextBox("0.00", 16)
    Private ReadOnly _txtPrice As ModernTextBox = NewTextBox("0.00", 16)
    Private ReadOnly _cboSupplier As New ModernComboBox()
    Private ReadOnly _txtReorderLevel As ModernTextBox = NewTextBox("0", 16)
    Private ReadOnly _txtReorderQty As ModernTextBox = NewTextBox("0", 16)
    Private ReadOnly _txtStock As ModernTextBox = NewTextBox("0", 16)
    Private ReadOnly _note As Label

    ''' <summary>The id of the saved product (after OK).</summary>
    Public Property SavedId As Integer

    Public Sub New(service As InventoryService, data As ProductEditData)
        MyBase.New(TitleFor(data), SubtitleFor(data), New Size(840, 600), If(data.IsNew, "Add product", "Save changes"))
        _service = service
        _data = data

        Dim grid = AddFieldGrid(3, 5)
        AddField(grid, "Product name", _txtName, 0, 0, 2)
        AddField(grid, "SKU", _txtSku, 2, 0)
        AddField(grid, "Barcode", _txtBarcode, 0, 1)
        AddField(grid, "Category", _cboCategory, 1, 1)
        AddField(grid, "Unit", _cboUnit, 2, 1)
        AddField(grid, "Variation of", _cboParent, 0, 2, 2)
        AddField(grid, "Variant label", _txtVariant, 2, 2)
        AddField(grid, "Cost price (" & UiHelpers.PesoSign & ")", _txtCost, 0, 3)
        AddField(grid, "Selling price (" & UiHelpers.PesoSign & ")", _txtPrice, 1, 3)
        AddField(grid, "Preferred supplier", _cboSupplier, 2, 3)
        AddField(grid, "Reorder level", _txtReorderLevel, 0, 4)
        AddField(grid, "Reorder qty", _txtReorderQty, 1, 4)
        AddField(grid, If(data.IsNew, "Opening stock", "Current stock"), _txtStock, 2, 4)
        _note = AddNote("", 56)

        Fill()
        AddHandler _cboParent.SelectedIndexChanged, Sub(s, e) UpdateVariantState()
        UpdateVariantState()
    End Sub

    Private Shared Function TitleFor(data As ProductEditData) As String
        If Not data.IsNew Then Return "Edit product"
        Return If(data.Product.ParentProductId.HasValue, "Add variation", "Add product")
    End Function

    Private Shared Function SubtitleFor(data As ProductEditData) As String
        Dim p = data.Product
        If Not data.IsNew Then Return p.Name & " · " & p.Sku & If(p.IsActive, "", " · inactive")
        If p.ParentProductId.HasValue Then Return "A new size or type of """ & p.ParentName & """. Change the SKU and variant label."
        Return "New item for the shop's product list. POS sees it as soon as it is saved."
    End Function

    Private Sub Fill()
        Dim p = _data.Product
        _cboCategory.SetItems(_data.Categories, -1)
        _cboCategory.SelectWhere(Function(o) DirectCast(o, LookupItem).Id = p.CategoryId)
        _cboUnit.SetItems(Product.Units, Math.Max(0, Array.IndexOf(Product.Units, p.Unit)))

        Dim parents As New List(Of LookupItem) From {NoParent}
        parents.AddRange(_data.ParentCandidates)
        _cboParent.SetItems(parents)
        If p.ParentProductId.HasValue Then _cboParent.SelectWhere(Function(o) DirectCast(o, LookupItem).Id = p.ParentProductId.Value)

        Dim suppliers As New List(Of LookupItem) From {NoSupplier}
        suppliers.AddRange(_data.Suppliers)
        _cboSupplier.SetItems(suppliers)
        If p.PreferredSupplierId.HasValue Then _cboSupplier.SelectWhere(Function(o) DirectCast(o, LookupItem).Id = p.PreferredSupplierId.Value)

        _txtName.Text = p.Name
        _txtSku.Text = p.Sku
        _txtBarcode.Text = If(p.Barcode, "")
        _txtVariant.Text = If(p.VariantLabel, "")
        _txtCost.Text = Money(p.CostPrice)
        _txtPrice.Text = Money(p.SellingPrice)
        _txtReorderLevel.Text = UiHelpers.FormatQty(p.ReorderLevel)
        _txtReorderQty.Text = UiHelpers.FormatQty(p.ReorderQty)

        If _data.IsNew Then
            _txtStock.Text = ""
            _note.Text = "Opening stock is posted to the stock ledger as an OPENING movement. " &
                         "After that, stock only changes through sales, receiving, adjustments and damage reports."
        Else
            _txtStock.Text = p.StockText
            _txtStock.Enabled = False
            Dim lines As New List(Of String)
            If _data.Variations.Count > 0 Then
                lines.Add("Variations (" & _data.Variations.Count & "): " &
                          String.Join(", ", _data.Variations.Select(Function(v) If(v.VariantLabel, v.Sku) & If(v.IsActive, "", " (inactive)"))))
            End If
            lines.Add("Stock is read-only here: use Stock adjustment or Damaged stock to change it.")
            _note.Text = String.Join(Environment.NewLine, lines)
        End If
        ' A product with variations is a main product: it cannot become a variation itself.
        If _data.Variations.Count > 0 Then _cboParent.Enabled = False
    End Sub

    Private Shared Function Money(value As Decimal) As String
        Return value.ToString("0.00", Globalization.CultureInfo.InvariantCulture)
    End Function

    Private Sub UpdateVariantState()
        Dim parent = TryCast(_cboParent.SelectedItem, LookupItem)
        Dim isVariation = parent IsNot Nothing AndAlso parent.Id <> 0
        _txtVariant.Enabled = isVariation
        If Not isVariation Then _txtVariant.Text = ""
    End Sub

    Protected Overrides Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        If _data.Product.ParentProductId.HasValue AndAlso _data.IsNew Then
            _txtSku.Focus()
            _txtSku.TextBox.SelectionStart = _txtSku.Text.Length
        Else
            _txtName.Focus()
        End If
    End Sub

    Protected Overrides Function PrepareSave() As Action
        Dim name = _txtName.Text.Trim()
        If name.Length = 0 Then Return Fail("Enter the product name.", _txtName)
        If _txtSku.Text.Trim().Length = 0 Then Return Fail("Enter the SKU.", _txtSku)
        Dim category = TryCast(_cboCategory.SelectedItem, LookupItem)
        If category Is Nothing Then Return Fail("Choose a category.", _cboCategory)

        Dim parent = TryCast(_cboParent.SelectedItem, LookupItem)
        If _cboParent.ComboBox.Text.Trim().Length > 0 AndAlso parent Is Nothing Then
            Return Fail("Pick the main product from the list, or choose ""None"".", _cboParent)
        End If
        Dim parentId = If(parent Is Nothing OrElse parent.Id = 0, CType(Nothing, Integer?), parent.Id)
        If parentId.HasValue AndAlso _txtVariant.Text.Trim().Length = 0 Then
            Return Fail("Enter the variant label (for example ""1/2 in"").", _txtVariant)
        End If

        Dim cost, price, reorderLevel, reorderQty, opening As Decimal
        If Not ReadDecimal(_txtCost, "Cost price", cost, 0D) Then Return Nothing
        If Not ReadDecimal(_txtPrice, "Selling price", price, 0D) Then Return Nothing
        If Not ReadDecimal(_txtReorderLevel, "Reorder level", reorderLevel, 0D) Then Return Nothing
        If Not ReadDecimal(_txtReorderQty, "Reorder qty", reorderQty, 0D) Then Return Nothing
        If _data.IsNew AndAlso Not ReadDecimal(_txtStock, "Opening stock", opening, 0D) Then Return Nothing

        If price < cost AndAlso Not UiHelpers.Confirm("The selling price (" & UiHelpers.FormatPeso(price) & ") is below the cost (" &
                                                      UiHelpers.FormatPeso(cost) & "). Save anyway?") Then Return Nothing
        If price = 0D AndAlso Not UiHelpers.Confirm("The selling price is zero. Save anyway?") Then Return Nothing

        Dim supplier = TryCast(_cboSupplier.SelectedItem, LookupItem)
        Dim p As New Product With {
            .ProductId = If(_data.IsNew, 0, _data.Product.ProductId),
            .Name = name,
            .Sku = _txtSku.Text,
            .Barcode = _txtBarcode.Text,
            .ParentProductId = parentId,
            .VariantLabel = If(parentId.HasValue, _txtVariant.Text, Nothing),
            .CategoryId = category.Id,
            .Unit = CStr(_cboUnit.SelectedItem),
            .CostPrice = cost,
            .SellingPrice = price,
            .ReorderLevel = reorderLevel,
            .ReorderQty = reorderQty,
            .PreferredSupplierId = If(supplier Is Nothing OrElse supplier.Id = 0, CType(Nothing, Integer?), supplier.Id)
        }
        Return Sub() SavedId = _service.SaveProduct(p, opening)
    End Function

    Private Function Fail(message As String, focusTarget As Control) As Action
        ErrorText = message
        focusTarget.Focus()
        Return Nothing
    End Function

End Class
