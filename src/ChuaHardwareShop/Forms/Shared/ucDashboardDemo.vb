Option Strict On
Option Explicit On

Imports System.Globalization

''' <summary>
''' UI kit preview (debug builds): the Plan.md 7.1 dashboard built from every control in
''' Controls/ with sample data. Real dashboards (Phases 3–6) follow the same layout and load
''' their numbers from DashboardService instead.
''' </summary>
Public Class ucDashboardDemo
    Inherits PageBase

    Private Const LoadDelayMs As Integer = 900
    Private Shared ReadOnly Categories As String() = {"Cement & Aggregates", "Steel & Rebar", "Plumbing", "Electrical", "Paints", "Tools"}

    Private ReadOnly _layout As DashboardLayout
    Private ReadOnly _kpiSales As New KpiCard With {.Label = "Sales today", .Icon = Icons.Cart, .ValueFormat = KpiValueFormat.Peso}
    Private ReadOnly _kpiTx As New KpiCard With {.Label = "Transactions", .Icon = Icons.Order}
    Private ReadOnly _kpiLow As New KpiCard With {.Label = "Low stock items", .Icon = Icons.LowStock, .HigherIsBetter = False}
    Private ReadOnly _kpiPending As New KpiCard With {.Label = "Pending approvals", .Icon = Icons.Check, .DeltaCaption = "vs last week"}
    Private ReadOnly _trend As New ChartCard With {.Title = "Sales trend", .Subtitle = "Last 30 days"}
    Private ReadOnly _split As New ChartCard With {.Title = "Sales by category", .Subtitle = "This month"}
    Private ReadOnly _activity As New TableCard With {.Title = "Recent activity", .Subtitle = "Latest actions across modules", .BadgeColumn = "Status"}
    Private ReadOnly _attention As New ListCard With {.Title = "Needs attention", .Subtitle = "Stock, approvals and deliveries"}
    Private ReadOnly _autoRefresh As New Timer With {.Interval = 60000}
    Private _loadVersion As Integer
    Private _loadedOnce As Boolean
    Private _seed As Integer = 7

    Public Sub New()
        SuspendLayout()
        _layout = DashboardLayout.Build(Me)
        _layout.SetKpis(_kpiSales, _kpiTx, _kpiLow, _kpiPending)
        _layout.SetMainRow(_trend, _split)
        _layout.SetBottomRow(_activity, _attention)
        _trend.SetChips("30 days", "Per hour", "In vs out", "Empty")
        ResumeLayout(True)

        AddHandler _layout.RefreshButton.Click, Sub(s, e) StartLoad()
        AddHandler _layout.RangeChips.SelectedIndexChanged, Sub(s, e) StartLoad()
        AddHandler _trend.FilterChanged, Sub(s, e) ConfigureTrend()
        AddHandler _autoRefresh.Tick, Sub(s, e) StartLoad()
        AddHandler _kpiSales.Click, Sub(s, e) TryNavigate("pos.history")
        AddHandler _kpiTx.Click, Sub(s, e) TryNavigate("pos.history")
        AddHandler _kpiLow.Click, Sub(s, e) TryNavigate("inventory.lowstock")
        AddHandler _kpiPending.Click, Sub(s, e) TryNavigate("procurement.requests")
        AddHandler _attention.ViewAllClicked, Sub(s, e) TryNavigate("inventory.lowstock")
        AddHandler _attention.RowClicked, Sub(s, e) TryNavigate(TryCast(e.Row.Tag, String))
    End Sub

    Protected Overrides Sub OnLoad(e As EventArgs)
        MyBase.OnLoad(e)
        Dim name = If(Session.CurrentUser IsNot Nothing, Session.CurrentUser.FirstName, "")
        _layout.SetGreeting(name, DateTime.Now)
        StartLoad()
    End Sub

    Protected Overrides Sub OnVisibleChanged(e As EventArgs)
        MyBase.OnVisibleChanged(e)
        _autoRefresh.Enabled = Visible
    End Sub

#Region "Loading"

    ''' <summary>Shows skeletons, waits like a real query would, then fills every card.</summary>
    Private Async Sub StartLoad()
        _loadVersion += 1
        Dim version = _loadVersion
        SetLoading(True)
        Await Task.Delay(LoadDelayMs)
        If IsDisposed OrElse version <> _loadVersion Then Return
        _seed += 1
        FillData(animate:=Not _loadedOnce)
        _loadedOnce = True
        SetLoading(False)
    End Sub

    Private Sub SetLoading(loading As Boolean)
        _kpiSales.IsLoading = loading
        _kpiTx.IsLoading = loading
        _kpiLow.IsLoading = loading
        _kpiPending.IsLoading = loading
        _trend.IsLoading = loading
        _split.IsLoading = loading
        _activity.IsLoading = loading
        _attention.IsLoading = loading
    End Sub

    Private Sub FillData(animate As Boolean)
        Dim rnd As New Random(_seed)
        Dim range = _layout.RangeChips.SelectedIndex           ' 0 Today, 1 7 days, 2 30 days, 3 This month
        Dim factor = {1D, 6.6D, 27.5D, 9.2D}(Math.Max(0, range))
        Dim caption = {"vs yesterday", "vs last 7 days", "vs last 30 days", "vs last month"}(Math.Max(0, range))

        _kpiSales.DeltaCaption = caption
        _kpiSales.Delta = 12.4D
        _kpiSales.Sparkline = Enumerable.Range(0, 12).Select(Function(i) CDec(30000 + i * 1500 + rnd.Next(-4000, 4000))).ToList()
        _kpiSales.SetValue(Math.Round(48750.5D * factor + rnd.Next(0, 900)), animate)

        _kpiTx.DeltaCaption = caption
        _kpiTx.Delta = -3.2D
        _kpiTx.Sparkline = Enumerable.Range(0, 12).Select(Function(i) CDec(60 + rnd.Next(-15, 15))).ToList()
        _kpiTx.SetValue(Math.Round(86D * factor), animate)

        _kpiLow.DeltaCaption = "vs yesterday"
        _kpiLow.Delta = 50D
        _kpiLow.SetValue(3D, animate)

        _kpiPending.Delta = 0D
        _kpiPending.SetValue(4D, animate)

        _layout.SetGreeting(If(Session.CurrentUser IsNot Nothing, Session.CurrentUser.FirstName, ""), DateTime.Now)
        _trend.Subtitle = DashboardLayout.RangeItems(Math.Max(0, range)) & " · sample data"
        ConfigureTrend()

        _split.ConfigureDoughnut(Categories, {184500D, 126300D, 58200D, 73900D, 95400D, 41200D}.Select(Function(v) v + rnd.Next(0, 5000)).ToList(),
                                 "this month", True)
        _activity.SetData(BuildActivity())
        _attention.SetRows(BuildAttention())
    End Sub

    ''' <summary>The trend card's chip picks the chart: spline, column, two-series column or the empty state.</summary>
    Private Sub ConfigureTrend()
        If _trend.Chips Is Nothing Then Return
        Dim rnd As New Random(_seed * 31)
        _trend.HideEmpty()
        Select Case _trend.Chips.SelectedIndex
            Case 1
                Dim hours = Enumerable.Range(7, 12).Select(Function(h) DateTime.Today.AddHours(h).ToString("h tt", CultureInfo.InvariantCulture)).ToList()
                Dim values = hours.Select(Function(h, i) CDec(1500 + Math.Sin(i / 2.0) * 1200 + 2200 + rnd.Next(0, 1500))).ToList()
                _trend.ConfigureColumn(hours, values, "Sales", True)
            Case 2
                Dim days = Enumerable.Range(0, 14).Select(Function(i) DateTime.Today.AddDays(i - 13).ToString("MMM d", CultureInfo.InvariantCulture)).ToList()
                Dim stockIn = days.Select(Function(d, i) CDec(If(i Mod 4 = 0, 420 + rnd.Next(0, 200), 40 + rnd.Next(0, 60)))).ToList()
                Dim stockOut = days.Select(Function(d) CDec(90 + rnd.Next(0, 110))).ToList()
                _trend.ConfigureColumn(days, New List(Of ChartSeriesData) From {
                    New ChartSeriesData("Stock in", stockIn),
                    New ChartSeriesData("Stock out", stockOut)}, False)
            Case 3
                _trend.ConfigureSplineArea(New List(Of String), New List(Of Decimal), "Sales", True)
                _trend.ShowEmpty("No sales in this range yet. New sales show up here.", "No data")
            Case Else
                Dim days = Enumerable.Range(0, 30).Select(Function(i) DateTime.Today.AddDays(i - 29).ToString("MMM d", CultureInfo.InvariantCulture)).ToList()
                Dim values = days.Select(Function(d, i) CDec(38000 + i * 420 + Math.Sin(i / 3.0) * 6000 + rnd.Next(-3000, 3000))).ToList()
                _trend.ConfigureSplineArea(days, values, "Sales", True)
        End Select
    End Sub

    Private Shared Function BuildActivity() As DataTable
        Dim t As New DataTable()
        t.Columns.Add("Time")
        t.Columns.Add("User")
        t.Columns.Add("Module")
        t.Columns.Add("Action")
        t.Columns.Add("Status")
        Dim nowTime = DateTime.Now
        Dim rows = {
            ({"Maria Santos", "POS", "Sale INV-20261209-0283", "Completed"}, 4),
            ({"Shop Administrator", "Procurement", "Approved PO-2026-0012", "Approved"}, 18),
            ({"Ana Villanueva", "Procurement", "Created PR-2026-0007", "Pending"}, 35),
            ({"Jose Ramirez", "Inventory", "Stock adjustment: Teflon Tape", "Pending"}, 52),
            ({"Maria Santos", "POS", "Void INV-20261209-0279", "Voided"}, 75),
            ({"Ana Villanueva", "Procurement", "Sent PO-2026-0013", "Ordered"}, 96),
            ({"Jose Ramirez", "Inventory", "Damaged: Latex Paint White 4 L", "Damaged"}, 130),
            ({"Shop Administrator", "Admin", "Updated VAT settings", "Draft"}, 190)
        }
        For Each r In rows
            Dim values = r.Item1
            t.Rows.Add(nowTime.AddMinutes(-r.Item2).ToString("h:mm tt", CultureInfo.InvariantCulture), values(0), values(1), values(2), values(3))
        Next
        Return t
    End Function

    Private Shared Function BuildAttention() As List(Of ListCardRow)
        Return New List(Of ListCardRow) From {
            New ListCardRow With {.Icon = Icons.LowStock, .IconColor = Theme.Warning, .Title = "Portland Cement Type 1 40 kg",
                                  .Subtitle = "18 bags left · reorder at 50", .BadgeText = "Low stock", .Badge = BadgeKind.Warning, .Tag = "inventory.lowstock"},
            New ListCardRow With {.Icon = Icons.LowStock, .IconColor = Theme.Warning, .Title = "Teflon Tape 1/2 in x 10 m",
                                  .Subtitle = "8 pcs left · reorder at 30", .BadgeText = "Low stock", .Badge = BadgeKind.Warning, .Tag = "inventory.lowstock"},
            New ListCardRow With {.Icon = Icons.Damaged, .IconColor = Theme.Danger, .Title = "Latex Paint White 4 L",
                                  .Subtitle = "5 gal left · 2 damaged", .BadgeText = "Critical", .Badge = BadgeKind.Danger, .Tag = "inventory.damaged"},
            New ListCardRow With {.Icon = Icons.Order, .IconColor = Theme.FromHex("#0284C7"), .Title = "PO-2026-0013",
                                  .Subtitle = "Cagayan Valley Builders Supply", .BadgeText = "For approval", .Badge = BadgeKind.Info, .Tag = "procurement.orders"},
            New ListCardRow With {.Icon = Icons.Receive, .IconColor = Theme.Success, .Title = "Delivery GR-2026-0009",
                                  .Subtitle = "Northern Luzon Steel · received today", .BadgeText = "Received", .Badge = BadgeKind.Success, .Tag = "procurement.receiving"},
            New ListCardRow With {.Icon = Icons.Request, .IconColor = Theme.Muted, .Title = "PR-2026-0007",
                                  .Subtitle = "Draft by Ana Villanueva", .BadgeText = "Draft", .Badge = BadgeKind.Neutral, .Tag = "procurement.requests"},
            New ListCardRow With {.Icon = Icons.Cart, .Title = "Today's sales target", .Subtitle = "78 % reached", .Value = UiHelpers.FormatPeso(48750D, 0)}
        }
    End Function

#End Region

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then
            _autoRefresh.Stop()
            _autoRefresh.Dispose()
        End If
        MyBase.Dispose(disposing)
    End Sub

End Class
