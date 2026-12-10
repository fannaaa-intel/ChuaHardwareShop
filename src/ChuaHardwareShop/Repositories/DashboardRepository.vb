Option Strict On
Option Explicit On

''' <summary>Aggregate (read-only) SQL for the dashboards. Phase 3: Inventory. Phases 4–6 add POS, Procurement and Admin.</summary>
Public Class DashboardRepository

    ''' <summary>One row: total_skus, stock_value, low_stock, out_of_stock (active products only).</summary>
    Public Async Function GetInventoryKpisAsync() As Task(Of DataRow)
        Dim t = Await Db.ExecuteDataTableAsync(
            "SELECT COUNT(*) AS total_skus, " &
            "       COALESCE(SUM(CASE WHEN stock_qty > 0 THEN stock_qty * cost_price ELSE 0 END), 0) AS stock_value, " &
            "       COALESCE(SUM(CASE WHEN stock_qty > 0 AND stock_qty <= reorder_level THEN 1 ELSE 0 END), 0) AS low_stock, " &
            "       COALESCE(SUM(CASE WHEN stock_qty <= 0 THEN 1 ELSE 0 END), 0) AS out_of_stock " &
            "FROM products WHERE is_active = 1;").ConfigureAwait(False)
        Return t.Rows(0)
    End Function

    ''' <summary>
    ''' Quantity in and out per bucket from <paramref name="fromDate"/> (inclusive) to <paramref name="toDate"/> (exclusive).
    ''' Columns: bucket (DATE, or hour 0–23 when <paramref name="byHour"/>), qty_in, qty_out (both positive).
    ''' </summary>
    Public Async Function GetStockFlowAsync(fromDate As DateTime, toDate As DateTime, byHour As Boolean) As Task(Of DataTable)
        Dim bucket = If(byHour, "HOUR(created_at)", "DATE(created_at)")
        Return Await Db.ExecuteDataTableAsync(
            "SELECT " & bucket & " AS bucket, " &
            "       COALESCE(SUM(CASE WHEN qty_change > 0 THEN qty_change ELSE 0 END), 0) AS qty_in, " &
            "       COALESCE(SUM(CASE WHEN qty_change < 0 THEN -qty_change ELSE 0 END), 0) AS qty_out " &
            "FROM stock_movements WHERE created_at >= @from AND created_at < @to " &
            "GROUP BY " & bucket & " ORDER BY bucket;",
            Db.P("@from", fromDate), Db.P("@to", toDate)).ConfigureAwait(False)
    End Function

