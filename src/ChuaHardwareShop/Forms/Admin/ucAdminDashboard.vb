Option Strict On
Option Explicit On

Imports System.Globalization

''' <summary>
''' Admin dashboard (Plan.md 7.1, Admin row; section 5 rows 9–10): store-wide KPIs for the chosen range (sales, transactions,
''' low stock, pending approvals) with deltas vs the comparison period and sparklines; the sales trend with the previous
''' period as a dashed line; sales by category; recent activity from the audit log; and "needs attention" (POs for approval,
''' out-of-stock and low-stock products, open damage reports). Every row opens the page that deals with it, in that
''' module's colors. Loads on a worker thread, refreshes quietly every 60 s while visible.
''' </summary>
Public Class ucAdminDashboard
    Inherits PageBase

    Private Const DefaultRange As Integer = 0      ' Today

    Private ReadOnly _service As New DashboardService()
    Private ReadOnly _layout As DashboardLayout
    Private ReadOnly _kpiSales As New KpiCard With {.Label = "Sales", .Icon = Icons.PosModule, .ValueFormat = KpiValueFormat.Peso}
    Private ReadOnly _kpiTx As New KpiCard With {.Label = "Transactions", .Icon = Icons.Cart}
    Private ReadOnly _kpiLow As New KpiCard With {.Label = "Low stock", .Icon = Icons.LowStock, .HigherIsBetter = False}
    Private ReadOnly _kpiPending As New KpiCard With {.Label = "Pending approvals", .Icon = Icons.Approvals, .HigherIsBetter = False}
    Private ReadOnly _trend As New ChartCard With {.Title = "Sales trend", .Subtitle = ""}
    Private ReadOnly _categories As New ChartCard With {.Title = "Sales by category", .Subtitle = ""}
    Private ReadOnly _activity As New ListCard With {.Title = "Recent activity", .Subtitle = "Audit log, newest first"}
    Private ReadOnly _attention As New ListCard With {.Title = "Needs attention", .Subtitle = ""}
    Private ReadOnly _autoRefresh As New Timer With {.Interval = 60000}
    Private _loadVersion As Integer
    Private _loadedOnce As Boolean

    Public Sub New()
        SuspendLayout()
        _layout = DashboardLayout.Build(Me)
        _layout.SetKpis(_kpiSales, _kpiTx, _kpiLow, _kpiPending)
        _layout.SetMainRow(_trend, _categories)
        _layout.SetBottomRow(_activity, _attention)
        _layout.RangeChips.SelectedIndex = DefaultRange
        _activity.EmptyMessage = "Nothing has been logged yet."
        _attention.EmptyMessage = "All clear. Nothing needs attention."
        ResumeLayout(True)

        AddHandler _layout.RefreshButton.Click, Sub(s, e) StartLoad(quiet:=False)
        AddHandler _layout.RangeChips.SelectedIndexChanged, Sub(s, e) StartLoad(quiet:=False)
        AddHandler _autoRefresh.Tick, Sub(s, e) StartLoad(quiet:=True)
        AddHandler _kpiSales.Click, Sub(s, e) TryNavigate("pos.history")
        AddHandler _kpiTx.Click, Sub(s, e) TryNavigate("pos.history")
        AddHandler _kpiLow.Click, Sub(s, e) OpenLowStock(Nothing)
        AddHandler _kpiPending.Click, Sub(s, e) TryNavigate("admin.approvals")
        AddHandler _activity.ViewAllClicked, Sub(s, e) TryNavigate("admin.audit")
        AddHandler _activity.RowClicked, Sub(s, e) TryNavigate("admin.audit")
        AddHandler _attention.ViewAllClicked, Sub(s, e) TryNavigate("admin.approvals")
        AddHandler _attention.RowClicked, Sub(s, e) OpenAttention(TryCast(e.Row.Tag, AttentionItem))
    End Sub

    Protected Overrides Sub OnLoad(e As EventArgs)
        MyBase.OnLoad(e)
        If DesignMode Then Return
        _layout.SetGreeting(If(Session.CurrentUser IsNot Nothing, Session.CurrentUser.FirstName, ""), DateTime.Now)
        StartLoad(quiet:=False)
    End Sub

    Protected Overrides Sub OnVisibleChanged(e As EventArgs)
        MyBase.OnVisibleChanged(e)
        _autoRefresh.Enabled = Visible
    End Sub

#Region "Navigation"

    Private Sub OpenLowStock(filter As StockStatus?)
        ucLowStock.RequestedFilter = filter
        If Not TryNavigate("inventory.lowstock") Then ucLowStock.RequestedFilter = Nothing
    End Sub

    Private Sub OpenAttention(item As AttentionItem)
        If item Is Nothing Then Return
        Select Case item.Kind
            Case AttentionKind.PurchaseOrderForApproval
                ucPurchaseOrders.RequestedFilter = 1          ' For approval
                ucPurchaseOrders.RequestedPoId = item.TargetId
                If Not TryNavigate("procurement.orders") Then
                    ucPurchaseOrders.RequestedFilter = Nothing
                    ucPurchaseOrders.RequestedPoId = Nothing
                End If
            Case AttentionKind.OutOfStock
                OpenLowStock(StockStatus.Out)
            Case AttentionKind.LowStock
                OpenLowStock(StockStatus.Low)
            Case AttentionKind.Damaged
                TryNavigate("inventory.damaged")
        End Select
    End Sub

#End Region

#Region "Loading"

    ''' <summary>
    ''' Loads every card. Skeletons show on the first load, on manual refreshes and when the range changes; the 60 s
    ''' auto-refresh is silent. An older load never overwrites a newer one.
    ''' </summary>
    Private Async Sub StartLoad(quiet As Boolean)
        _loadVersion += 1
        Dim version = _loadVersion
        Dim range = CType(Math.Max(0, _layout.RangeChips.SelectedIndex), DashboardRange)
        Dim showSkeletons = Not quiet OrElse Not _loadedOnce
        If showSkeletons Then SetLoading(True)

        Dim data As AdminDashboardData
        Try
            data = Await Task.Run(Function() _service.GetAdminDashboardAsync(range))
        Catch ex As Exception
            If IsDisposed OrElse version <> _loadVersion Then Return
            If showSkeletons Then SetLoading(False)
            If quiet Then ErrorLog.Write("Dashboard auto-refresh", ex) Else UiHelpers.ShowFailure("The dashboard could not be loaded.", ex)
            Return
        End Try
        If IsDisposed OrElse version <> _loadVersion Then Return

        Fill(data, animate:=Not _loadedOnce)
        _loadedOnce = True
        If showSkeletons Then SetLoading(False)
    End Sub

    Private Sub SetLoading(loading As Boolean)
        _kpiSales.IsLoading = loading
        _kpiTx.IsLoading = loading
        _kpiLow.IsLoading = loading
        _kpiPending.IsLoading = loading
        _trend.IsLoading = loading
        _categories.IsLoading = loading
        _activity.IsLoading = loading
        _attention.IsLoading = loading
    End Sub

    Private Sub Fill(d As AdminDashboardData, animate As Boolean)
        Dim p = d.Period
        _layout.SetGreeting(If(Session.CurrentUser IsNot Nothing, Session.CurrentUser.FirstName, ""), d.LoadedAt)
        Dim periodWord = If(p.Range = DashboardRange.Today, "today", "· " & p.Label.ToLowerInvariant())

        SetKpi(_kpiSales, d.Sales, "Sales " & periodWord, p.CompareCaption, animate)
        SetKpi(_kpiTx, d.Transactions, "Transactions " & periodWord, p.CompareCaption, animate)
        SetKpi(_kpiLow, d.LowStock, "Low stock", p.CompareCaption, animate)
        SetKpi(_kpiPending, d.PendingApprovals, "Pending approvals", "new " & p.CompareCaption, animate)

        ' Main chart: sales trend with the comparison period dashed behind it. The dashed line shows whole days, but the
        ' totals here are the KPI's like-for-like figures (the previous period cut at the same time of day).
        _trend.Subtitle = "All cashiers · " & p.Label & If(p.ByHour, " · per hour", " · per day") &
                          " · " & UiHelpers.FormatPeso(d.Sales.Value, 0) & " vs " & UiHelpers.FormatPeso(d.Sales.Previous, 0) &
                          " " & p.CompareCaption.Replace("vs ", "")
        _trend.HideEmpty()
        _trend.ConfigureSplineArea(d.TrendLabels, d.TrendValues, If(p.ByHour, "Today", "This period"), True, d.TrendPrevious, p.PreviousName)
        If d.TrendValues.All(Function(v) v = 0D) AndAlso d.TrendPrevious.All(Function(v) v = 0D) Then
            _trend.ShowEmpty("No completed sales in this period or the one before.", "No sales yet")
        End If

        ' Side card: sales by category.
        _categories.Subtitle = p.Label & " · completed sales"
        _categories.HideEmpty()
        If d.CategoryValues.Count = 0 Then
            _categories.ShowEmpty("No sales in this period.", "No sales yet")
        Else
            _categories.ConfigureDoughnut(d.CategoryNames, d.CategoryValues, "sales", True, showPercent:=True)
        End If

        _activity.SetRows(d.RecentActivity.Select(AddressOf ToActivityRow).ToList())
        _attention.SetRows(d.Attention.Select(AddressOf ToAttentionRow).ToList())
        Dim parts As New List(Of String)
        If d.PosForApprovalCount > 0 Then parts.Add(d.PosForApprovalCount & If(d.PosForApprovalCount = 1, " PO", " POs") & " for approval")
        If d.OutOfStockCount > 0 Then parts.Add(d.OutOfStockCount & " out of stock")
        If d.LowStockCount > 0 Then parts.Add(d.LowStockCount & " low")
        If d.DamagedCount > 0 Then parts.Add(d.DamagedCount & " damaged")
        _attention.Subtitle = If(parts.Count = 0, "Stock, purchase orders and damage", String.Join(" · ", parts))
    End Sub

    Private Shared Sub SetKpi(card As KpiCard, k As KpiData, label As String, caption As String, animate As Boolean)
        card.Label = label & If(String.IsNullOrEmpty(k.Note), "", " " & k.Note)
        card.DeltaCaption = caption
        card.SetValue(k.Value, animate)
        card.Delta = k.Delta
        card.Sparkline = k.Sparkline
    End Sub

    Private Shared Function ToActivityRow(a As AuditLogEntry) As ListCardRow
        Dim system = Not a.UserId.HasValue
        Return New ListCardRow With {
            .Initials = a.Initials,
            .Icon = If(system, Icons.Info, Icons.People),
            .IconColor = ModuleColor(a.Module),
            .Title = a.UserText & " · " & a.Action,
            .Subtitle = a.Module & " · " & a.DetailsLine,
            .Value = UiHelpers.TimeAgo(a.CreatedAt),
            .ValueMuted = True,
            .Tag = a.LogId
        }
    End Function

    ''' <summary>The avatar tint follows the module the row belongs to (System rows are gray).</summary>
    Private Shared Function ModuleColor(moduleName As String) As Color
        Dim m As AppModule
        If [Enum].TryParse(If(moduleName, ""), True, m) AndAlso [Enum].IsDefined(GetType(AppModule), m) Then Return Theme.Palette(m).Accent
        Return Theme.Muted
    End Function

    Private Shared Function ToAttentionRow(a As AttentionItem) As ListCardRow
        Dim icon As String
        Dim color As Color
        Select Case a.Kind
            Case AttentionKind.PurchaseOrderForApproval : icon = Icons.Order : color = Theme.Palette(AppModule.Procurement).Accent
            Case AttentionKind.OutOfStock : icon = Icons.LowStock : color = Theme.Danger
            Case AttentionKind.Damaged : icon = Icons.Damaged : color = Theme.Danger
            Case Else : icon = Icons.LowStock : color = Theme.Warning
        End Select
        Return New ListCardRow With {
            .Icon = icon, .IconColor = color, .Title = a.Title, .Subtitle = a.Subtitle,
            .BadgeText = a.BadgeText, .Badge = a.Badge, .Tag = a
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
