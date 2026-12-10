Option Strict On
Option Explicit On

Imports System.Globalization

''' <summary>
''' Price history (Plan.md 8.4): the last delivered cost of every product per supplier, the cost before it (change in
''' red when it went up, green when down), lowest and highest cost and the product's cost now. Double-click a row for
''' every delivery of that product from that supplier.
''' </summary>
Public Class ucPriceHistory
    Inherits ListPageBase

    Private ReadOnly _service As New ProcurementService()
    Private ReadOnly _search As ModernTextBox
    Private ReadOnly _supplier As ModernComboBox
    Private ReadOnly _btnDetails As Button

    Public Sub New()
        _search = AddSearch("Search product, SKU or supplier", 300)
        _supplier = AddFilter(230, New LookupItem(0, "All suppliers"))
        _btnDetails = AddButton("Deliveries", False, AddressOf ShowDetails)

        Card.Title = "Price history"
        Card.EmptyMessage = "No deliveries have been received yet."
        Dim g = Card.Grid
        UiHelpers.CompactGrid(g)
        UiHelpers.AddColumn(g, "ProductName", "Product", 215)
        UiHelpers.AddColumn(g, "SupplierName", "Supplier", 165)
        UiHelpers.AddColumn(g, "LastCost", "Last cost", 85, "peso", alignRight:=True)
        UiHelpers.AddColumn(g, "PreviousCost", "Previous price", 95, "peso", alignRight:=True)
        UiHelpers.AddColumn(g, "ChangeText", "Change", 125, alignRight:=True)
        UiHelpers.AddColumn(g, "RangeText", "Lowest – highest", 140, alignRight:=True)
        UiHelpers.AddColumn(g, "LastReceivedAt", "Last delivery", 100, "MMM d, yyyy")
        UiHelpers.AddColumn(g, "ReceiptCount", "Deliveries", 80, alignRight:=True)
        UiHelpers.AddColumn(g, "CurrentCost", "Cost now", 85, "peso", alignRight:=True)
        frmSupplierHistory.ColorChange(g)
    End Sub

    Protected Overrides Sub OnLoad(e As EventArgs)
        MyBase.OnLoad(e)
        LoadSuppliers()
    End Sub

    Private Async Sub LoadSuppliers()
        Try
            Dim list = Await Task.Run(Function() _service.GetSupplierLookups())
            If IsDisposed Then Return
            Dim items As New List(Of LookupItem) From {New LookupItem(0, "All suppliers")}
            items.AddRange(list)
            WithoutReload(Sub() _supplier.SetItems(items, 0))
        Catch ex As Exception
            Trace.TraceWarning("Supplier filter: " & ex.Message)
        End Try
    End Sub

    Protected Overrides Function BeginLoad() As Func(Of Action)
        Dim search = _search.Text
        Dim sup = TryCast(_supplier.SelectedItem, LookupItem)
        Dim supplierId = If(sup Is Nothing OrElse sup.Id = 0, CType(Nothing, Integer?), sup.Id)
        Return Function()
                   Dim list = _service.GetPriceHistory(search, supplierId)
                   Return Sub()
                              Card.SetList(list)
                              Dim up = list.Where(Function(r) r.PreviousCost.HasValue AndAlso r.LastCost > r.PreviousCost.Value).Count()
                              Dim down = list.Where(Function(r) r.PreviousCost.HasValue AndAlso r.LastCost < r.PreviousCost.Value).Count()
                              Card.Subtitle = list.Count & " product / supplier pair(s) · last cost went up on " & up & ", down on " & down
                          End Sub
               End Function
    End Function

    Protected Overrides Sub OnSelectionChanged()
        _btnDetails.Enabled = SelectedItem(Of PriceHistoryRow)() IsNot Nothing
    End Sub

    Protected Overrides Sub OnRowActivated()
        ShowDetails()
    End Sub

    Private Async Sub ShowDetails()
        Dim row = SelectedItem(Of PriceHistoryRow)()
        If row Is Nothing Then Return
        Dim entries As List(Of PriceHistoryEntry)
        UseWaitCursor = True
        Try
            entries = Await Task.Run(Function() _service.GetPriceEntries(row.ProductId, row.SupplierId))
        Catch ex As Exception
            UseWaitCursor = False
            UiHelpers.ShowFailure("The deliveries could not be loaded.", ex)
            Return
        End Try
        UseWaitCursor = False
        If IsDisposed Then Return
        Dim lines = entries.Take(20).Select(
            Function(x) x.ReceivedAt.ToString("MMM d, yyyy", CultureInfo.InvariantCulture) & "   " & x.GrNo & " / " & x.PoNo & "   " &
                        UiHelpers.FormatQty(x.Qty) & " " & row.Unit & " @ " & UiHelpers.FormatPeso(x.UnitCost))
        UiHelpers.ShowInfo(row.ProductName & " from " & row.SupplierName & Environment.NewLine & Environment.NewLine &
                           String.Join(Environment.NewLine, lines) &
                           If(entries.Count > 20, Environment.NewLine & "… and " & (entries.Count - 20) & " older", ""),
                           "Price history")
    End Sub

End Class
