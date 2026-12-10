Option Strict On
Option Explicit On

Imports System.Globalization

''' <summary>
''' Procurement dashboard (Plan.md 7.1, Procurement row): Pending PRs, POs for approval, deliveries this week and purchases
''' this month; monthly purchases (SplineArea); top suppliers (ranked list); open POs with status badges and the expected
''' deliveries. Data comes from <see cref="DashboardService"/> on a worker thread. The range chips set the period of the
''' top-suppliers ranking.
''' </summary>
Public Class ucProcDashboard
    Inherits PageBase

    Private Const DefaultRange As Integer = 2      ' 30 days

    Private ReadOnly _service As New DashboardService()
    Private ReadOnly _layout As DashboardLayout
    Private ReadOnly _kpiPrs As New KpiCard With {.Label = "Pending PRs", .Icon = Icons.Request, .HigherIsBetter = False}
    Private ReadOnly _kpiApproval As New KpiCard With {.Label = "POs for approval", .Icon = Icons.Order, .HigherIsBetter = False}
    Private ReadOnly _kpiDeliveries As New KpiCard With {.Label = "Deliveries this week", .Icon = Icons.Receive}
    Private ReadOnly _kpiPurchases As New KpiCard With {.Label = "Purchases this month", .Icon = Icons.Chart, .ValueFormat = KpiValueFormat.Peso,
                                                        .DeltaCaption = "vs last month"}
    Private ReadOnly _monthly As New ChartCard With {.Title = "Monthly purchases", .Subtitle = "Value of good units received · last 12 months"}
    Private ReadOnly _top As New ListCard With {.Title = "Top suppliers", .Subtitle = ""}
    Private ReadOnly _open As New TableCard With {.Title = "Open purchase orders", .Subtitle = ""}
    Private ReadOnly _expected As New ListCard With {.Title = "Expected deliveries", .Subtitle = "Approved POs, soonest first"}
    Private ReadOnly _autoRefresh As New Timer With {.Interval = 60000}
    Private _loadVersion As Integer
    Private _loadedOnce As Boolean

    Public Sub New()
        SuspendLayout()
        _layout = DashboardLayout.Build(Me)
        _layout.SetKpis(_kpiPrs, _kpiApproval, _kpiDeliveries, _kpiPurchases)
        _layout.SetMainRow(_monthly, _top)
        _layout.SetBottomRow(_open, _expected)
        _layout.RangeChips.SelectedIndex = DefaultRange

        Dim g = _open.Grid
        g.AutoGenerateColumns = False
        UiHelpers.CompactGrid(g)
        UiHelpers.AddColumn(g, "PoNo", "PO", 95)
        UiHelpers.AddColumn(g, "SupplierName", "Supplier", 190)
        UiHelpers.AddColumn(g, "ExpectedDate", "Expected", 80, "MMM d")
        UiHelpers.AddColumn(g, "TotalAmount", "Total", 90, "peso", alignRight:=True)
        UiHelpers.AddColumn(g, "StatusText", "Status", 130)
        _open.BadgeColumn = "StatusText"
        _open.BadgeKindResolver = AddressOf ProcurementStatus.BadgeKindFor
        _open.EmptyMessage = "No open purchase orders."
        AddHandler g.CellFormatting,
            Sub(s, e)
                If e.RowIndex < 0 OrElse e.ColumnIndex < 0 OrElse g.Columns(e.ColumnIndex).Name <> "ExpectedDate" Then Return
                Dim po = TryCast(g.Rows(e.RowIndex).DataBoundItem, PurchaseOrder)
                If po IsNot Nothing AndAlso po.IsOverdue Then
                    e.CellStyle.ForeColor = Theme.Danger
                    e.CellStyle.SelectionForeColor = Theme.Danger
                End If
            End Sub
        AddHandler g.CellDoubleClick,
            Sub(s, e)
                If e.RowIndex < 0 Then Return
                Dim po = TryCast(g.Rows(e.RowIndex).DataBoundItem, PurchaseOrder)
                If po IsNot Nothing Then OpenOrders(Nothing, po.PoId)
            End Sub

        _top.EmptyMessage = "No deliveries were received in this period."
        _expected.EmptyMessage = "No approved purchase orders are waiting for a delivery."
        ResumeLayout(True)

        AddHandler _layout.RefreshButton.Click, Sub(s, e) StartLoad(quiet:=False)
        AddHandler _layout.RangeChips.SelectedIndexChanged, Sub(s, e) StartLoad(quiet:=False)
        AddHandler _autoRefresh.Tick, Sub(s, e) StartLoad(quiet:=True)
        AddHandler _kpiPrs.Click, Sub(s, e) OpenRequests()
        AddHandler _kpiApproval.Click, Sub(s, e) OpenOrders(1, Nothing)
        AddHandler _kpiDeliveries.Click, Sub(s, e) OpenReceiving(Nothing)
        AddHandler _kpiPurchases.Click, Sub(s, e) TryNavigate("procurement.receiving")
        AddHandler _top.ViewAllClicked, Sub(s, e) TryNavigate("procurement.suppliers")
        AddHandler _top.RowClicked, Sub(s, e) TryNavigate("procurement.suppliers")
        AddHandler _open.Header.Click, Sub(s, e) OpenOrders(0, Nothing)
        AddHandler _expected.ViewAllClicked, Sub(s, e) OpenReceiving(Nothing)
        AddHandler _expected.RowClicked, Sub(s, e) OpenReceiving(CType(e.Row.Tag, Integer?))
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

    Private Sub OpenRequests()
        ucPurchaseRequests.RequestedFilter = 1      ' Pending
        If Not TryNavigate("procurement.requests") Then ucPurchaseRequests.RequestedFilter = Nothing
    End Sub

    Private Sub OpenOrders(filter As Integer?, poId As Integer?)
        ucPurchaseOrders.RequestedFilter = filter
        ucPurchaseOrders.RequestedPoId = poId
        If Not TryNavigate("procurement.orders") Then
            ucPurchaseOrders.RequestedFilter = Nothing
            ucPurchaseOrders.RequestedPoId = Nothing
        End If
    End Sub

    Private Sub OpenReceiving(poId As Integer?)
        ucReceiving.RequestedPoId = poId
        If Not TryNavigate("procurement.receiving") Then ucReceiving.RequestedPoId = Nothing
    End Sub

