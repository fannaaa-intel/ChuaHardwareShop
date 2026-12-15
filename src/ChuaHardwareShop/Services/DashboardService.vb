Option Strict On
Option Explicit On

Imports System.Globalization

''' <summary>The date-range chips of every dashboard (DashboardLayout.RangeItems, same order).</summary>
Public Enum DashboardRange
    Today = 0
    Last7Days = 1
    Last30Days = 2
    ThisMonth = 3
End Enum

''' <summary>
''' Reads dashboard KPIs (Plan.md section 5, row 10). Everything is async and read-only, so dashboards
''' load on worker threads while skeletons show. Phase 3: Inventory; later phases add the other three.
''' </summary>
Public Class DashboardService

    Private Const MaxCategorySlices As Integer = 6
    Private Const LowStockListSize As Integer = 12
    Private Const RecentMovementCount As Integer = 12

    Private ReadOnly _repo As New DashboardRepository()
    Private ReadOnly _movements As New StockMovementRepository()
    Private ReadOnly _products As New ProductRepository()
    Private ReadOnly _sales As New SaleRepository()

    Private Const LastSalesCount As Integer = 10
    Private Const TopProductCount As Integer = 8

    ''' <summary>
    ''' Inventory dashboard: KPI snapshot (now), stock in vs out over <paramref name="range"/>
    ''' (per hour for Today, per day otherwise), stock value by category, recent movements and the low-stock list.
    ''' </summary>
    Public Async Function GetInventoryDashboardAsync(range As DashboardRange) As Task(Of InventoryDashboardData)
        Dim today = DateTime.Today
        Dim fromDate As DateTime
        Select Case range
            Case DashboardRange.Today : fromDate = today
            Case DashboardRange.Last7Days : fromDate = today.AddDays(-6)
            Case DashboardRange.ThisMonth : fromDate = New DateTime(today.Year, today.Month, 1)
            Case Else : fromDate = today.AddDays(-29)
        End Select
        Dim toDate = today.AddDays(1)
        Dim byHour = (range = DashboardRange.Today)

        ' Independent queries, each on its own connection, in parallel.
        Dim kpiTask = _repo.GetInventoryKpisAsync()
        Dim flowTask = _repo.GetStockFlowAsync(fromDate, toDate, byHour)
        Dim categoryTask = _repo.GetStockValueByCategoryAsync()
        Dim recentTask = _movements.GetRecentAsync(RecentMovementCount)
        Dim lowTask = Task.Run(Function() _products.GetLowStock(Nothing, Nothing, Nothing, LowStockListSize))
        Await Task.WhenAll(kpiTask, flowTask, categoryTask, recentTask, lowTask).ConfigureAwait(False)

        Dim data As New InventoryDashboardData With {.LoadedAt = DateTime.Now}
        Dim k = kpiTask.Result
        data.TotalSkus = k.Int("total_skus")
        data.StockValue = k.Dec("stock_value")
        data.LowStockCount = k.Int("low_stock")
        data.OutOfStockCount = k.Int("out_of_stock")

        FillFlow(data, flowTask.Result, fromDate, toDate, byHour)
        FillCategories(data, categoryTask.Result)
        data.RecentMovements = recentTask.Result
        data.LowStockItems = lowTask.Result
        data.FlowSubtitle = DashboardLayout.RangeItems(CInt(range)) & If(byHour, " · per hour", " · per day") & " · all units"
        Return data
    End Function

    ''' <summary>
    ''' POS dashboard (Plan.md 7.1, POS row) for one cashier: my sales, transactions, average sale and returns today
    ''' (with yesterday up to the same time for the delta pills), sales per hour today, payment methods today,
    ''' my last 10 sales, and the store's top products today.
    ''' </summary>
    Public Async Function GetPosDashboardAsync(cashierId As Integer) As Task(Of PosDashboardData)
        Dim now = DateTime.Now
        Dim today = now.Date
        Dim kpiTask = _repo.GetPosKpisAsync(cashierId, now)
        Dim hourTask = _repo.GetSalesByHourAsync(cashierId, today)
        Dim payTask = _repo.GetPaymentSplitAsync(cashierId, today)
        Dim dailyTask = _repo.GetDailySalesAsync(cashierId, today.AddDays(-6), today.AddDays(1))
        Dim topTask = _repo.GetTopProductsAsync(today, TopProductCount)
        Dim lastTask = _sales.GetRecentAsync(cashierId, LastSalesCount)
        Await Task.WhenAll(kpiTask, hourTask, payTask, dailyTask, topTask, lastTask).ConfigureAwait(False)

        Dim k = kpiTask.Result
        Dim data As New PosDashboardData With {
            .LoadedAt = now,
            .MySalesToday = k.Dec("sales_today"),
            .MyTransactionsToday = k.Int("tx_today"),
            .MySalesYesterday = k.Dec("sales_yday"),
            .MyTransactionsYesterday = k.Int("tx_yday"),
            .ReturnsToday = k.Int("returns_today"),
            .RefundsToday = k.Dec("refunds_today"),
            .ReturnsYesterday = k.Int("returns_yday"),
            .LastSales = lastTask.Result
        }

        ' Sales per hour: store hours 7 AM – 7 PM, widened when there were sales outside them.
        Dim byHour = hourTask.Result.Rows.Cast(Of DataRow)().ToDictionary(Function(r) r.Int("hr"), Function(r) r.Dec("amount"))
        Dim firstHour = If(byHour.Count > 0, Math.Min(7, byHour.Keys.Min()), 7)
        Dim lastHour = If(byHour.Count > 0, Math.Max(19, byHour.Keys.Max()), 19)
        For h = firstHour To lastHour
            data.HourLabels.Add(today.AddHours(h).ToString("h tt", CultureInfo.InvariantCulture))
            data.HourValues.Add(If(byHour.ContainsKey(h), byHour(h), 0D))
        Next

        For Each r As DataRow In payTask.Result.Rows
            data.PaymentNames.Add(r.Text("method"))
            data.PaymentValues.Add(r.Dec("amount"))
        Next

        Dim byDay = dailyTask.Result.Rows.Cast(Of DataRow)().ToDictionary(Function(r) r.Dt("d").Date, Function(r) r.Dec("amount"))
        For i = -6 To 0
            Dim d = today.AddDays(i)
            data.SalesLast7Days.Add(If(byDay.ContainsKey(d), byDay(d), 0D))
        Next

        data.TopProducts = topTask.Result.Rows.Cast(Of DataRow)().Select(
            Function(r) New TopProductRow With {
                .ProductId = r.Int("product_id"), .Name = r.Text("name"), .Unit = r.Text("unit"),
                .Qty = r.Dec("qty"), .Amount = Math.Round(r.Dec("amount"), 2)
            }).ToList()
        Return data
    End Function

    Private Const TopSupplierCount As Integer = 6
    Private Const ExpectedDeliveryCount As Integer = 12
    Private ReadOnly _orders As New PurchaseOrderRepository()

    ''' <summary>
    ''' Procurement dashboard (Plan.md 7.1, Procurement row): pending PRs, POs for approval, deliveries expected this week
    ''' (Monday–Sunday, overdue ones included) and purchases this month (value of good units received, compared with last
    ''' month up to the same day); received value per month for the last 12 months; top suppliers by received value over
    ''' <paramref name="range"/>; open POs and the expected deliveries, soonest first.
    ''' </summary>
    Public Async Function GetProcurementDashboardAsync(range As DashboardRange) As Task(Of ProcurementDashboardData)
        Dim now = DateTime.Now
        Dim today = now.Date
        Dim daysSinceMonday = (CInt(today.DayOfWeek) + 6) Mod 7
        Dim weekEnd = today.AddDays(7 - daysSinceMonday)            ' next Monday 00:00
        Dim firstMonth = New DateTime(today.Year, today.Month, 1).AddMonths(-11)
        Dim fromDate As DateTime
        Select Case range
            Case DashboardRange.Today : fromDate = today
            Case DashboardRange.Last7Days : fromDate = today.AddDays(-6)
            Case DashboardRange.ThisMonth : fromDate = New DateTime(today.Year, today.Month, 1)
            Case Else : fromDate = today.AddDays(-29)
        End Select

        Dim kpiTask = _repo.GetProcurementKpisAsync(now, weekEnd)
        Dim monthTask = _repo.GetMonthlyPurchasesAsync(firstMonth, today.AddDays(1))
        Dim dailyTask = _repo.GetDailyPurchasesAsync(today.AddDays(-6), today.AddDays(1))
        Dim topTask = _repo.GetTopSuppliersAsync(fromDate, today.AddDays(1), TopSupplierCount)
        Dim openTask = Task.Run(Function() _orders.GetList(ProcurementStatus.OpenPoStatuses, Nothing, Nothing))
        Await Task.WhenAll(kpiTask, monthTask, dailyTask, topTask, openTask).ConfigureAwait(False)

        Dim k = kpiTask.Result
        Dim data As New ProcurementDashboardData With {
            .LoadedAt = now,
            .PendingPrCount = k.Int("pending_prs"),
            .PosForApprovalCount = k.Int("pos_for_approval"),
            .DeliveriesThisWeek = k.Int("deliveries_week"),
            .OverdueDeliveries = k.Int("overdue"),
            .PurchasesThisMonth = Math.Round(k.Dec("purchases_month"), 2),
            .PurchasesLastMonthToDate = Math.Round(k.Dec("purchases_prev"), 2)
        }

        Dim byMonth = monthTask.Result.Rows.Cast(Of DataRow)().ToDictionary(Function(r) r.Text("ym"), Function(r) r.Dec("amount"))
        For i = 0 To 11
            Dim m = firstMonth.AddMonths(i)
            Dim key = m.ToString("yyyy-MM", CultureInfo.InvariantCulture)
            data.MonthLabels.Add(m.ToString(If(i = 0 OrElse m.Month = 1, "MMM yyyy", "MMM"), CultureInfo.InvariantCulture))
            data.MonthValues.Add(If(byMonth.ContainsKey(key), Math.Round(byMonth(key), 2), 0D))
        Next

        Dim byDay = dailyTask.Result.Rows.Cast(Of DataRow)().ToDictionary(Function(r) r.Dt("d").Date, Function(r) r.Dec("amount"))
        For i = -6 To 0
            Dim d = today.AddDays(i)
            data.PurchasesLast7Days.Add(If(byDay.ContainsKey(d), byDay(d), 0D))
        Next

        data.TopSuppliers = topTask.Result.Rows.Cast(Of DataRow)().Select(
            Function(r) New TopSupplierRow With {
                .SupplierId = r.Int("supplier_id"), .Name = r.Text("name"),
                .Amount = Math.Round(r.Dec("amount"), 2), .Deliveries = r.Int("deliveries")
            }).ToList()
        data.TopSuppliersSubtitle = "Received value · " & DashboardLayout.RangeItems(CInt(range))

        Dim open = openTask.Result
        ' Needs action first: for approval, then drafts, then the rest by expected date.
        data.OpenPurchaseOrders = open.OrderBy(Function(p) If(p.IsForApproval, 0, If(p.IsDraft, 1, 2))) _
                                      .ThenBy(Function(p) If(p.ExpectedDate, DateTime.MaxValue)).ToList()
        data.ExpectedDeliveries = open.Where(Function(p) p.CanReceive) _
                                      .OrderBy(Function(p) If(p.ExpectedDate, DateTime.MaxValue)) _
                                      .Take(ExpectedDeliveryCount).ToList()
        Return data
    End Function

