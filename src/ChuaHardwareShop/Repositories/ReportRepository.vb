Option Strict On
Option Explicit On

''' <summary>
''' Read-only SQL for the reports of Plan.md section 9: one parameterized query per report. Date ranges are inclusive by day:
''' <c>@from</c> is the start of the first day and <c>@to</c> the start of the day after the last one.
'''
''' The sums use the same rules as the dashboards (DashboardRepository), so the numbers agree: sales = completed sales
''' (sales.total, voids excluded, returns not subtracted), stock value = stock above zero at cost, purchases = good units
''' received × unit cost by receiving date, low stock = active products with stock at or below the reorder level.
''' </summary>
Public Class ReportRepository

    ''' <summary>Product name with its SKU, for pickers: "Portland Cement Type 1 40 kg (CEM-PC40)".</summary>
    Public Function GetProductLookups() As List(Of LookupItem)
        Dim t = Db.ExecuteDataTable(
            "SELECT product_id, name, sku, is_active FROM products ORDER BY is_active DESC, name;")
        Return t.Rows.Cast(Of DataRow)().Select(
            Function(r) New LookupItem(r.Int("product_id"), r.Text("name") & " (" & r.Text("sku") & ")" &
                                                           If(r.Bool("is_active"), "", " – inactive"))).ToList()
    End Function

    ''' <summary>Every category, inactive ones too (old stock and sales still belong to them).</summary>
    Public Function GetCategoryLookups() As List(Of LookupItem)
        Dim t = Db.ExecuteDataTable("SELECT category_id, name, is_active FROM categories ORDER BY is_active DESC, name;")
        Return t.Rows.Cast(Of DataRow)().Select(
            Function(r) New LookupItem(r.Int("category_id"), r.Text("name") & If(r.Bool("is_active"), "", " – inactive"))).ToList()
    End Function

    ''' <summary>Every supplier, inactive ones too (their old purchase orders still count).</summary>
    Public Function GetSupplierLookups() As List(Of LookupItem)
        Dim t = Db.ExecuteDataTable("SELECT supplier_id, name, is_active FROM suppliers ORDER BY is_active DESC, name;")
        Return t.Rows.Cast(Of DataRow)().Select(
            Function(r) New LookupItem(r.Int("supplier_id"), r.Text("name") & If(r.Bool("is_active"), "", " – inactive"))).ToList()
    End Function

#Region "POS"

    ''' <summary>
    ''' Completed sales per day, week (starting Monday) or month. Columns: period_start, transactions, gross_sales, discounts,
    ''' net_sales, vatable_sales, vat_amount, exempt_sales.
    ''' </summary>
    Public Function GetSalesSummary(f As ReportFilter) As DataTable
        Return Db.ExecuteDataTable(
            "SELECT CASE @grp WHEN 2 THEN DATE_SUB(DATE(s.sale_date), INTERVAL DAYOFMONTH(s.sale_date) - 1 DAY) " &
            "                 WHEN 1 THEN DATE_SUB(DATE(s.sale_date), INTERVAL WEEKDAY(s.sale_date) DAY) " &
            "                 ELSE DATE(s.sale_date) END AS period_start, " &
            "       COUNT(*) AS transactions, SUM(s.subtotal) AS gross_sales, SUM(s.discount_total) AS discounts, " &
            "       SUM(s.total) AS net_sales, SUM(s.vatable_sales) AS vatable_sales, SUM(s.vat_amount) AS vat_amount, " &
            "       SUM(s.vat_exempt_sales + s.zero_rated_sales) AS exempt_sales " &
            "FROM sales s " &
            "WHERE s.status = 'Completed' AND s.sale_date >= @from AND s.sale_date < @to " &
            "  AND (@cashier IS NULL OR s.cashier_id = @cashier) AND (@method IS NULL OR s.payment_method = @method) " &
            "GROUP BY period_start ORDER BY period_start;",
            Db.P("@grp", CInt(f.Grouping)), Db.P("@from", f.FromTime), Db.P("@to", f.ToTimeExclusive),
            Db.P("@cashier", f.CashierId), Db.P("@method", f.PaymentMethod))
    End Function

    ''' <summary>
    ''' Completed sales per product, by category. Amounts are the line totals, so they add up to the sales total.
    ''' Columns: category, sku, product, unit, qty_sold, qty_returned, transactions, amount.
    ''' </summary>
    Public Function GetSalesByProduct(f As ReportFilter) As DataTable
        Return Db.ExecuteDataTable(
            "SELECT c.name AS category, p.sku, p.name AS product, p.unit, SUM(si.qty) AS qty_sold, " &
            "       SUM(si.qty_returned) AS qty_returned, COUNT(DISTINCT s.sale_id) AS transactions, SUM(si.line_total) AS amount " &
            "FROM sale_items si " &
            "JOIN sales s ON s.sale_id = si.sale_id " &
            "JOIN products p ON p.product_id = si.product_id " &
            "JOIN categories c ON c.category_id = p.category_id " &
            "WHERE s.status = 'Completed' AND s.sale_date >= @from AND s.sale_date < @to " &
            "  AND (@cashier IS NULL OR s.cashier_id = @cashier) " &
            "GROUP BY c.category_id, c.name, p.product_id, p.sku, p.name, p.unit " &
            "ORDER BY c.name, amount DESC, p.name;",
            Db.P("@from", f.FromTime), Db.P("@to", f.ToTimeExclusive), Db.P("@cashier", f.CashierId))
    End Function

    ''' <summary>
    ''' Voided sales (by sale date, like End of day) and customer returns (by return date), oldest first. The cashier filter
    ''' is the seller of a voided sale and the person who processed a return (as on the POS dashboard).
    ''' Columns: doc_date, kind ("Void" / "Return"), doc_no, invoice_no, sold_by, processed_by, reason, items, amount.
    ''' </summary>
    Public Function GetVoidsAndReturns(f As ReportFilter) As DataTable
        Const QtyText As String = "TRIM(TRAILING '.' FROM TRIM(TRAILING '0' FROM {0}))"
        Return Db.ExecuteDataTable(
            "SELECT * FROM (" &
            "  SELECT s.sale_date AS doc_date, 'Void' AS kind, s.invoice_no AS doc_no, s.invoice_no, cu.full_name AS sold_by, " &
            "         COALESCE(vu.full_name, '') AS processed_by, COALESCE(s.void_reason, '') AS reason, " &
            "         (SELECT GROUP_CONCAT(CONCAT(" & String.Format(Globalization.CultureInfo.InvariantCulture, QtyText, "si.qty") & ", ' ', p.unit, ' ', p.name) " &
            "                 ORDER BY si.sale_item_id SEPARATOR '; ') " &
            "            FROM sale_items si JOIN products p ON p.product_id = si.product_id WHERE si.sale_id = s.sale_id) AS items, " &
            "         s.total AS amount " &
            "  FROM sales s JOIN users cu ON cu.user_id = s.cashier_id LEFT JOIN users vu ON vu.user_id = s.voided_by " &
            "  WHERE s.status = 'Voided' AND s.sale_date >= @from AND s.sale_date < @to " &
            "    AND (@cashier IS NULL OR s.cashier_id = @cashier) " &
            "  UNION ALL " &
            "  SELECT r.created_at, 'Return', r.return_no, s.invoice_no, cu.full_name, pu.full_name, COALESCE(r.reason, ''), " &
            "         (SELECT GROUP_CONCAT(CONCAT(" & String.Format(Globalization.CultureInfo.InvariantCulture, QtyText, "ri.qty") & ", ' ', p.unit, ' ', p.name, " &
            "                 IF(ri.restock = 1, '', ' (damaged)')) ORDER BY ri.return_item_id SEPARATOR '; ') " &
            "            FROM sale_return_items ri JOIN products p ON p.product_id = ri.product_id WHERE ri.return_id = r.return_id), " &
            "         r.refund_amount " &
            "  FROM sale_returns r JOIN sales s ON s.sale_id = r.sale_id " &
            "  JOIN users cu ON cu.user_id = s.cashier_id JOIN users pu ON pu.user_id = r.processed_by " &
            "  WHERE r.created_at >= @from AND r.created_at < @to AND (@cashier IS NULL OR r.processed_by = @cashier) " &
            ") x ORDER BY doc_date, doc_no;",
            Db.P("@from", f.FromTime), Db.P("@to", f.ToTimeExclusive), Db.P("@cashier", f.CashierId))
    End Function

