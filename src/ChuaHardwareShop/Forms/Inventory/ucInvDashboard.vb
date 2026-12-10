Option Strict On
Option Explicit On

Imports System.Globalization

''' <summary>
''' Inventory dashboard (Plan.md 7.1, Inventory row): Total SKUs, stock value, low and out-of-stock KPIs;
''' stock in vs out (two-series column); stock value by category (doughnut); recent movements and the
''' low-stock list with "Create PR". Data comes from <see cref="DashboardService"/> on a worker thread.
''' </summary>
Public Class ucInvDashboard
    Inherits PageBase

    Private Const DefaultRange As Integer = 2      ' 30 days

    Private ReadOnly _service As New DashboardService()
    Private ReadOnly _inventory As New InventoryService()
    Private ReadOnly _layout As DashboardLayout
    Private ReadOnly _kpiSkus As New KpiCard With {.Label = "Total SKUs", .Icon = Icons.Package}
    Private ReadOnly _kpiValue As New KpiCard With {.Label = "Stock value (cost)", .Icon = Icons.Chart, .ValueFormat = KpiValueFormat.Peso}
    Private ReadOnly _kpiLow As New KpiCard With {.Label = "Low stock", .Icon = Icons.LowStock, .HigherIsBetter = False}
    Private ReadOnly _kpiOut As New KpiCard With {.Label = "Out of stock", .Icon = Icons.Damaged, .HigherIsBetter = False}
    Private ReadOnly _flow As New ChartCard With {.Title = "Stock in vs out", .Subtitle = ""}
    Private ReadOnly _categories As New ChartCard With {.Title = "Stock value by category", .Subtitle = "At cost, active products"}
    Private ReadOnly _recent As New TableCard With {.Title = "Recent movements", .Subtitle = "Latest stock ledger entries"}
    Private ReadOnly _lowList As New ListCard With {.Title = "Low stock", .Subtitle = "At or below the reorder level"}
    Private ReadOnly _btnCreatePr As New Button With {.Text = "Create PR", .Height = 36, .Width = 104, .Margin = New Padding(0, 0, 12, 0)}
    Private ReadOnly _autoRefresh As New Timer With {.Interval = 60000}
    Private _loadVersion As Integer
    Private _loadedOnce As Boolean
    Private _data As InventoryDashboardData

    Public Sub New()
        SuspendLayout()
        _layout = DashboardLayout.Build(Me)
        _layout.SetKpis(_kpiSkus, _kpiValue, _kpiLow, _kpiOut)
        _layout.SetMainRow(_flow, _categories)
        _layout.SetBottomRow(_recent, _lowList)
        _layout.RangeChips.SelectedIndex = DefaultRange

        Dim g = _recent.Grid
        g.AutoGenerateColumns = False
        UiHelpers.AddColumn(g, "CreatedAt", "When", 95, "MMM d, h:mm tt")
        UiHelpers.AddColumn(g, "ProductName", "Product", 200)
        UiHelpers.AddColumn(g, "TypeText", "Type", 90)
        UiHelpers.AddColumn(g, "QtyText", "Qty", 60, alignRight:=True)
        UiHelpers.AddColumn(g, "UserName", "By", 100)
        _recent.EmptyMessage = "No stock movements yet."
        ColorQtyColumn(g)

        UiHelpers.StyleSecondaryButton(_btnCreatePr)
        _lowList.Header.Actions.Controls.Add(_btnCreatePr)
        _lowList.Header.Actions.Controls.SetChildIndex(_btnCreatePr, 0)
        _lowList.EmptyMessage = "All stocked up. Nothing is at its reorder level."
        ResumeLayout(True)

        AddHandler _layout.RefreshButton.Click, Sub(s, e) StartLoad(quiet:=False)
        AddHandler _layout.RangeChips.SelectedIndexChanged, Sub(s, e) StartLoad(quiet:=False)
        AddHandler _autoRefresh.Tick, Sub(s, e) StartLoad(quiet:=True)
        AddHandler _kpiSkus.Click, Sub(s, e) TryNavigate("inventory.products")
        AddHandler _kpiValue.Click, Sub(s, e) TryNavigate("inventory.products")
        AddHandler _kpiLow.Click, Sub(s, e) OpenLowStock(StockStatus.Low)
        AddHandler _kpiOut.Click, Sub(s, e) OpenLowStock(StockStatus.Out)
        AddHandler _lowList.ViewAllClicked, Sub(s, e) OpenLowStock(Nothing)
        AddHandler _lowList.RowClicked, Sub(s, e) OpenLowStock(Nothing)
        AddHandler _btnCreatePr.Click, Sub(s, e) CreatePurchaseRequest()
    End Sub

    Protected Overrides Sub OnLoad(e As EventArgs)
        MyBase.OnLoad(e)
        If DesignMode Then Return
        _btnCreatePr.Visible = Not ReadOnlyMode
        _layout.SetGreeting(If(Session.CurrentUser IsNot Nothing, Session.CurrentUser.FirstName, ""), DateTime.Now)
        StartLoad(quiet:=False)
    End Sub

    Protected Overrides Sub OnVisibleChanged(e As EventArgs)
        MyBase.OnVisibleChanged(e)
        _autoRefresh.Enabled = Visible
    End Sub

    Private Sub OpenLowStock(filter As StockStatus?)
        ucLowStock.RequestedFilter = filter
        If Not TryNavigate("inventory.lowstock") Then ucLowStock.RequestedFilter = Nothing
    End Sub

    Private Shared Sub ColorQtyColumn(g As DataGridView)
        AddHandler g.CellFormatting,
            Sub(s, e)
                If e.RowIndex < 0 OrElse e.ColumnIndex < 0 OrElse g.Columns(e.ColumnIndex).Name <> "QtyText" Then Return
                Dim text = Convert.ToString(e.Value, CultureInfo.InvariantCulture)
                If String.IsNullOrEmpty(text) Then Return
                Dim c = If(text.StartsWith("-", StringComparison.Ordinal), Theme.FromHex("#B91C1C"), Theme.FromHex("#15803D"))
                e.CellStyle.ForeColor = c
                e.CellStyle.SelectionForeColor = c
                e.CellStyle.Font = Theme.FontBodySemibold
            End Sub
    End Sub

#Region "Loading"

    ''' <summary>
    ''' Loads every card. Skeletons show on the first load and on manual refreshes; the 60 s auto-refresh
    ''' is silent. An older load never overwrites a newer one.
    ''' </summary>
    Private Async Sub StartLoad(quiet As Boolean)
        _loadVersion += 1
        Dim version = _loadVersion
        Dim range = CType(Math.Max(0, _layout.RangeChips.SelectedIndex), DashboardRange)
        Dim showSkeletons = Not quiet OrElse Not _loadedOnce
        If showSkeletons Then SetLoading(True)

        Dim data As InventoryDashboardData
        Try
            data = Await Task.Run(Function() _service.GetInventoryDashboardAsync(range))
        Catch ex As Exception
            If IsDisposed OrElse version <> _loadVersion Then Return
            If showSkeletons Then SetLoading(False)
            If quiet Then ErrorLog.Write("Dashboard auto-refresh", ex) Else UiHelpers.ShowFailure("The dashboard could not be loaded.", ex)
            Return
        End Try
        If IsDisposed OrElse version <> _loadVersion Then Return

        _data = data
        Fill(data, animate:=Not _loadedOnce)
        _loadedOnce = True
        If showSkeletons Then SetLoading(False)
    End Sub

    Private Sub SetLoading(loading As Boolean)
        _kpiSkus.IsLoading = loading
        _kpiValue.IsLoading = loading
        _kpiLow.IsLoading = loading
        _kpiOut.IsLoading = loading
        _flow.IsLoading = loading
        _categories.IsLoading = loading
        _recent.IsLoading = loading
        _lowList.IsLoading = loading
    End Sub

    Private Sub Fill(d As InventoryDashboardData, animate As Boolean)
        _layout.SetGreeting(If(Session.CurrentUser IsNot Nothing, Session.CurrentUser.FirstName, ""), DateTime.Now)
        _kpiSkus.SetValue(d.TotalSkus, animate)
        _kpiValue.SetValue(d.StockValue, animate)
        _kpiLow.SetValue(d.LowStockCount, animate)
        _kpiOut.SetValue(d.OutOfStockCount, animate)

        _flow.Subtitle = d.FlowSubtitle
        _flow.HideEmpty()
        _flow.ConfigureColumn(d.FlowLabels, New List(Of ChartSeriesData) From {
            New ChartSeriesData("Stock in", d.StockIn),
            New ChartSeriesData("Stock out", d.StockOut)}, False)
        If d.StockIn.All(Function(v) v = 0D) AndAlso d.StockOut.All(Function(v) v = 0D) Then
            _flow.ShowEmpty("No stock came in or went out in this range.", "No movements")
        End If

        _categories.HideEmpty()
        _categories.ConfigureDoughnut(d.CategoryNames, d.CategoryValues, "at cost", True)
        If d.CategoryValues.Sum() <= 0D Then _categories.ShowEmpty("No stock on hand to value yet.", "No stock")

        _recent.SetList(d.RecentMovements)
        _lowList.Subtitle = If(d.LowStockCount + d.OutOfStockCount > d.LowStockItems.Count,
                               "Most urgent " & d.LowStockItems.Count & " of " & (d.LowStockCount + d.OutOfStockCount),
                               "At or below the reorder level")
        _lowList.SetRows(d.LowStockItems.Select(AddressOf ToRow))
        _btnCreatePr.Enabled = d.LowStockItems.Any(Function(i) i.OpenPrNo Is Nothing)
    End Sub

    Private Shared Function ToRow(i As LowStockItem) As ListCardRow
        Dim isOut = i.Status = StockStatus.Out
        Dim subtitle = UiHelpers.FormatQty(i.StockQty) & " " & i.Unit & " left · reorder at " & UiHelpers.FormatQty(i.ReorderLevel)
        If i.OpenPrNo IsNot Nothing Then subtitle &= " · on " & i.OpenPrNo
        Return New ListCardRow With {
            .Icon = If(isOut, Icons.Damaged, Icons.LowStock),
            .IconColor = If(isOut, Theme.Danger, Theme.Warning),
            .Title = i.Name,
            .Subtitle = subtitle,
            .BadgeText = If(isOut, "Out", "Low"),
            .Badge = If(isOut, BadgeKind.Danger, BadgeKind.Warning),
            .Tag = i.ProductId
        }
    End Function

#End Region

    ''' <summary>One PR for every listed low-stock product that is not already on an open PR.</summary>
    Private Async Sub CreatePurchaseRequest()
        If _data Is Nothing OrElse ReadOnlyMode Then Return
        Dim items = _data.LowStockItems.Where(Function(i) i.OpenPrNo Is Nothing).ToList()
        If items.Count = 0 Then
            UiHelpers.ShowInfo("Every product in this list is already on an open purchase request.")
            Return
        End If
        If Not UiHelpers.Confirm("Create one purchase request for these " & items.Count & " product(s)?" & Environment.NewLine & Environment.NewLine &
                                 String.Join(Environment.NewLine, items.Select(Function(i) "• " & i.Name & ": " & UiHelpers.FormatQty(i.ReorderQty) & " " & i.Unit)) &
                                 Environment.NewLine & Environment.NewLine & "To pick products one by one, use the Low stock page.") Then Return

        Dim ids = items.Select(Function(i) i.ProductId).ToList()
        _btnCreatePr.Enabled = False
        UseWaitCursor = True
        Dim result As PurchaseRequestResult = Nothing
        Dim failure As Exception = Nothing
        Try
            result = Await Task.Run(Function() _inventory.CreateLowStockPurchaseRequest(ids))
        Catch ex As Exception
            failure = ex
        End Try
        If IsDisposed Then Return
        UseWaitCursor = False
        _btnCreatePr.Enabled = True
        If failure IsNot Nothing Then
            UiHelpers.ShowFailure("No purchase request was created.", failure)
            Return
        End If
        Dim msg = "Purchase request " & result.PrNo & " was created with " & result.ItemCount & " item(s). It is Pending until an Admin approves it."
        If result.Skipped.Count > 0 Then msg &= Environment.NewLine & Environment.NewLine & "Skipped:" & Environment.NewLine & "• " &
                                                String.Join(Environment.NewLine & "• ", result.Skipped)
        UiHelpers.ShowInfo(msg)
        StartLoad(quiet:=True)
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then
            _autoRefresh.Stop()
            _autoRefresh.Dispose()
        End If
        MyBase.Dispose(disposing)
    End Sub

End Class
