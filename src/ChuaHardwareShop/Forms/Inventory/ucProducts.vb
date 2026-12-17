Option Strict On
Option Explicit On

''' <summary>
''' Products (Plan.md 8.3): search by name, SKU or barcode, filter by category and stock level, add / edit
''' (with variations, opening stock and a photo), and deactivate instead of delete. Read-only for the Procurement Officer.
''' Shown as a gallery of photo cards (default) or as a table; the switch sits in the card header.
''' </summary>
Public Class ucProducts
    Inherits ListPageBase

    Private Shared ReadOnly AllCategories As New LookupItem(0, "All categories")
    Private Shared ReadOnly StockFilters As String() = {"Any stock level", "In stock", "Low stock", "Out of stock"}

    ''' <summary>Remembered for the session, so the page opens the way the user left it.</summary>
    Private Shared _galleryMode As Boolean = True

    Private ReadOnly _service As New InventoryService()
    Private ReadOnly _search As ModernTextBox
    Private ReadOnly _category As ModernComboBox
    Private ReadOnly _stock As ModernComboBox
    Private ReadOnly _show As ModernComboBox
    Private ReadOnly _btnToggle As Button
    Private ReadOnly _btnVariation As Button
    Private ReadOnly _btnEdit As Button
    Private ReadOnly _btnAdd As Button
    Private ReadOnly _gallery As New ProductGallery()
    Private ReadOnly _viewSwitch As New ViewSwitch()
    Private _categoriesLoaded As Boolean
    Private _selectId As Integer

    Public Sub New()
        _search = AddSearch("Search name, SKU or barcode", 280)
        _category = AddFilter(200, AllCategories)
        _stock = AddFilter(160, StockFilters)
        _show = AddFilter(160, "Active only", "Include inactive")
        _btnToggle = AddButton("Deactivate", False, AddressOf ToggleActive)
        _btnVariation = AddButton("Add variation", False, AddressOf AddVariation)
        _btnEdit = AddButton("Edit", False, AddressOf EditSelected)
        _btnAdd = AddButton("Add product", True, Sub() OpenEditor(Nothing, Nothing))

        Card.Title = "Products"
        Card.BadgeColumn = "StatusText"
        Card.EmptyMessage = "No products match these filters."
        Dim g = Card.Grid
        UiHelpers.AddColumn(g, "Sku", "SKU", 95)
        UiHelpers.AddColumn(g, "ListName", "Product", 260)
        UiHelpers.AddColumn(g, "VariantLabel", "Variant", 75)
        UiHelpers.AddColumn(g, "CategoryName", "Category", 130)
        UiHelpers.AddColumn(g, "Unit", "Unit", 50)
        UiHelpers.AddColumn(g, "CostPrice", "Cost", 80, "peso", alignRight:=True)
        UiHelpers.AddColumn(g, "SellingPrice", "Price", 80, "peso", alignRight:=True)
        UiHelpers.AddColumn(g, "StockQty", "Stock", 70, "qty", alignRight:=True)
        UiHelpers.AddColumn(g, "ReorderLevel", "Reorder at", 75, "qty", alignRight:=True)
        UiHelpers.AddColumn(g, "StatusText", "Status", 85)

        ' Gallery view and the switch
        Card.AlternateView = _gallery
        Card.ShowAlternate = _galleryMode
        _viewSwitch.GalleryMode = _galleryMode
        Card.Header.Actions.Controls.Add(_viewSwitch)
        AddHandler _viewSwitch.ModeChanged, AddressOf SwitchView
        AddHandler _gallery.SelectionChanged, Sub(s, e) OnSelectionChanged()
        AddHandler _gallery.ItemActivated, Sub(s, e) OnRowActivated()
        AddHandler Card.IsLoadingChanged, Sub(s, e) _gallery.IsLoading = Card.IsLoading

        ' Floating preview: photo, every column, and the edit actions.
        Card.Preview.Icon = Icons.Package
        Card.Preview.TitleColumn = "ListName"
        Card.Preview.ImageOf = Function(o) ProductImages.LoadPhoto(DirectCast(o, Product).ProductId)
        Card.Preview.ExtraFields =
            Function(o)
                Dim p = DirectCast(o, Product)
                Return {New PreviewField("Stock value (cost)", UiHelpers.FormatPeso(p.StockValue))}
            End Function
        Card.Preview.Closed = Sub(o) SelectProduct(DirectCast(o, Product).ProductId)
        Card.Preview.Actions.Add(New PreviewAction("Add variation", Sub(o) OpenEditor(Nothing, If(DirectCast(o, Product).ParentProductId, DirectCast(o, Product).ProductId)),
                                                   isAvailable:=Function(o) Not ReadOnlyMode AndAlso DirectCast(o, Product).IsActive))
        Card.Preview.Actions.Add(New PreviewAction("Edit product", Sub(o) OpenEditor(DirectCast(o, Product).ProductId, Nothing), primary:=True,
                                                   isAvailable:=Function(o) Not ReadOnlyMode))
    End Sub

    Protected Overrides Sub OnLoad(e As EventArgs)
        If ReadOnlyMode Then
            For Each b In {_btnToggle, _btnVariation, _btnEdit, _btnAdd}
                b.Visible = False
            Next
        End If
        MyBase.OnLoad(e)
    End Sub

    ''' <summary>The selected product in whichever view is showing.</summary>
    Private Function CurrentProduct() As Product
        Return If(_galleryMode, _gallery.SelectedItem, SelectedItem(Of Product)())
    End Function

    Private Sub SelectProduct(productId As Integer)
        If productId = 0 Then Return
        SelectWhere(Of Product)(Function(p) p.ProductId = productId)
        _gallery.SelectWhere(Function(p) p.ProductId = productId)
    End Sub

    Private Sub SwitchView(sender As Object, e As EventArgs)
        Dim current = CurrentProduct()
        _galleryMode = _viewSwitch.GalleryMode
        Card.ShowAlternate = _galleryMode
        If current IsNot Nothing Then SelectProduct(current.ProductId)
        If _galleryMode Then _gallery.Focus() Else Card.Grid.Focus()
        OnSelectionChanged()
    End Sub

    Protected Overrides Function BeginLoad() As Func(Of Action)
        Dim category = TryCast(_category.SelectedItem, LookupItem)
        Dim filter As New ProductFilter With {
            .Search = _search.Text,
            .CategoryId = If(category Is Nothing OrElse category.Id = 0, CType(Nothing, Integer?), category.Id),
            .Status = If(_stock.SelectedIndex <= 0, CType(Nothing, StockStatus?), CType(_stock.SelectedIndex - 1, StockStatus)),
            .IncludeInactive = _show.SelectedIndex = 1
        }
        Dim current = CurrentProduct()
        Dim keep = If(_selectId <> 0, _selectId, If(current Is Nothing, 0, current.ProductId))
        _selectId = 0
        Dim needCategories = Not _categoriesLoaded

        Return Function()
                   Dim categories = If(needCategories, _service.GetCategoryLookups(), Nothing)
                   Dim list = _service.GetProducts(filter)
                   Return Sub()
                              If categories IsNot Nothing Then LoadCategoryFilter(categories)
                              Card.SetList(list)
                              _gallery.SetItems(list, keepScroll:=IsLiveRefreshing)
                              Dim low = list.Where(Function(p) p.IsActive AndAlso p.Status = StockStatus.Low).Count()
                              Dim out = list.Where(Function(p) p.IsActive AndAlso p.Status = StockStatus.Out).Count()
                              Card.Subtitle = list.Count & " product(s) · " & low & " low · " & out & " out of stock · stock value " &
                                              UiHelpers.FormatPeso(list.Where(Function(p) p.IsActive).Sum(Function(p) p.StockValue), 0)
                              SelectProduct(keep)
                          End Sub
               End Function
    End Function

    ''' <summary>Fills the category filter once, without triggering another load.</summary>
    Private Sub LoadCategoryFilter(categories As List(Of LookupItem))
        _categoriesLoaded = True
        Dim items As New List(Of LookupItem) From {AllCategories}
        items.AddRange(categories)
        WithoutReload(Sub() _category.SetItems(items))
    End Sub

    Protected Overrides Sub OnSelectionChanged()
        Dim p = CurrentProduct()
        _btnEdit.Enabled = p IsNot Nothing
        _btnToggle.Enabled = p IsNot Nothing
        _btnToggle.Text = If(p IsNot Nothing AndAlso Not p.IsActive, "Activate", "Deactivate")
        _btnVariation.Enabled = p IsNot Nothing AndAlso p.IsActive
    End Sub

    Protected Overrides Sub OnRowActivated()
        Dim p = CurrentProduct()
        If p IsNot Nothing Then Card.ShowPreviewOf(p)
    End Sub

    Private Sub EditSelected()
        Dim p = CurrentProduct()
        If p IsNot Nothing Then OpenEditor(p.ProductId, Nothing)
    End Sub

    ''' <summary>A new variation of the selected product (or of its main product when a variation is selected).</summary>
    Private Sub AddVariation()
        Dim p = CurrentProduct()
        If p Is Nothing Then Return
        OpenEditor(Nothing, If(p.ParentProductId, p.ProductId))
    End Sub

    Private Async Sub OpenEditor(productId As Integer?, parentId As Integer?)
        Dim data As ProductEditData
        UseWaitCursor = True
        Try
            data = Await Task.Run(Function() _service.GetProductEditData(productId, parentId))
        Catch ex As Exception
            UseWaitCursor = False
            UiHelpers.ShowFailure("The product could not be opened.", ex)
            Return
        End Try
        UseWaitCursor = False
        If IsDisposed Then Return

        Using dlg As New frmProductEdit(_service, data)
            If dlg.ShowDialog(OwnerWindow) = DialogResult.OK Then
                _selectId = dlg.SavedId
                ReloadData(quiet:=True)
            End If
        End Using
    End Sub

    Private Async Sub ToggleActive()
        Dim p = CurrentProduct()
        If p Is Nothing Then Return
        Dim activate = Not p.IsActive
        If Not activate Then
            Dim msg = "Deactivate """ & p.Name & """?" & Environment.NewLine &
                      "It disappears from POS and pickers but keeps its sales and ledger history."
            If p.StockQty <> 0D Then msg &= Environment.NewLine & Environment.NewLine & "It still has " & p.StockText & " in stock."
            If Not UiHelpers.Confirm(msg) Then Return
        End If
        _selectId = p.ProductId
        Await RunWriteAsync(Sub() _service.SetProductActive(p.ProductId, activate), "The product was not changed.")
    End Sub

End Class