#End Region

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

        Dim data As ProcurementDashboardData
        Try
            data = Await Task.Run(Function() _service.GetProcurementDashboardAsync(range))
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
        _kpiPrs.IsLoading = loading
        _kpiApproval.IsLoading = loading
        _kpiDeliveries.IsLoading = loading
        _kpiPurchases.IsLoading = loading
        _monthly.IsLoading = loading
        _top.IsLoading = loading
        _open.IsLoading = loading
        _expected.IsLoading = loading
    End Sub

    Private Sub Fill(d As ProcurementDashboardData, animate As Boolean)
        _layout.SetGreeting(If(Session.CurrentUser IsNot Nothing, Session.CurrentUser.FirstName, ""), DateTime.Now)
        _kpiPrs.SetValue(d.PendingPrCount, animate)
        _kpiApproval.SetValue(d.PosForApprovalCount, animate)
        _kpiDeliveries.SetValue(d.DeliveriesThisWeek, animate)
        _kpiDeliveries.Label = If(d.OverdueDeliveries > 0, "Deliveries this week (" & d.OverdueDeliveries & " overdue)", "Deliveries this week")
        _kpiPurchases.SetValue(d.PurchasesThisMonth, animate)
        _kpiPurchases.Delta = If(d.PurchasesLastMonthToDate > 0D,
                                 Math.Round((d.PurchasesThisMonth - d.PurchasesLastMonthToDate) * 100D / d.PurchasesLastMonthToDate, 1),
                                 CType(Nothing, Decimal?))
        _kpiPurchases.Sparkline = d.PurchasesLast7Days

        _monthly.HideEmpty()
        _monthly.ConfigureSplineArea(d.MonthLabels, d.MonthValues, "Purchases", True)
        If d.MonthValues.All(Function(v) v = 0D) Then _monthly.ShowEmpty("Nothing was received in the last 12 months.", "No purchases")

        _top.Subtitle = d.TopSuppliersSubtitle
        Dim rank = 0
        _top.SetRows(d.TopSuppliers.Select(
            Function(s)
                rank += 1
                Return New ListCardRow With {
                    .Icon = Icons.Supplier,
                    .Title = rank & ". " & s.Name,
                    .Subtitle = s.Deliveries & If(s.Deliveries = 1, " delivery", " deliveries"),
                    .Value = UiHelpers.FormatPesoCompact(s.Amount),
                    .Tag = s.SupplierId
                }
            End Function).ToList())

        _open.SetList(d.OpenPurchaseOrders)
        Dim waiting = d.OpenPurchaseOrders.Where(Function(p) p.IsForApproval).Count()
        _open.Subtitle = d.OpenPurchaseOrders.Count & " open · " & UiHelpers.FormatPeso(d.OpenPurchaseOrders.Sum(Function(p) p.TotalAmount), 0) &
                         If(waiting > 0, " · " & waiting & " waiting for approval", "")

        _expected.SetRows(d.ExpectedDeliveries.Select(AddressOf ToDeliveryRow).ToList())
    End Sub

    Private Shared Function ToDeliveryRow(po As PurchaseOrder) As ListCardRow
        Dim badge As String
        Dim kind As BadgeKind
        Dim color As Color
        If Not po.ExpectedDate.HasValue Then
            badge = "No date" : kind = BadgeKind.Neutral : color = Theme.Muted
        Else
            Dim days = (po.ExpectedDate.Value.Date - DateTime.Today).Days
            If days < 0 Then
                badge = "Overdue " & -days & "d" : kind = BadgeKind.Danger : color = Theme.Danger
            ElseIf days = 0 Then
                badge = "Today" : kind = BadgeKind.Warning : color = Theme.Warning
            ElseIf days = 1 Then
                badge = "Tomorrow" : kind = BadgeKind.Info : color = Color.Empty
            Else
                badge = "In " & days & " days" : kind = If(days <= 7, BadgeKind.Info, BadgeKind.Neutral) : color = Color.Empty
            End If
        End If
        Return New ListCardRow With {
            .Icon = Icons.Receive,
            .IconColor = color,
            .Title = po.PoNo & " · " & po.SupplierName,
            .Subtitle = If(po.ExpectedDate.HasValue, po.ExpectedDate.Value.ToString("ddd, MMM d", CultureInfo.InvariantCulture), "No expected date") &
                        " · " & po.OpenLineCount & " of " & po.ItemCount & " line(s) to receive · " & po.StatusText,
            .BadgeText = badge,
            .Badge = kind,
            .Tag = po.PoId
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