#Region "Admin"

    Private Const AdminCategorySlices As Integer = 6        ' top 5 + "Other"
    Private Const RecentActivityCount As Integer = 12
    Private Const AttentionLowStockCount As Integer = 12
    Private Const AttentionMaxRows As Integer = 20
    Private Const FirstStoreHour As Integer = 7
    Private Const LastStoreHour As Integer = 19

    Private ReadOnly _audit As New AuditLogRepository()
    Private ReadOnly _damaged As New DamagedStockRepository()

    ''' <summary>
    ''' Admin dashboard (Plan.md 7.1, Admin row) for one date-range chip: the four KPIs with deltas and sparklines, the
    ''' sales trend with the comparison period, sales by category, recent activity and "needs attention". Every part loads
    ''' in parallel, each on its own connection.
    ''' </summary>
    Public Async Function GetAdminDashboardAsync(range As DashboardRange) As Task(Of AdminDashboardData)
        Dim period = DashboardPeriod.For(range, DateTime.Now)
        Dim salesTask = GetSalesAndTransactionsKpisAsync(period)
        Dim lowTask = GetLowStockKpiAsync(period)
        Dim pendingTask = GetPendingApprovalsKpiAsync(period)
        Dim trendTask = GetSalesTrendAsync(period)
        Dim categoryTask = GetSalesByCategoryAsync(period)
        Dim recentTask = GetRecentActivityAsync(RecentActivityCount)
        Dim attentionTask = GetNeedsAttentionAsync()
        Await Task.WhenAll(salesTask, lowTask, pendingTask, trendTask, categoryTask, recentTask, attentionTask).ConfigureAwait(False)

        Dim data As New AdminDashboardData With {.LoadedAt = period.ToTime, .Period = period}
        data.Sales = salesTask.Result.Item1
        data.Transactions = salesTask.Result.Item2
        data.LowStock = lowTask.Result
        data.PendingApprovals = pendingTask.Result.Item1
        data.Pending = pendingTask.Result.Item2

        Dim trend = trendTask.Result
        data.TrendLabels = trend.Labels
        data.TrendValues = trend.Values
        data.TrendPrevious = trend.Previous
        data.CategoryNames = categoryTask.Result.Item1
        data.CategoryValues = categoryTask.Result.Item2
        data.RecentActivity = recentTask.Result

        Dim att = attentionTask.Result
        data.Attention = att.Items
        data.PosForApprovalCount = att.PosForApproval
        data.LowStockCount = att.Low
        data.OutOfStockCount = att.Out
        data.DamagedCount = att.Damaged
        Return data
    End Function

    ''' <summary>How many PRs, POs and stock adjustments wait for an Admin (the header bell and the Approvals tabs).</summary>
    Public Async Function GetPendingApprovalCountsAsync() As Task(Of PendingApprovalCounts)
        Dim r = Await _repo.GetPendingCountsAsync().ConfigureAwait(False)
        Return New PendingApprovalCounts With {
            .PurchaseRequests = r.Int("pending_prs"),
            .PurchaseOrders = r.Int("pos_for_approval"),
            .Adjustments = r.Int("pending_adjustments")
        }
    End Function

    ''' <summary>Store sales (all cashiers): amount and transaction count vs the comparison period, with a trend line each.</summary>
    Public Async Function GetSalesAndTransactionsKpisAsync(p As DashboardPeriod) As Task(Of Tuple(Of KpiData, KpiData))
        Dim kpiTask = _repo.GetStoreSalesKpisAsync(p)
        Dim bucketTask = _repo.GetStoreSalesBucketsAsync(p.FromTime, p.ToTime, p.ByHour)
        Await Task.WhenAll(kpiTask, bucketTask).ConfigureAwait(False)

        Dim k = kpiTask.Result
        Dim sales As New KpiData With {.Value = Math.Round(k.Dec("sales_cur"), 2), .Previous = Math.Round(k.Dec("sales_prev"), 2)}
        Dim tx As New KpiData With {.Value = k.Int("tx_cur"), .Previous = k.Int("tx_prev")}
        Dim amounts = BucketMap(bucketTask.Result, p.ByHour, "amount")
        Dim counts = BucketMap(bucketTask.Result, p.ByHour, "tx")
        For Each key In SparkKeys(p, amounts.Keys)
            sales.Sparkline.Add(If(amounts.ContainsKey(key), amounts(key), 0D))
            tx.Sparkline.Add(If(counts.ContainsKey(key), counts(key), 0D))
        Next
        Return Tuple.Create(sales, tx)
    End Function

    Public Async Function GetSalesKpiAsync(p As DashboardPeriod) As Task(Of KpiData)
        Return (Await GetSalesAndTransactionsKpisAsync(p).ConfigureAwait(False)).Item1
    End Function

    Public Async Function GetTransactionsKpiAsync(p As DashboardPeriod) As Task(Of KpiData)
        Return (Await GetSalesAndTransactionsKpisAsync(p).ConfigureAwait(False)).Item2
    End Function

    ''' <summary>
    ''' Products at or below their reorder level now (out of stock included, Note = "(3 out)"), compared with the count at the
    ''' same moment of the comparison period. Past counts are rebuilt from the ledger: stock at t = stock now − the movements
    ''' after t (reorder levels as they are now). The sparkline is the count at the end of each hour / day of the period.
    ''' </summary>
    Public Async Function GetLowStockKpiAsync(p As DashboardPeriod) As Task(Of KpiData)
        Dim checkpoints As New List(Of DateTime)
        If p.ByHour Then
            For h = FirstStoreHour To p.ToTime.Hour
                checkpoints.Add(If(h >= p.ToTime.Hour, p.ToTime, p.FromTime.AddHours(h + 1)))
            Next
            If checkpoints.Count = 0 Then checkpoints.Add(p.ToTime)
        Else
            For Each d In p.Days()
                Dim dayEnd = d.AddDays(1)
                checkpoints.Add(If(dayEnd > p.ToTime, p.ToTime, dayEnd))
            Next
        End If
        Dim oldest = If(p.PrevTo < checkpoints(0), p.PrevTo, checkpoints(0))

        Dim levelTask = _repo.GetStockLevelsAsync()
        Dim moveTask = _repo.GetMovementsSinceAsync(oldest)
        Await Task.WhenAll(levelTask, moveTask).ConfigureAwait(False)

        Dim all = New List(Of DateTime)(checkpoints) From {p.PrevTo}
        Dim counts = CountLowStockAt(levelTask.Result, moveTask.Result, all)
        Dim kpi As New KpiData With {.Previous = counts(p.PrevTo).Item1}
        Dim now = counts(p.ToTime)
        kpi.Value = now.Item1
        kpi.Note = If(now.Item2 > 0, "(" & now.Item2 & " out)", "")
        For Each t In checkpoints
            kpi.Sparkline.Add(counts(t).Item1)
        Next
        Return kpi
    End Function

    ''' <summary>
    ''' Value = items waiting for an Admin now. The delta and sparkline compare the requests raised in the period (submitted
    ''' PRs, POs sent for approval, stock adjustments) with those raised in the comparison period.
    ''' </summary>
    Public Async Function GetPendingApprovalsKpiAsync(p As DashboardPeriod) As Task(Of Tuple(Of KpiData, PendingApprovalCounts))
        Dim countTask = GetPendingApprovalCountsAsync()
        Dim timeTask = _repo.GetApprovalRequestTimesAsync(If(p.PrevFrom < p.FromTime, p.PrevFrom, p.FromTime), p.ToTime)
        Await Task.WhenAll(countTask, timeTask).ConfigureAwait(False)

        Dim times = timeTask.Result.Rows.Cast(Of DataRow)().Select(Function(r) r.Dt("at")).ToList()
        Dim current = times.Where(Function(t) t >= p.FromTime AndAlso t < p.ToTime).ToList()
        Dim kpi As New KpiData With {
            .Value = countTask.Result.Total,
            .Compared = current.Count,
            .Previous = times.Where(Function(t) t >= p.PrevFrom AndAlso t < p.PrevTo).Count(),
            .Note = If(current.Count > 0, "(" & current.Count & " new)", "")
        }
        Dim perBucket = current.GroupBy(Function(t) If(p.ByHour, t.Hour.ToString(CultureInfo.InvariantCulture), DayKey(t))) _
                               .ToDictionary(Function(g) g.Key, Function(g) CDec(g.Count()))
        For Each key In SparkKeys(p, perBucket.Keys)
            kpi.Sparkline.Add(If(perBucket.ContainsKey(key), perBucket(key), 0D))
        Next
        Return Tuple.Create(kpi, countTask.Result)
    End Function

    ''' <summary>Labels, values and the comparison period aligned bucket by bucket (yesterday's hours, or day 1, 2, … of the period before).</summary>
    Public NotInheritable Class SalesTrend
        Public Property Labels As List(Of String) = New List(Of String)
        Public Property Values As List(Of Decimal) = New List(Of Decimal)
        Public Property Previous As List(Of Decimal) = New List(Of Decimal)
    End Class

    ''' <summary>
    ''' Store sales per hour (Today: store hours 7 AM – 7 PM, widened to fit the data) or per day of the period, plus the
    ''' comparison period in the same buckets: all of yesterday by hour, or the same number of days from the previous start.
    ''' </summary>
    Public Async Function GetSalesTrendAsync(p As DashboardPeriod) As Task(Of SalesTrend)
        Dim trend As New SalesTrend()
        If p.ByHour Then
            Dim curTask = _repo.GetStoreSalesBucketsAsync(p.FromTime, p.ToTime, True)
            Dim prevTask = _repo.GetStoreSalesBucketsAsync(p.PrevFrom, p.FromTime, True)
            Await Task.WhenAll(curTask, prevTask).ConfigureAwait(False)
            Dim cur = BucketMap(curTask.Result, True, "amount")
            Dim prev = BucketMap(prevTask.Result, True, "amount")
            Dim hours = cur.Keys.Concat(prev.Keys).Select(Function(k) Integer.Parse(k, CultureInfo.InvariantCulture)).ToList()
            Dim first = Math.Min(FirstStoreHour, If(hours.Count > 0, hours.Min(), FirstStoreHour))
            Dim last = Math.Max(LastStoreHour, If(hours.Count > 0, hours.Max(), LastStoreHour))
            For h = first To last
                Dim key = h.ToString(CultureInfo.InvariantCulture)
                trend.Labels.Add(p.FromTime.Date.AddHours(h).ToString("h tt", CultureInfo.InvariantCulture))
                ' Today's line stops at the current hour (hours still to come are not ₱0 sales); yesterday's runs all day.
                If p.FromTime.Date.AddHours(h) <= p.ToTime Then trend.Values.Add(If(cur.ContainsKey(key), Math.Round(cur(key), 2), 0D))
                trend.Previous.Add(If(prev.ContainsKey(key), Math.Round(prev(key), 2), 0D))
            Next
            Return trend
        End If

        Dim days = p.Days()
        Dim prevStart = p.PrevFrom.Date
        Dim prevEnd = prevStart.AddDays(days.Count)
        If prevEnd > p.FromTime Then prevEnd = p.FromTime               ' a shorter previous month
        Dim curDayTask = _repo.GetStoreSalesBucketsAsync(p.FromTime, p.ToTime, False)
        Dim prevDayTask = _repo.GetStoreSalesBucketsAsync(prevStart, prevEnd, False)
        Await Task.WhenAll(curDayTask, prevDayTask).ConfigureAwait(False)
        Dim curDays = BucketMap(curDayTask.Result, False, "amount")
        Dim prevDays = BucketMap(prevDayTask.Result, False, "amount")
        For i = 0 To days.Count - 1
            Dim d = days(i)
            Dim pd = prevStart.AddDays(i)
            trend.Labels.Add(d.ToString("MMM d", CultureInfo.InvariantCulture))
            trend.Values.Add(If(curDays.ContainsKey(DayKey(d)), Math.Round(curDays(DayKey(d)), 2), 0D))
            trend.Previous.Add(If(pd < prevEnd AndAlso prevDays.ContainsKey(DayKey(pd)), Math.Round(prevDays(DayKey(pd)), 2), 0D))
        Next
        Return trend
    End Function

    ''' <summary>Sales per category in the period: the five largest and "Other".</summary>
    Public Async Function GetSalesByCategoryAsync(p As DashboardPeriod) As Task(Of Tuple(Of List(Of String), List(Of Decimal)))
        Dim t = Await _repo.GetSalesByCategoryAsync(p.FromTime, p.ToTime).ConfigureAwait(False)
        Dim rows = t.Rows.Cast(Of DataRow)().ToList()
        Dim names As New List(Of String)
        Dim values As New List(Of Decimal)
        Dim keep = If(rows.Count > AdminCategorySlices, AdminCategorySlices - 1, rows.Count)
        For i = 0 To keep - 1
            names.Add(rows(i).Text("name"))
            values.Add(Math.Round(rows(i).Dec("amount"), 2))
        Next
        If rows.Count > keep Then
            names.Add("Other")
            values.Add(Math.Round(rows.Skip(keep).Sum(Function(r) r.Dec("amount")), 2))
        End If
        Return Tuple.Create(names, values)
    End Function

    ''' <summary>The newest audit-log rows (all modules, all users).</summary>
    Public Function GetRecentActivityAsync(count As Integer) As Task(Of List(Of AuditLogEntry))
        Return _audit.GetRecentAsync(count)
    End Function

    ''' <summary>The "Needs attention" rows and the counts behind them.</summary>
    Public NotInheritable Class AttentionResult
        Public Property Items As List(Of AttentionItem) = New List(Of AttentionItem)
        Public Property PosForApproval As Integer
        Public Property Low As Integer
        Public Property Out As Integer
        Public Property Damaged As Integer
    End Class

    ''' <summary>
    ''' POs waiting for approval, out-of-stock products, open damage reports, then low-stock products (most urgent first),
    ''' at most <see cref="AttentionMaxRows"/> rows.
    ''' </summary>
    Public Async Function GetNeedsAttentionAsync() As Task(Of AttentionResult)
        Dim poTask = Task.Run(Function() _orders.GetList({ProcurementStatus.PoForApproval}, Nothing, Nothing))
        Dim lowTask = Task.Run(Function() _products.GetLowStock(Nothing, Nothing, Nothing))
        Dim damageTask = Task.Run(Function() _damaged.GetList(DamageStatus.Reported, Nothing))
        Await Task.WhenAll(poTask, lowTask, damageTask).ConfigureAwait(False)

        Dim result As New AttentionResult()
        Dim pos = poTask.Result
        Dim low = lowTask.Result
        Dim damaged = damageTask.Result
        result.PosForApproval = pos.Count
        result.Out = low.Where(Function(x) x.StockQty <= 0D).Count()
        result.Low = low.Count - result.Out
        result.Damaged = damaged.Count

        For Each po In pos.OrderBy(Function(x) x.OrderDate)
            result.Items.Add(New AttentionItem With {
                .Kind = AttentionKind.PurchaseOrderForApproval, .TargetId = po.PoId,
                .Title = po.PoNo & " · " & po.SupplierName,
                .Subtitle = UiHelpers.FormatPeso(po.TotalAmount) & " · " & po.ItemCount & If(po.ItemCount = 1, " item", " items") &
                            " · by " & po.CreatedByName,
                .BadgeText = "For approval", .Badge = BadgeKind.Warning
            })
        Next
        For Each p In low.Where(Function(x) x.StockQty <= 0D).Take(AttentionLowStockCount)
            result.Items.Add(StockAttention(p, AttentionKind.OutOfStock, "Out of stock", BadgeKind.Danger))
        Next
        For Each d In damaged.OrderByDescending(Function(x) x.CreatedAt).Take(5)
            result.Items.Add(New AttentionItem With {
                .Kind = AttentionKind.Damaged, .TargetId = d.DamageId,
                .Title = d.ProductName,
                .Subtitle = UiHelpers.FormatQty(d.Qty) & " " & d.Unit & " damaged · " & d.SourceText & " · " &
                            d.CreatedAt.ToString("MMM d", CultureInfo.InvariantCulture),
                .BadgeText = "Damaged", .Badge = BadgeKind.Danger
            })
        Next
        For Each p In low.Where(Function(x) x.StockQty > 0D).Take(AttentionLowStockCount)
            result.Items.Add(StockAttention(p, AttentionKind.LowStock, "Low stock", BadgeKind.Warning))
        Next
        If result.Items.Count > AttentionMaxRows Then result.Items = result.Items.Take(AttentionMaxRows).ToList()
        Return result
    End Function

    Private Shared Function StockAttention(p As LowStockItem, kind As AttentionKind, badge As String, badgeKind As BadgeKind) As AttentionItem
        Dim sub1 = UiHelpers.FormatQty(p.StockQty) & " " & p.Unit & " left · reorder at " & UiHelpers.FormatQty(p.ReorderLevel)
        If p.OpenPrNo IsNot Nothing Then
            sub1 &= " · on " & p.OpenPrNo
        ElseIf p.OnOrderQty > 0D Then
            sub1 &= " · " & UiHelpers.FormatQty(p.OnOrderQty) & " on order"
        End If
        Return New AttentionItem With {
            .Kind = kind, .TargetId = p.ProductId, .Title = p.Name, .Subtitle = sub1, .BadgeText = badge, .Badge = badgeKind
        }
    End Function

    ''' <summary>Bucket key → value: hour "13" or day "2026-12-10".</summary>
    Private Shared Function BucketMap(t As DataTable, byHour As Boolean, column As String) As Dictionary(Of String, Decimal)
        Dim map As New Dictionary(Of String, Decimal)
        For Each r As DataRow In t.Rows
            Dim key = If(byHour, r.Int("bucket").ToString(CultureInfo.InvariantCulture), DayKey(r.Dt("bucket")))
            map(key) = r.Dec(column)
        Next
        Return map
    End Function

    Private Shared Function DayKey(d As DateTime) As String
        Return d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
    End Function

    ''' <summary>Sparkline buckets: each day of the period, or the store hours of today up to now (widened to fit the data).</summary>
    Private Shared Function SparkKeys(p As DashboardPeriod, dataKeys As IEnumerable(Of String)) As List(Of String)
        If Not p.ByHour Then Return p.Days().Select(AddressOf DayKey).ToList()
        Dim hours = dataKeys.Select(Function(k) Integer.Parse(k, CultureInfo.InvariantCulture)).ToList()
        Dim first = Math.Min(FirstStoreHour, If(hours.Count > 0, hours.Min(), FirstStoreHour))
        Dim last = Math.Max(p.ToTime.Hour, If(hours.Count > 0, hours.Max(), 0))
        Dim keys As New List(Of String)
        For h = first To last
            keys.Add(h.ToString(CultureInfo.InvariantCulture))
        Next
        Return keys
    End Function

    ''' <summary>
    ''' (at or below reorder level, out of stock) at each checkpoint. Walks the movements newest first and undoes the ones
    ''' after each checkpoint: stock at t = stock now − Σ qty_change after t.
    ''' </summary>
    Private Shared Function CountLowStockAt(levels As DataTable, moves As DataTable, checkpoints As IEnumerable(Of DateTime)) As Dictionary(Of DateTime, Tuple(Of Integer, Integer))
        Dim stock As New Dictionary(Of Integer, Decimal)
        Dim reorder As New Dictionary(Of Integer, Decimal)
        For Each r As DataRow In levels.Rows
            stock(r.Int("product_id")) = r.Dec("stock_qty")
            reorder(r.Int("product_id")) = r.Dec("reorder_level")
        Next
        Dim ordered = moves.Rows.Cast(Of DataRow)().
            Select(Function(r) New With {.Id = r.Int("product_id"), .At = r.Dt("created_at"), .Qty = r.Dec("qty_change")}).
            OrderByDescending(Function(m) m.At).ToList()

        Dim result As New Dictionary(Of DateTime, Tuple(Of Integer, Integer))
        Dim i = 0
        For Each t In checkpoints.Distinct().OrderByDescending(Function(x) x)
            While i < ordered.Count AndAlso ordered(i).At > t
                If stock.ContainsKey(ordered(i).Id) Then stock(ordered(i).Id) -= ordered(i).Qty
                i += 1
            End While
            Dim low = 0, out = 0
            For Each kv In stock
                If kv.Value <= 0D Then out += 1
                If kv.Value <= 0D OrElse kv.Value <= reorder(kv.Key) Then low += 1
            Next
            result(t) = Tuple.Create(low, out)
        Next
        Return result
    End Function

#End Region

    ''' <summary>One bucket per day (or hour), zeros included, so the columns line up with the calendar.</summary>
    Private Shared Sub FillFlow(data As InventoryDashboardData, table As DataTable, fromDate As DateTime, toDate As DateTime, byHour As Boolean)
        Dim inByKey As New Dictionary(Of String, Decimal)
        Dim outByKey As New Dictionary(Of String, Decimal)
        Dim firstHour = 7, lastHour = 19                        ' store hours; widened when there is data outside them
        For Each r As DataRow In table.Rows
            Dim key As String
            If byHour Then
                Dim h = r.Int("bucket")
                firstHour = Math.Min(firstHour, h)
                lastHour = Math.Max(lastHour, h)
                key = h.ToString(CultureInfo.InvariantCulture)
            Else
                key = r.Dt("bucket").ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            End If
            inByKey(key) = r.Dec("qty_in")
            outByKey(key) = r.Dec("qty_out")
        Next

        Dim add = Sub(key As String, label As String)
                      data.FlowLabels.Add(label)
                      data.StockIn.Add(If(inByKey.ContainsKey(key), inByKey(key), 0D))
                      data.StockOut.Add(If(outByKey.ContainsKey(key), outByKey(key), 0D))
                  End Sub
        If byHour Then
            For h = firstHour To lastHour
                add(h.ToString(CultureInfo.InvariantCulture), fromDate.AddHours(h).ToString("h tt", CultureInfo.InvariantCulture))
            Next
        Else
            Dim d = fromDate
            While d < toDate
                add(d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), d.ToString("MMM d", CultureInfo.InvariantCulture))
                d = d.AddDays(1)
            End While
        End If
    End Sub

    ''' <summary>The biggest categories get their own slice; the rest are summed as "Other".</summary>
    Private Shared Sub FillCategories(data As InventoryDashboardData, table As DataTable)
        Dim rows = table.Rows.Cast(Of DataRow)().ToList()
        Dim keep = If(rows.Count > MaxCategorySlices, MaxCategorySlices - 1, rows.Count)
        For i = 0 To keep - 1
            data.CategoryNames.Add(rows(i).Text("name"))
            data.CategoryValues.Add(rows(i).Dec("stock_value"))
        Next
        If rows.Count > keep Then
            data.CategoryNames.Add("Other")
            data.CategoryValues.Add(rows.Skip(keep).Sum(Function(r) r.Dec("stock_value")))
        End If
    End Sub

End Class
