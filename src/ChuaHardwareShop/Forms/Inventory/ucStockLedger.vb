Option Strict On
Option Explicit On

''' <summary>
''' Stock ledger (Plan.md 8.3): every stock movement with its running balance. Pick one product to read it
''' oldest-first with an opening / in / out / closing summary; "All products" lists the newest movements first.
''' </summary>
Public Class ucStockLedger
    Inherits ListPageBase

    Private Shared ReadOnly AllProducts As New LookupItem(0, "All products")
    Private Shared ReadOnly RangeItems As String() = {"7 days", "30 days", "90 days", "This year", "All"}

    Private ReadOnly _service As New InventoryService()
    Private ReadOnly _product As ModernComboBox
    Private ReadOnly _range As New ChipGroup With {.Margin = New Padding(0, 9, 8, 0)}
    Private ReadOnly _type As ModernComboBox
    Private _productsLoaded As Boolean

    Public Sub New()
        _product = AddFilter(320, AllProducts)
        _product.Searchable = True
        Filters.Controls.Add(_range)
        _range.SetItems(RangeItems)
        _range.SelectedIndex = 1
        AddHandler _range.SelectedIndexChanged, Sub(s, e) ReloadData()

        Dim types As New List(Of String) From {"All types"}
        types.AddRange(AllMovementTypes().Select(Function(t) MovementTypeName(t)))
        _type = AddFilter(170, types.ToArray())

        Card.Title = "Stock ledger"
        Card.EmptyMessage = "No stock movements in this range."
        Dim g = Card.Grid
        UiHelpers.AddColumn(g, "CreatedAt", "Date", 125, "date")
        UiHelpers.AddColumn(g, "ProductName", "Product", 210)
        Card.Preview.TitleColumn = "ProductName"
        Card.Preview.Icon = Icons.Ledger
        UiHelpers.AddColumn(g, "TypeText", "Type", 100)
        UiHelpers.AddColumn(g, "ReferenceText", "Reference", 110)
        UiHelpers.AddColumn(g, "QtyIn", "In", 60, "qty", alignRight:=True)
        UiHelpers.AddColumn(g, "QtyOut", "Out", 60, "qty", alignRight:=True)
        UiHelpers.AddColumn(g, "BalanceAfter", "Balance", 70, "qty", alignRight:=True)
        UiHelpers.AddColumn(g, "UserName", "User", 110)
        UiHelpers.AddColumn(g, "Remarks", "Remarks", 170)
        ColorInOut()
    End Sub

    ''' <summary>Paints the In column green and the Out column red.</summary>
    Private Sub ColorInOut()
        Dim green = Theme.FromHex("#15803D")
        Dim red = Theme.FromHex("#B91C1C")
        AddHandler Card.Grid.CellFormatting,
            Sub(s, e)
                If e.RowIndex < 0 OrElse e.ColumnIndex < 0 Then Return
                Dim name = Card.Grid.Columns(e.ColumnIndex).Name
                Dim c As Color
                If name = "QtyIn" Then
                    c = green
                ElseIf name = "QtyOut" Then
                    c = red
                Else
                    Return
                End If
                e.CellStyle.ForeColor = c
                e.CellStyle.SelectionForeColor = c
            End Sub
    End Sub

    ''' <summary>Opens the ledger on one product (used by other pages).</summary>
    Public Property InitialProductId As Integer

    ''' <summary>[from, to) for the selected range chip; Nothing = no limit.</summary>
    Private Sub GetRange(ByRef fromDate As DateTime?, ByRef toDate As DateTime?)
        Dim today = DateTime.Today
        toDate = today.AddDays(1)
        Select Case _range.SelectedIndex
            Case 0 : fromDate = today.AddDays(-6)
            Case 1 : fromDate = today.AddDays(-29)
            Case 2 : fromDate = today.AddDays(-89)
            Case 3 : fromDate = New DateTime(today.Year, 1, 1)
            Case Else
                fromDate = Nothing
                toDate = Nothing
        End Select
    End Sub

    Protected Overrides Function BeginLoad() As Func(Of Action)
        Dim fromDate As DateTime?, toDate As DateTime?
        GetRange(fromDate, toDate)
        Dim selected = TryCast(_product.SelectedItem, Product)
        Dim productId = If(selected Is Nothing, CType(Nothing, Integer?), selected.ProductId)
        If Not _productsLoaded AndAlso InitialProductId <> 0 Then productId = InitialProductId
        Dim type = If(_type.SelectedIndex > 0, CType(_type.SelectedIndex - 1, StockMovementType), CType(Nothing, StockMovementType?))
        Dim needProducts = Not _productsLoaded
        Dim rangeText = If(_range.SelectedItem = "All", "All dates", "Last " & _range.SelectedItem)
        If _range.SelectedIndex = 3 Then rangeText = "This year"

        Return Function()
                   Dim products = If(needProducts, _service.GetProductPicker(), Nothing)
                   Dim rows = _service.GetLedger(productId, fromDate, toDate, type)
                   Dim unit = If(rows.Count > 0, rows(0).Unit, If(selected IsNot Nothing, selected.Unit, ""))
                   Dim summary = If(productId.HasValue, _service.GetLedgerSummary(productId.Value, fromDate, toDate, rows, unit), Nothing)
                   Return Sub()
                              If products IsNot Nothing Then LoadProducts(products, productId)
                              Card.SetList(rows)
                              Card.Subtitle = Describe(rows, summary, rangeText, type.HasValue)
                          End Sub
               End Function
    End Function

    Private Shared Function Describe(rows As List(Of StockMovement), s As LedgerSummary, rangeText As String, filtered As Boolean) As String
        If s Is Nothing Then
            Return rangeText & " · " & rows.Count & " movement(s), newest first" & If(rows.Count >= 5000, " (first 5,000)", "")
        End If
        Dim u = If(String.IsNullOrEmpty(s.Unit), "", " " & s.Unit)
        Return rangeText & " · opening " & UiHelpers.FormatQty(s.OpeningBalance) & u &
               " · in +" & UiHelpers.FormatQty(s.TotalIn) & If(filtered, " (filtered)", "") &
               " · out " & ChrW(&H2212) & UiHelpers.FormatQty(s.TotalOut) &
               " · closing " & UiHelpers.FormatQty(s.ClosingBalance) & u
    End Function

    ''' <summary>Fills the product picker once ("All products" first), without another load.</summary>
    Private Sub LoadProducts(products As List(Of Product), selectId As Integer?)
        _productsLoaded = True
        Dim items As New List(Of Object) From {AllProducts}
        items.AddRange(products)
        WithoutReload(
            Sub()
                _product.SetItems(items)
                If selectId.HasValue Then _product.SelectWhere(Function(o) TypeOf o Is Product AndAlso DirectCast(o, Product).ProductId = selectId.Value)
            End Sub)
    End Sub

End Class