#End Region

#Region "Inventory"

    ''' <summary>
    ''' Active products with their value now. Stock at or below zero is worth nothing (as on the Inventory dashboard).
    ''' Columns: category, sku, product, unit, stock_qty, cost_price, selling_price, cost_value, retail_value.
    ''' </summary>
    Public Function GetInventoryValuation(f As ReportFilter) As DataTable
        Return Db.ExecuteDataTable(
            "SELECT c.name AS category, p.sku, p.name AS product, p.unit, p.stock_qty, p.cost_price, p.selling_price, " &
            "       CASE WHEN p.stock_qty > 0 THEN p.stock_qty * p.cost_price ELSE 0 END AS cost_value, " &
            "       CASE WHEN p.stock_qty > 0 THEN p.stock_qty * p.selling_price ELSE 0 END AS retail_value " &
            "FROM products p JOIN categories c ON c.category_id = p.category_id " &
            "WHERE p.is_active = 1 AND (@cat IS NULL OR p.category_id = @cat) " &
            "ORDER BY c.name, p.name;",
            Db.P("@cat", f.CategoryId))
    End Function

    ''' <summary>
    ''' Stock movements, oldest first (so one product's balance reads as a running balance), with the document number.
    ''' Columns: created_at, sku, product, unit, movement_type, reference, qty_in, qty_out, balance_after, user_name, remarks.
    ''' </summary>
    Public Function GetStockLedger(f As ReportFilter) As DataTable
        Return Db.ExecuteDataTable(
            "SELECT m.created_at, p.sku, p.name AS product, p.unit, m.movement_type, " &
            "       COALESCE(CASE m.reference_type " &
            "         WHEN 'Sale' THEN sa.invoice_no " &
            "         WHEN 'SaleReturn' THEN sr.return_no " &
            "         WHEN 'GoodsReceipt' THEN gr.gr_no " &
            "         WHEN 'SupplierReturn' THEN sret.sret_no " &
            "         WHEN 'StockAdjustment' THEN CONCAT('ADJ #', m.reference_id) " &
            "         WHEN 'DamagedStock' THEN CONCAT('DMG #', m.reference_id) END, '') AS reference, " &
            "       CASE WHEN m.qty_change > 0 THEN m.qty_change ELSE 0 END AS qty_in, " &
            "       CASE WHEN m.qty_change < 0 THEN -m.qty_change ELSE 0 END AS qty_out, " &
            "       m.balance_after, u.full_name AS user_name, COALESCE(m.remarks, '') AS remarks " &
            "FROM stock_movements m " &
            "JOIN products p ON p.product_id = m.product_id " &
            "JOIN users u ON u.user_id = m.user_id " &
            "LEFT JOIN sales sa ON m.reference_type = 'Sale' AND sa.sale_id = m.reference_id " &
            "LEFT JOIN sale_returns sr ON m.reference_type = 'SaleReturn' AND sr.return_id = m.reference_id " &
            "LEFT JOIN goods_receipts gr ON m.reference_type = 'GoodsReceipt' AND gr.gr_id = m.reference_id " &
            "LEFT JOIN supplier_returns sret ON m.reference_type = 'SupplierReturn' AND sret.sret_id = m.reference_id " &
            "WHERE m.created_at >= @from AND m.created_at < @to " &
            "  AND (@product IS NULL OR m.product_id = @product) AND (@type IS NULL OR m.movement_type = @type) " &
            "ORDER BY m.created_at, m.movement_id;",
            Db.P("@from", f.FromTime), Db.P("@to", f.ToTimeExclusive), Db.P("@product", f.ProductId), Db.P("@type", f.MovementType))
    End Function

    ''' <summary>
    ''' Active products at or below their reorder level (out of stock first), with the quantity still on open purchase orders.
    ''' Columns: category, sku, product, unit, stock_qty, reorder_level, reorder_qty, on_order, stock_status, preferred_supplier.
    ''' </summary>
    Public Function GetLowStock(f As ReportFilter) As DataTable
        Return Db.ExecuteDataTable(
            "SELECT c.name AS category, p.sku, p.name AS product, p.unit, p.stock_qty, p.reorder_level, p.reorder_qty, " &
            "       (SELECT COALESCE(SUM(GREATEST(poi.qty_ordered - poi.qty_received, 0)), 0) " &
            "          FROM purchase_order_items poi JOIN purchase_orders po ON po.po_id = poi.po_id " &
            "         WHERE poi.product_id = p.product_id " &
            "           AND po.status IN ('Draft','ForApproval','Approved','PartiallyReceived')) AS on_order, " &
            "       CASE WHEN p.stock_qty <= 0 THEN 'Out of stock' ELSE 'Low stock' END AS stock_status, " &
            "       COALESCE(sp.name, '') AS preferred_supplier " &
            "FROM products p JOIN categories c ON c.category_id = p.category_id " &
            "LEFT JOIN suppliers sp ON sp.supplier_id = p.preferred_supplier_id " &
            "WHERE p.is_active = 1 AND (p.stock_qty <= 0 OR p.stock_qty <= p.reorder_level) " &
            "  AND (@cat IS NULL OR p.category_id = @cat) " &
            "ORDER BY (p.stock_qty > 0), c.name, p.name;",
            Db.P("@cat", f.CategoryId))
    End Function

    ''' <summary>
    ''' Damage reports by report date. Columns: created_at, sku, product, unit, qty, source, reason, status, reported_by,
    ''' cost_value (qty × the product's cost price now).
    ''' </summary>
    Public Function GetDamagedStock(f As ReportFilter) As DataTable
        Return Db.ExecuteDataTable(
            "SELECT d.created_at, p.sku, p.name AS product, p.unit, d.qty, d.source, COALESCE(d.reason, '') AS reason, " &
            "       d.status, u.full_name AS reported_by, d.qty * p.cost_price AS cost_value " &
            "FROM damaged_stock d " &
            "JOIN products p ON p.product_id = d.product_id " &
            "JOIN users u ON u.user_id = d.reported_by " &
            "WHERE d.created_at >= @from AND d.created_at < @to AND (@status IS NULL OR d.status = @status) " &
            "ORDER BY d.created_at, d.damage_id;",
            Db.P("@from", f.FromTime), Db.P("@to", f.ToTimeExclusive), Db.P("@status", f.DamageStatus))
    End Function

#End Region

#Region "Procurement"

    ''' <summary>
    ''' Purchase orders by order date with what has been received against them. open_balance is the value still to come on
    ''' approved / partially received orders. Columns: po_no, order_date, supplier, status, expected_date, ordered_amount,
    ''' deliveries, last_received, received_value, open_balance.
    ''' </summary>
    Public Function GetPurchaseOrders(f As ReportFilter) As DataTable
        Return Db.ExecuteDataTable(
            "SELECT po.po_no, po.order_date, s.name AS supplier, po.status, po.expected_date, po.total_amount AS ordered_amount, " &
            "       (SELECT COUNT(*) FROM goods_receipts gr WHERE gr.po_id = po.po_id) AS deliveries, " &
            "       (SELECT MAX(gr.received_at) FROM goods_receipts gr WHERE gr.po_id = po.po_id) AS last_received, " &
            "       (SELECT COALESCE(SUM(gri.qty_received * gri.unit_cost), 0) FROM goods_receipt_items gri " &
            "          JOIN goods_receipts gr ON gr.gr_id = gri.gr_id WHERE gr.po_id = po.po_id) AS received_value, " &
            "       CASE WHEN po.status IN ('Approved','PartiallyReceived') THEN " &
            "         (SELECT COALESCE(SUM(GREATEST(poi.qty_ordered - poi.qty_received, 0) * poi.unit_cost), 0) " &
            "            FROM purchase_order_items poi WHERE poi.po_id = po.po_id) ELSE 0 END AS open_balance " &
            "FROM purchase_orders po JOIN suppliers s ON s.supplier_id = po.supplier_id " &
            "WHERE po.order_date >= @from AND po.order_date < @to " &
            "  AND (@supplier IS NULL OR po.supplier_id = @supplier) AND (@status IS NULL OR po.status = @status) " &
            "ORDER BY po.order_date, po.po_no;",
            Db.P("@from", f.FromTime), Db.P("@to", f.ToTimeExclusive), Db.P("@supplier", f.SupplierId), Db.P("@status", f.PoStatus))
    End Function

    ''' <summary>
    ''' Deliveries received from each supplier in the period, largest first (same basis as the Procurement dashboard's
    ''' purchases). Columns: supplier, deliveries, purchase_orders, qty_received, qty_damaged, damaged_value, received_value.
    ''' </summary>
    Public Function GetSupplierSummary(f As ReportFilter) As DataTable
        Return Db.ExecuteDataTable(
            "SELECT s.name AS supplier, COUNT(DISTINCT gr.gr_id) AS deliveries, COUNT(DISTINCT gr.po_id) AS purchase_orders, " &
            "       SUM(gri.qty_received) AS qty_received, SUM(gri.qty_damaged) AS qty_damaged, " &
            "       SUM(gri.qty_damaged * gri.unit_cost) AS damaged_value, SUM(gri.qty_received * gri.unit_cost) AS received_value " &
            "FROM goods_receipt_items gri " &
            "JOIN goods_receipts gr ON gr.gr_id = gri.gr_id " &
            "JOIN purchase_orders po ON po.po_id = gr.po_id " &
            "JOIN suppliers s ON s.supplier_id = po.supplier_id " &
            "WHERE gr.received_at >= @from AND gr.received_at < @to " &
            "GROUP BY s.supplier_id, s.name ORDER BY received_value DESC, s.name;",
            Db.P("@from", f.FromTime), Db.P("@to", f.ToTimeExclusive))
    End Function

#End Region

#Region "Admin"

    ''' <summary>Audit entries, oldest first. Columns: created_at, user_name, module, action, details.</summary>
    Public Function GetAuditTrail(f As ReportFilter) As DataTable
        Return Db.ExecuteDataTable(
            "SELECT a.created_at, COALESCE(u.full_name, 'System') AS user_name, a.module, a.action, COALESCE(a.details, '') AS details " &
            "FROM audit_logs a LEFT JOIN users u ON u.user_id = a.user_id " &
            "WHERE a.created_at >= @from AND a.created_at < @to " &
            "  AND (@user IS NULL OR a.user_id = @user) AND (@system = 0 OR a.user_id IS NULL) " &
            "  AND (@module IS NULL OR a.module = @module) " &
            "ORDER BY a.created_at, a.log_id;",
            Db.P("@from", f.FromTime), Db.P("@to", f.ToTimeExclusive), Db.P("@user", f.UserId),
            Db.P("@system", If(f.SystemOnly, 1, 0)), Db.P("@module", f.AuditModule))
    End Function

#End Region

End Class
