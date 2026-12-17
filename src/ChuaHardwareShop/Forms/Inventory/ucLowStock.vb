Option Strict On
Option Explicit On

''' <summary>
''' Low stock (Plan.md section 5, row 4): products at or below their reorder level, with what is already
''' requested or on order. Tick products and "Create purchase request" makes one Pending PR (source LowStock)
''' with each product's reorder qty.
''' </summary>
Public Class ucLowStock
    Inherits ListPageBase

    Private Shared ReadOnly StatusFilters As String() = {"Low and out", "Low only", "Out of stock only"}

    ''' <summary>Set before opening the page (dashboard KPIs) to start on Low or Out; consumed on load.</summary>
    Public Shared Property RequestedFilter As StockStatus?

    Private ReadOnly _service As New InventoryService()
    Private ReadOnly _search As ModernTextBox
    Private ReadOnly _status As ModernComboBox
    Private ReadOnly _btnSelectAll As Button
    Private ReadOnly _btnCreate As Button
    Private ReadOnly _checkColumn As DataGridViewCheckBoxColumn
    ''' <summary>Ticked product ids, kept across reloads.</summary>
    Private ReadOnly _ticked As New HashSet(Of Integer)
    Private _items As List(Of LowStockItem) = New List(Of LowStockItem)

    Public Sub New()
        _search = AddSearch("Search name, SKU or barcode", 280)
        _status = AddFilter(180, StatusFilters)
        _btnSelectAll = AddButton("Select all", False, AddressOf ToggleAll)
        _btnCreate = AddButton("Create purchase request", True, AddressOf CreatePurchaseRequest)

        Card.Title = "Low stock"
        Card.BadgeColumn = "StatusText"
        Card.EmptyMessage = "Nothing is at or below its reorder level."
        Dim g = Card.Grid
        g.ReadOnly = False
        g.EditMode = DataGridViewEditMode.EditOnEnter
        _checkColumn = New DataGridViewCheckBoxColumn With {
            .DataPropertyName = "Selected", .Name = "Selected", .HeaderText = "", .FillWeight = 28, .ReadOnly = False,
            .SortMode = DataGridViewColumnSortMode.NotSortable
        }
        g.Columns.Add(_checkColumn)
        UiHelpers.CompactGrid(g)   ' 12 columns: tighter cells so all fit at 1366 px
        UiHelpers.AddColumn(g, "Sku", "SKU", 90)
        UiHelpers.AddColumn(g, "ListName", "Product", 230)
        UiHelpers.AddColumn(g, "CategoryName", "Category", 120)
        UiHelpers.AddColumn(g, "StockQty", "Stock", 60, "qty", alignRight:=True)
        UiHelpers.AddColumn(g, "Unit", "Unit", 45)
        UiHelpers.AddColumn(g, "ReorderLevel", "Reorder at", 75, "qty", alignRight:=True)
        UiHelpers.AddColumn(g, "ReorderQty", "Reorder qty", 80, "qty", alignRight:=True)
        UiHelpers.AddColumn(g, "OnOrderQty", "On order", 65, "qty", alignRight:=True)
        UiHelpers.AddColumn(g, "SupplierName", "Preferred supplier", 140)
        UiHelpers.AddColumn(g, "OpenPrNo", "Open PR", 105)
        UiHelpers.AddColumn(g, "StatusText", "Status", 70)
        Card.Preview.TitleColumn = "ListName"
        Card.Preview.Icon = Icons.LowStock
        Card.Preview.Actions.Add(New PreviewAction("Tick for a purchase request", Sub(o)
                                                                                         SetTicked(DirectCast(o, LowStockItem), True)
                                                                                         Card.Grid.Invalidate()
                                                                                     End Sub, primary:=True,
                                                   isAvailable:=Function(o) Not ReadOnlyMode AndAlso Not DirectCast(o, LowStockItem).Selected))

        AddHandler g.CurrentCellDirtyStateChanged,
            Sub(s, e)
                If g.IsCurrentCellDirty AndAlso TypeOf g.CurrentCell Is DataGridViewCheckBoxCell Then
                    g.CommitEdit(DataGridViewDataErrorContexts.Commit)
                End If
            End Sub
        AddHandler g.CellValueChanged,
            Sub(s, e)
                If e.RowIndex < 0 OrElse e.ColumnIndex <> _checkColumn.Index Then Return
                Dim item = TryCast(g.Rows(e.RowIndex).DataBoundItem, LowStockItem)
                If item Is Nothing Then Return
                If item.Selected Then _ticked.Add(item.ProductId) Else _ticked.Remove(item.ProductId)
                UpdateButtons()
            End Sub
        ' Space on any cell of the row ticks it.
        AddHandler g.KeyDown,
            Sub(s, e)
                If e.KeyCode <> Keys.Space OrElse ReadOnlyMode OrElse g.CurrentRow Is Nothing Then Return
                If g.CurrentCell IsNot Nothing AndAlso g.CurrentCell.ColumnIndex = _checkColumn.Index Then Return
                Dim item = TryCast(g.CurrentRow.DataBoundItem, LowStockItem)
                If item Is Nothing Then Return
                e.Handled = True
                SetTicked(item, Not item.Selected)
                g.InvalidateRow(g.CurrentRow.Index)
            End Sub
    End Sub

    Protected Overrides Sub OnLoad(e As EventArgs)
        If ReadOnlyMode Then
            _btnSelectAll.Visible = False
            _btnCreate.Visible = False
            _checkColumn.Visible = False
            Card.Grid.ReadOnly = True
        End If
        If RequestedFilter.HasValue Then
            Dim wanted = RequestedFilter.Value
            RequestedFilter = Nothing
            WithoutReload(Sub() _status.SelectedIndex = If(wanted = StockStatus.Out, 2, If(wanted = StockStatus.Low, 1, 0)))
        End If
        MyBase.OnLoad(e)
    End Sub

    Protected Overrides Function BeginLoad() As Func(Of Action)
        Dim search = _search.Text
        Dim status As StockStatus? = Nothing
        If _status.SelectedIndex = 1 Then status = StockStatus.Low
        If _status.SelectedIndex = 2 Then status = StockStatus.Out
        Return Function()
                   Dim list = _service.GetLowStock(search, Nothing, status)
                   Return Sub()
                              For Each item In list
                                  item.Selected = _ticked.Contains(item.ProductId)
                              Next
                              ' Forget ticks on products that dropped off the list.
                              _ticked.IntersectWith(list.Select(Function(i) i.ProductId))
                              _items = list
                              Card.SetList(list)
                              Dim outCount = list.Where(Function(i) i.Status = StockStatus.Out).Count()
                              Dim onPr = list.Where(Function(i) i.OpenPrNo IsNot Nothing).Count()
                              Card.Subtitle = list.Count & " product(s) · " & outCount & " out of stock · " &
                                              onPr & " already on an open PR"
                              UpdateButtons()
                          End Sub
               End Function
    End Function

    Protected Overrides Sub OnSelectionChanged()
        UpdateButtons()
    End Sub

    Private Sub UpdateButtons()
        Dim count = _ticked.Count
        _btnCreate.Enabled = count > 0
        _btnCreate.Text = If(count > 0, "Create purchase request (" & count & ")", "Create purchase request")
        _btnCreate.Width = Math.Max(96, TextRenderer.MeasureText(_btnCreate.Text, Theme.FontBodySemibold).Width + 36)
        _btnSelectAll.Enabled = _items.Count > 0
        _btnSelectAll.Text = If(_items.Count > 0 AndAlso _items.All(Function(i) i.Selected), "Clear all", "Select all")
    End Sub

    ''' <summary>Double-click on the tick box only ticks; anywhere else opens the preview.</summary>
    Protected Overrides Sub OnRowActivated()
        Dim cell = Card.Grid.CurrentCell
        If cell IsNot Nothing AndAlso cell.ColumnIndex = _checkColumn.Index Then Return
        MyBase.OnRowActivated()
    End Sub

    Private Sub SetTicked(item As LowStockItem, ticked As Boolean)
        item.Selected = ticked
        If ticked Then _ticked.Add(item.ProductId) Else _ticked.Remove(item.ProductId)
        UpdateButtons()
    End Sub

    ''' <summary>Ticks every product that is not already on an open PR (or clears all ticks).</summary>
    Private Sub ToggleAll()
        Card.Grid.EndEdit()
        Dim clear = _items.Count > 0 AndAlso _items.All(Function(i) i.Selected)
        For Each item In _items
            item.Selected = Not clear AndAlso (item.OpenPrNo Is Nothing OrElse item.Selected)
            If item.Selected Then _ticked.Add(item.ProductId) Else _ticked.Remove(item.ProductId)
        Next
        Card.Grid.Invalidate()
        Card.Grid.Refresh()
        UpdateButtons()
    End Sub

    Private Async Sub CreatePurchaseRequest()
        Card.Grid.EndEdit()
        Dim chosen = _items.Where(Function(i) i.Selected).ToList()
        If chosen.Count = 0 Then
            UiHelpers.ShowInfo("Tick the products to order first.")
            Return
        End If
        Dim lines = chosen.Take(12).Select(Function(i) "• " & i.Name & ": " & UiHelpers.FormatQty(i.ReorderQty) & " " & i.Unit &
                                                         If(i.OpenPrNo IsNot Nothing, " (already on " & i.OpenPrNo & ", will be skipped)", ""))
        Dim msg = "Create one purchase request for " & chosen.Count & " product(s)?" & Environment.NewLine & Environment.NewLine &
                  String.Join(Environment.NewLine, lines) & If(chosen.Count > 12, Environment.NewLine & "• … and " & (chosen.Count - 12) & " more", "") &
                  Environment.NewLine & Environment.NewLine & "Each line asks for the product's reorder qty. The PR goes to an Admin for approval."
        If Not UiHelpers.Confirm(msg) Then Return

        Dim ids = chosen.Select(Function(i) i.ProductId).ToList()
        Dim result As PurchaseRequestResult = Nothing
        Dim ok = Await RunWriteAsync(Sub() result = _service.CreateLowStockPurchaseRequest(ids), "No purchase request was created.",
                                     Function() DescribeResult(result))
        If ok Then
            _ticked.Clear()
            UpdateButtons()
        End If
    End Sub

    Private Shared Function DescribeResult(r As PurchaseRequestResult) As String
        If r Is Nothing Then Return Nothing
        Dim text = "Purchase request " & r.PrNo & " was created with " & r.ItemCount & " item(s)." & Environment.NewLine &
                   "It is Pending until an Admin approves it in Procurement."
        If r.Skipped.Count > 0 Then
            text &= Environment.NewLine & Environment.NewLine & "Skipped:" & Environment.NewLine & "• " &
                    String.Join(Environment.NewLine & "• ", r.Skipped)
        End If
        Return text
    End Function

End Class