#Region "POS"

    ''' <summary>
    ''' One row for one cashier: completed sales total and count today and yesterday up to the same time of day
    ''' (a fair comparison), and the returns that cashier processed in the same two windows.
    ''' Columns: sales_today, tx_today, sales_yday, tx_yday, returns_today, refunds_today, returns_yday.
    ''' </summary>
    Public Async Function GetPosKpisAsync(cashierId As Integer, now As DateTime) As Task(Of DataRow)
        Dim today = now.Date
        Dim t = Await Db.ExecuteDataTableAsync(
            "SELECT " &
            "  (SELECT COALESCE(SUM(total), 0) FROM sales WHERE cashier_id = @u AND status = 'Completed' AND sale_date >= @today AND sale_date < @tomorrow) AS sales_today, " &
            "  (SELECT COUNT(*) FROM sales WHERE cashier_id = @u AND status = 'Completed' AND sale_date >= @today AND sale_date < @tomorrow) AS tx_today, " &
            "  (SELECT COALESCE(SUM(total), 0) FROM sales WHERE cashier_id = @u AND status = 'Completed' AND sale_date >= @yday AND sale_date < @ydayNow) AS sales_yday, " &
            "  (SELECT COUNT(*) FROM sales WHERE cashier_id = @u AND status = 'Completed' AND sale_date >= @yday AND sale_date < @ydayNow) AS tx_yday, " &
            "  (SELECT COUNT(*) FROM sale_returns WHERE processed_by = @u AND created_at >= @today AND created_at < @tomorrow) AS returns_today, " &
            "  (SELECT COALESCE(SUM(refund_amount), 0) FROM sale_returns WHERE processed_by = @u AND created_at >= @today AND created_at < @tomorrow) AS refunds_today, " &
            "  (SELECT COUNT(*) FROM sale_returns WHERE processed_by = @u AND created_at >= @yday AND created_at < @ydayNow) AS returns_yday;",
            Db.P("@u", cashierId), Db.P("@today", today), Db.P("@tomorrow", today.AddDays(1)),
            Db.P("@yday", today.AddDays(-1)), Db.P("@ydayNow", now.AddDays(-1))).ConfigureAwait(False)
        Return t.Rows(0)
    End Function

    ''' <summary>Completed sales of one cashier per hour of <paramref name="day"/>. Columns: hr, amount.</summary>
    Public Async Function GetSalesByHourAsync(cashierId As Integer, day As DateTime) As Task(Of DataTable)
        Return Await Db.ExecuteDataTableAsync(
            "SELECT HOUR(sale_date) AS hr, SUM(total) AS amount FROM sales " &
            "WHERE cashier_id = @u AND status = 'Completed' AND sale_date >= @from AND sale_date < @to " &
            "GROUP BY HOUR(sale_date) ORDER BY hr;",
            Db.P("@u", cashierId), Db.P("@from", day.Date), Db.P("@to", day.Date.AddDays(1))).ConfigureAwait(False)
    End Function

    ''' <summary>Completed sales of one cashier per day from <paramref name="fromDate"/> to <paramref name="toDate"/> (exclusive). Columns: d, amount.</summary>
    Public Async Function GetDailySalesAsync(cashierId As Integer, fromDate As DateTime, toDate As DateTime) As Task(Of DataTable)
        Return Await Db.ExecuteDataTableAsync(
            "SELECT DATE(sale_date) AS d, SUM(total) AS amount FROM sales " &
            "WHERE cashier_id = @u AND status = 'Completed' AND sale_date >= @from AND sale_date < @to " &
            "GROUP BY DATE(sale_date) ORDER BY d;",
            Db.P("@u", cashierId), Db.P("@from", fromDate), Db.P("@to", toDate)).ConfigureAwait(False)
    End Function

    ''' <summary>Completed sales of one cashier on <paramref name="day"/> per payment method. Columns: method, amount.</summary>
    Public Async Function GetPaymentSplitAsync(cashierId As Integer, day As DateTime) As Task(Of DataTable)
        Return Await Db.ExecuteDataTableAsync(
            "SELECT payment_method AS method, SUM(total) AS amount FROM sales " &
            "WHERE cashier_id = @u AND status = 'Completed' AND sale_date >= @from AND sale_date < @to " &
            "GROUP BY payment_method ORDER BY amount DESC;",
            Db.P("@u", cashierId), Db.P("@from", day.Date), Db.P("@to", day.Date.AddDays(1))).ConfigureAwait(False)
    End Function

    ''' <summary>Best sellers of <paramref name="day"/> across all cashiers, by amount (net of returns). Columns: product_id, name, unit, qty, amount.</summary>
    Public Async Function GetTopProductsAsync(day As DateTime, count As Integer) As Task(Of DataTable)
        Return Await Db.ExecuteDataTableAsync(
            "SELECT si.product_id, p.name, p.unit, SUM(si.qty - si.qty_returned) AS qty, " &
            "       SUM(si.line_total * (si.qty - si.qty_returned) / si.qty) AS amount " &
            "FROM sale_items si JOIN sales s ON s.sale_id = si.sale_id JOIN products p ON p.product_id = si.product_id " &
            "WHERE s.status = 'Completed' AND s.sale_date >= @from AND s.sale_date < @to AND si.qty > si.qty_returned " &
            "GROUP BY si.product_id, p.name, p.unit ORDER BY amount DESC LIMIT @n;",
            Db.P("@from", day.Date), Db.P("@to", day.Date.AddDays(1)), Db.P("@n", count)).ConfigureAwait(False)
    End Function

#End Region

#Region "Procurement"

    ''' <summary>Value of good units received (qty_received × unit_cost) between two times, as SQL.</summary>
    Private Const ReceivedValueBetween As String =
        "SELECT COALESCE(SUM(gri.qty_received * gri.unit_cost), 0) FROM goods_receipt_items gri " &
        "JOIN goods_receipts gr ON gr.gr_id = gri.gr_id WHERE gr.received_at >= {0} AND gr.received_at < {1}"

    ''' <summary>
    ''' One row: pending_prs, pos_for_approval, deliveries_week (open POs expected before <paramref name="weekEnd"/>, overdue
    ''' included), overdue (expected before today), purchases_month (received value this month) and purchases_prev
    ''' (last month up to the same day and time).
    ''' </summary>
    Public Async Function GetProcurementKpisAsync(now As DateTime, weekEnd As DateTime) As Task(Of DataRow)
        Dim monthStart As New DateTime(now.Year, now.Month, 1)
        Dim prevStart = monthStart.AddMonths(-1)
        Dim prevSameTime = now.AddMonths(-1)
        Dim t = Await Db.ExecuteDataTableAsync(
            "SELECT " &
            "  (SELECT COUNT(*) FROM purchase_requests WHERE status = 'Pending') AS pending_prs, " &
            "  (SELECT COUNT(*) FROM purchase_orders WHERE status = 'ForApproval') AS pos_for_approval, " &
            "  (SELECT COUNT(*) FROM purchase_orders WHERE status IN ('Approved','PartiallyReceived') AND expected_date < @weekEnd) AS deliveries_week, " &
            "  (SELECT COUNT(*) FROM purchase_orders WHERE status IN ('Approved','PartiallyReceived') AND expected_date < @today) AS overdue, " &
            "  (" & String.Format(Globalization.CultureInfo.InvariantCulture, ReceivedValueBetween, "@monthStart", "@tomorrow") & ") AS purchases_month, " &
            "  (" & String.Format(Globalization.CultureInfo.InvariantCulture, ReceivedValueBetween, "@prevStart", "@prevSameTime") & ") AS purchases_prev;",
            Db.P("@weekEnd", weekEnd), Db.P("@today", now.Date), Db.P("@monthStart", monthStart), Db.P("@tomorrow", now.Date.AddDays(1)),
            Db.P("@prevStart", prevStart), Db.P("@prevSameTime", prevSameTime)).ConfigureAwait(False)
        Return t.Rows(0)
    End Function

    ''' <summary>Received value per month from <paramref name="fromMonth"/> to <paramref name="toDate"/> (exclusive). Columns: ym ("2026-12"), amount.</summary>
    Public Async Function GetMonthlyPurchasesAsync(fromMonth As DateTime, toDate As DateTime) As Task(Of DataTable)
        Return Await Db.ExecuteDataTableAsync(
            "SELECT DATE_FORMAT(gr.received_at, '%Y-%m') AS ym, SUM(gri.qty_received * gri.unit_cost) AS amount " &
            "FROM goods_receipt_items gri JOIN goods_receipts gr ON gr.gr_id = gri.gr_id " &
            "WHERE gr.received_at >= @from AND gr.received_at < @to " &
            "GROUP BY DATE_FORMAT(gr.received_at, '%Y-%m') ORDER BY ym;",
            Db.P("@from", fromMonth), Db.P("@to", toDate)).ConfigureAwait(False)
    End Function

    ''' <summary>Received value per day. Columns: d, amount.</summary>
    Public Async Function GetDailyPurchasesAsync(fromDate As DateTime, toDate As DateTime) As Task(Of DataTable)
        Return Await Db.ExecuteDataTableAsync(
            "SELECT DATE(gr.received_at) AS d, SUM(gri.qty_received * gri.unit_cost) AS amount " &
            "FROM goods_receipt_items gri JOIN goods_receipts gr ON gr.gr_id = gri.gr_id " &
            "WHERE gr.received_at >= @from AND gr.received_at < @to GROUP BY DATE(gr.received_at) ORDER BY d;",
            Db.P("@from", fromDate), Db.P("@to", toDate)).ConfigureAwait(False)
    End Function

    ''' <summary>Suppliers by received value in the range, largest first. Columns: supplier_id, name, amount, deliveries.</summary>
    Public Async Function GetTopSuppliersAsync(fromDate As DateTime, toDate As DateTime, count As Integer) As Task(Of DataTable)
        Return Await Db.ExecuteDataTableAsync(
            "SELECT s.supplier_id, s.name, SUM(gri.qty_received * gri.unit_cost) AS amount, COUNT(DISTINCT gr.gr_id) AS deliveries " &
            "FROM goods_receipt_items gri JOIN goods_receipts gr ON gr.gr_id = gri.gr_id " &
            "JOIN purchase_orders po ON po.po_id = gr.po_id JOIN suppliers s ON s.supplier_id = po.supplier_id " &
            "WHERE gr.received_at >= @from AND gr.received_at < @to " &
            "GROUP BY s.supplier_id, s.name HAVING amount > 0 ORDER BY amount DESC LIMIT @n;",
            Db.P("@from", fromDate), Db.P("@to", toDate), Db.P("@n", count)).ConfigureAwait(False)
    End Function

#End Region

#Region "Admin (all cashiers, all modules)"

    ''' <summary>
    ''' One row: completed sales total and count in the period (sales_cur, tx_cur) and in the comparison period
    ''' (sales_prev, tx_prev), all cashiers.
    ''' </summary>
    Public Async Function GetStoreSalesKpisAsync(p As DashboardPeriod) As Task(Of DataRow)
        Dim t = Await Db.ExecuteDataTableAsync(
            "SELECT " &
            "  COALESCE(SUM(CASE WHEN sale_date >= @from AND sale_date < @to THEN total END), 0) AS sales_cur, " &
            "  COUNT(CASE WHEN sale_date >= @from AND sale_date < @to THEN 1 END) AS tx_cur, " &
            "  COALESCE(SUM(CASE WHEN sale_date >= @pfrom AND sale_date < @pto THEN total END), 0) AS sales_prev, " &
            "  COUNT(CASE WHEN sale_date >= @pfrom AND sale_date < @pto THEN 1 END) AS tx_prev " &
            "FROM sales WHERE status = 'Completed' AND sale_date >= LEAST(@from, @pfrom) AND sale_date < GREATEST(@to, @pto);",
            Db.P("@from", p.FromTime), Db.P("@to", p.ToTime), Db.P("@pfrom", p.PrevFrom), Db.P("@pto", p.PrevTo)).ConfigureAwait(False)
        Return t.Rows(0)
    End Function

    ''' <summary>
    ''' Completed sales of all cashiers per bucket from <paramref name="fromTime"/> to <paramref name="toTime"/> (exclusive).
    ''' Columns: bucket (hour 0–23 when <paramref name="byHour"/>, else DATE), amount, tx.
    ''' </summary>
    Public Async Function GetStoreSalesBucketsAsync(fromTime As DateTime, toTime As DateTime, byHour As Boolean) As Task(Of DataTable)
        Dim bucket = If(byHour, "HOUR(sale_date)", "DATE(sale_date)")
        Return Await Db.ExecuteDataTableAsync(
            "SELECT " & bucket & " AS bucket, SUM(total) AS amount, COUNT(*) AS tx FROM sales " &
            "WHERE status = 'Completed' AND sale_date >= @from AND sale_date < @to GROUP BY " & bucket & " ORDER BY bucket;",
            Db.P("@from", fromTime), Db.P("@to", toTime)).ConfigureAwait(False)
    End Function

    ''' <summary>Completed sales per category in the period (line totals, so they add up to the sales KPI), largest first. Columns: name, amount.</summary>
    Public Async Function GetSalesByCategoryAsync(fromTime As DateTime, toTime As DateTime) As Task(Of DataTable)
        Return Await Db.ExecuteDataTableAsync(
            "SELECT c.name, SUM(si.line_total) AS amount " &
            "FROM sale_items si JOIN sales s ON s.sale_id = si.sale_id " &
            "JOIN products p ON p.product_id = si.product_id JOIN categories c ON c.category_id = p.category_id " &
            "WHERE s.status = 'Completed' AND s.sale_date >= @from AND s.sale_date < @to " &
            "GROUP BY c.category_id, c.name HAVING amount > 0 ORDER BY amount DESC;",
            Db.P("@from", fromTime), Db.P("@to", toTime)).ConfigureAwait(False)
    End Function

    ''' <summary>One row: pending_prs, pos_for_approval, pending_adjustments, damaged_open (Reported damage records).</summary>
    Public Async Function GetPendingCountsAsync() As Task(Of DataRow)
        Dim t = Await Db.ExecuteDataTableAsync(
            "SELECT " &
            "  (SELECT COUNT(*) FROM purchase_requests WHERE status = 'Pending') AS pending_prs, " &
            "  (SELECT COUNT(*) FROM purchase_orders WHERE status = 'ForApproval') AS pos_for_approval, " &
            "  (SELECT COUNT(*) FROM stock_adjustments WHERE status = 'Pending') AS pending_adjustments, " &
            "  (SELECT COUNT(*) FROM damaged_stock WHERE status = 'Reported') AS damaged_open;").ConfigureAwait(False)
        Return t.Rows(0)
    End Function

    ''' <summary>
    ''' When each approval request was raised, from <paramref name="fromTime"/> to <paramref name="toTime"/>: submitted PRs
    ''' (not drafts), POs that reached For approval, and stock adjustments. Column: at.
    ''' </summary>
    Public Async Function GetApprovalRequestTimesAsync(fromTime As DateTime, toTime As DateTime) As Task(Of DataTable)
        Return Await Db.ExecuteDataTableAsync(
            "SELECT created_at AS at FROM purchase_requests WHERE status <> 'Draft' AND created_at >= @from AND created_at < @to " &
            "UNION ALL SELECT order_date FROM purchase_orders " &
            "  WHERE (status IN ('ForApproval','Approved','PartiallyReceived','Received') OR approved_by IS NOT NULL) " &
            "    AND order_date >= @from AND order_date < @to " &
            "UNION ALL SELECT created_at FROM stock_adjustments WHERE created_at >= @from AND created_at < @to;",
            Db.P("@from", fromTime), Db.P("@to", toTime)).ConfigureAwait(False)
    End Function

    ''' <summary>Active products: product_id, stock_qty, reorder_level (to rebuild the low-stock count at past times).</summary>
    Public Async Function GetStockLevelsAsync() As Task(Of DataTable)
        Return Await Db.ExecuteDataTableAsync(
            "SELECT product_id, stock_qty, reorder_level FROM products WHERE is_active = 1;").ConfigureAwait(False)
    End Function

    ''' <summary>Stock movements of active products since <paramref name="fromTime"/>: product_id, created_at, qty_change.</summary>
    Public Async Function GetMovementsSinceAsync(fromTime As DateTime) As Task(Of DataTable)
        Return Await Db.ExecuteDataTableAsync(
            "SELECT m.product_id, m.created_at, m.qty_change FROM stock_movements m " &
            "JOIN products p ON p.product_id = m.product_id WHERE p.is_active = 1 AND m.created_at >= @from;",
            Db.P("@from", fromTime)).ConfigureAwait(False)
    End Function

#End Region

    ''' <summary>Stock value at cost per category, largest first. Columns: name, stock_value.</summary>
    Public Async Function GetStockValueByCategoryAsync() As Task(Of DataTable)
        Return Await Db.ExecuteDataTableAsync(
            "SELECT c.name, SUM(p.stock_qty * p.cost_price) AS stock_value " &
            "FROM products p JOIN categories c ON c.category_id = p.category_id " &
            "WHERE p.is_active = 1 AND p.stock_qty > 0 " &
            "GROUP BY c.category_id, c.name HAVING stock_value > 0 ORDER BY stock_value DESC;").ConfigureAwait(False)
    End Function

End Class
