Option Strict On
Option Explicit On

Imports System.Globalization
Imports MySqlConnector

''' <summary>An Admin's id, name and PIN hash, for void approval only. Never passed to forms.</summary>
Public NotInheritable Class AdminPinCredential
    Public Property UserId As Integer
    Public Property FullName As String = ""
    Public Property PinHash As String = ""
End Class

''' <summary>
''' SQL for sales, sale_items, sale_returns and sale_return_items, and the product look-ups of the
''' New sale screen. Nothing here touches products.stock_qty: that belongs to <see cref="StockService"/>.
''' </summary>
Public Class SaleRepository

    Private Const SaleColumns As String =
        "SELECT s.sale_id, s.invoice_no, s.cashier_id, cu.full_name AS cashier_name, s.sale_date, s.subtotal, s.discount_total, " &
        "       s.vatable_sales, s.vat_amount, s.total, s.amount_paid, s.change_due, s.payment_method, s.payment_ref, " &
        "       s.customer_name, s.customer_tin, s.customer_address, s.vat_type, s.vat_exempt_sales, s.zero_rated_sales, s.exemption_ref, " &
        "       s.status, s.voided_by, vu.full_name AS voided_by_name, s.void_reason, " &
        "       (SELECT COUNT(*) FROM sale_items si WHERE si.sale_id = s.sale_id) AS item_count, " &
        "       (SELECT COALESCE(SUM(r.refund_amount), 0) FROM sale_returns r WHERE r.sale_id = s.sale_id) AS refund_total " &
        "FROM sales s " &
        "JOIN users cu ON cu.user_id = s.cashier_id " &
        "LEFT JOIN users vu ON vu.user_id = s.voided_by "

    Private Const ItemColumns As String =
        "SELECT si.sale_item_id, si.sale_id, si.product_id, p.name AS product_name, p.sku, p.unit, si.qty, si.unit_price, " &
        "       si.discount, si.line_total, si.qty_returned " &
        "FROM sale_items si JOIN products p ON p.product_id = si.product_id "

#Region "Product look-up (New sale)"

    Private Const ProductColumns As String =
        "SELECT p.product_id, p.sku, p.barcode, p.name, p.parent_product_id, NULL AS parent_name, p.variant_label, " &
        "       p.category_id, '' AS category_name, p.unit, p.cost_price, p.selling_price, p.stock_qty, p.damaged_qty, " &
        "       p.reorder_level, p.reorder_qty, p.preferred_supplier_id, NULL AS supplier_name, p.is_active, " &
        "       p.created_at, p.updated_at, 0 AS variation_count, " &
        "       (SELECT pim.updated_at FROM product_images pim WHERE pim.product_id = p.product_id) AS image_updated_at " &
        "FROM products p "

    ''' <summary>The active product whose barcode or SKU is exactly <paramref name="code"/>, or Nothing.</summary>
    Public Function FindByCode(code As String) As Product
        Dim t = Db.ExecuteDataTable(ProductColumns &
            "WHERE p.is_active = 1 AND (p.barcode = @code OR p.sku = @code) ORDER BY p.barcode = @code DESC LIMIT 1;",
            Db.P("@code", code))
        Return If(t.Rows.Count = 0, Nothing, ProductRepository.Map(Of Product)(t.Rows(0)))
    End Function

    ''' <summary>Active products whose name, SKU or barcode contains <paramref name="search"/>; names starting with it first.</summary>
    Public Function SearchProducts(search As String, limit As Integer) As List(Of Product)
        Dim ps As New List(Of MySqlParameter) From {Db.P("@starts", LikePattern(search).Substring(1)), Db.P("@limit", limit)}
        Dim searchSql = ProductSearchCondition(search, ps)
        Dim t = Db.ExecuteDataTable(ProductColumns &
            "WHERE p.is_active = 1 AND " & searchSql & " " &
            "ORDER BY p.name LIKE @starts DESC, p.sku LIKE @starts DESC, p.name LIMIT @limit;",
            ps.ToArray())
        Return t.Rows.Cast(Of DataRow)().Select(Function(r) ProductRepository.Map(Of Product)(r)).ToList()
    End Function

    ''' <summary>Current price, stock and active flag of the given products (re-check before payment).</summary>
    Public Function GetProductsByIds(ids As IEnumerable(Of Integer)) As List(Of Product)
        Dim list = ids.Distinct().ToList()
        If list.Count = 0 Then Return New List(Of Product)()
        Dim names = list.Select(Function(id, i) "@id" & i.ToString(CultureInfo.InvariantCulture)).ToList()
        Dim parameters = list.Select(Function(id, i) Db.P(names(i), id)).ToArray()
        Dim t = Db.ExecuteDataTable(ProductColumns & "WHERE p.product_id IN (" & String.Join(",", names) & ");", parameters)
        Return t.Rows.Cast(Of DataRow)().Select(Function(r) ProductRepository.Map(Of Product)(r)).ToList()
    End Function

    Public Function GetProduct(cn As MySqlConnection, tx As MySqlTransaction, productId As Integer) As Product
        Dim t = Db.ExecuteDataTable(cn, tx, ProductColumns & "WHERE p.product_id = @id;", Db.P("@id", productId))
        Return If(t.Rows.Count = 0, Nothing, ProductRepository.Map(Of Product)(t.Rows(0)))
    End Function

#End Region

#Region "Sales"

    Public Function InsertSale(cn As MySqlConnection, tx As MySqlTransaction, invoiceNo As String, cashierId As Integer,
                               totals As SaleTotals, payment As PaymentInfo, changeDue As Decimal) As Integer
        Db.ExecuteNonQuery(cn, tx,
            "INSERT INTO sales (invoice_no, cashier_id, sale_date, subtotal, discount_total, vatable_sales, vat_amount, vat_type, " &
            "  vat_exempt_sales, zero_rated_sales, total, amount_paid, change_due, payment_method, payment_ref, customer_name, " &
            "  customer_tin, customer_address, exemption_ref, status) " &
            "VALUES (@inv, @cashier, NOW(), @sub, @disc, @vatable, @vat, @vtype, @exempt, @zero, @total, @paid, @change, @method, @ref, " &
            "  @cust, @tin, @addr, @xref, 'Completed');",
            Db.P("@vtype", totals.VatType.ToString()), Db.P("@exempt", totals.VatExemptSales), Db.P("@zero", totals.ZeroRatedSales),
            Db.P("@tin", NullIfBlank(payment.CustomerTin)), Db.P("@addr", NullIfBlank(payment.CustomerAddress)),
            Db.P("@xref", NullIfBlank(payment.ExemptionRef)),
            Db.P("@inv", invoiceNo), Db.P("@cashier", cashierId), Db.P("@sub", totals.Subtotal), Db.P("@disc", totals.DiscountTotal),
            Db.P("@vatable", totals.VatableSales), Db.P("@vat", totals.VatAmount), Db.P("@total", totals.Total),
            Db.P("@paid", payment.AmountPaid), Db.P("@change", changeDue), Db.P("@method", payment.Method.ToString()),
            Db.P("@ref", NullIfBlank(payment.Reference)), Db.P("@cust", NullIfBlank(payment.CustomerName)))
        Return CInt(Db.LastInsertId(cn, tx))
    End Function

    ''' <summary><paramref name="lineTotal"/>: what the customer pays for the line (net of VAT on an exempt / zero-rated sale).</summary>
    Public Function InsertItem(cn As MySqlConnection, tx As MySqlTransaction, saleId As Integer, line As CartLine, lineTotal As Decimal) As Integer
        Db.ExecuteNonQuery(cn, tx,
            "INSERT INTO sale_items (sale_id, product_id, qty, unit_price, discount, line_total) " &
            "VALUES (@sale, @pid, @qty, @price, @disc, @total);",
            Db.P("@sale", saleId), Db.P("@pid", line.ProductId), Db.P("@qty", line.Qty), Db.P("@price", line.UnitPrice),
            Db.P("@disc", line.Discount), Db.P("@total", lineTotal))
        Return CInt(Db.LastInsertId(cn, tx))
    End Function

    ''' <summary>The sale with its items, or Nothing.</summary>
    Public Function GetSale(saleId As Integer) As Sale
        Using cn = Db.GetConnection()
            cn.Open()
            Return GetSale(cn, Nothing, saleId)
        End Using
    End Function

    Public Function GetSale(cn As MySqlConnection, tx As MySqlTransaction, saleId As Integer) As Sale
        Dim t = Db.ExecuteDataTable(cn, tx, SaleColumns & "WHERE s.sale_id = @id;", Db.P("@id", saleId))
        If t.Rows.Count = 0 Then Return Nothing
        Dim s = MapSale(t.Rows(0))
        Dim items = Db.ExecuteDataTable(cn, tx, ItemColumns & "WHERE si.sale_id = @id ORDER BY si.sale_item_id;", Db.P("@id", saleId))
        s.Items = items.Rows.Cast(Of DataRow)().Select(AddressOf MapItem).ToList()
        Return s
    End Function

    ''' <summary>The sale id for an invoice number (exact, case-insensitive), or Nothing.</summary>
    Public Function FindSaleId(invoiceNo As String) As Integer?
        Dim v = Db.ExecuteScalar("SELECT sale_id FROM sales WHERE invoice_no = @inv LIMIT 1;", Db.P("@inv", invoiceNo))
        Return If(v Is Nothing, CType(Nothing, Integer?), Convert.ToInt32(v, CultureInfo.InvariantCulture))
    End Function

    ''' <summary>Locks the sale row (FOR UPDATE) and returns its status, or Nothing when it does not exist.</summary>
    Public Function LockSaleStatus(cn As MySqlConnection, tx As MySqlTransaction, saleId As Integer) As SaleStatus?
        Dim v = Db.ExecuteScalar(cn, tx, "SELECT status FROM sales WHERE sale_id = @id FOR UPDATE;", Db.P("@id", saleId))
        If v Is Nothing Then Return Nothing
        Return ParseStatus(Convert.ToString(v, CultureInfo.InvariantCulture))
    End Function

    ''' <summary>Locks the sale's item rows (FOR UPDATE) and returns them.</summary>
    Public Function LockItems(cn As MySqlConnection, tx As MySqlTransaction, saleId As Integer) As List(Of SaleItem)
        Db.ExecuteNonQuery(cn, tx, "SELECT sale_item_id FROM sale_items WHERE sale_id = @id FOR UPDATE;", Db.P("@id", saleId))
        Dim t = Db.ExecuteDataTable(cn, tx, ItemColumns & "WHERE si.sale_id = @id ORDER BY si.sale_item_id;", Db.P("@id", saleId))
        Return t.Rows.Cast(Of DataRow)().Select(AddressOf MapItem).ToList()
    End Function

    Public Sub MarkVoided(cn As MySqlConnection, tx As MySqlTransaction, saleId As Integer, voidedBy As Integer, reason As String)
        Db.ExecuteNonQuery(cn, tx,
            "UPDATE sales SET status = 'Voided', voided_by = @by, void_reason = @reason WHERE sale_id = @id AND status = 'Completed';",
            Db.P("@by", voidedBy), Db.P("@reason", reason), Db.P("@id", saleId))
    End Sub

    ''' <summary>Sales for the history list, newest first.</summary>
    Public Function GetList(f As SaleFilter, Optional limit As Integer = 2000) As List(Of Sale)
        If f Is Nothing Then f = New SaleFilter()
        Dim t = Db.ExecuteDataTable(SaleColumns &
            "WHERE (@from IS NULL OR s.sale_date >= @from) AND (@to IS NULL OR s.sale_date < @to) " &
            "  AND (@cashier IS NULL OR s.cashier_id = @cashier) AND (@status IS NULL OR s.status = @status) " &
            "  AND (@search IS NULL OR s.invoice_no LIKE @like OR s.customer_name LIKE @like OR s.payment_ref LIKE @like) " &
            "ORDER BY s.sale_date DESC, s.sale_id DESC LIMIT @limit;",
            Db.P("@from", f.FromDate), Db.P("@to", f.ToDate), Db.P("@cashier", f.CashierId),
            Db.P("@status", If(f.Status.HasValue, f.Status.Value.ToString(), Nothing)),
            Db.P("@search", NullIfBlank(f.Search)), Db.P("@like", LikePattern(f.Search)), Db.P("@limit", limit))
        Return t.Rows.Cast(Of DataRow)().Select(AddressOf MapSale).ToList()
    End Function

    ''' <summary>The newest <paramref name="count"/> sales of <paramref name="cashierId"/> (all cashiers when Nothing).</summary>
    Public Async Function GetRecentAsync(cashierId As Integer?, count As Integer) As Task(Of List(Of Sale))
        Dim t = Await Db.ExecuteDataTableAsync(SaleColumns &
            "WHERE (@cashier IS NULL OR s.cashier_id = @cashier) ORDER BY s.sale_date DESC, s.sale_id DESC LIMIT @n;",
            Db.P("@cashier", cashierId), Db.P("@n", count)).ConfigureAwait(False)
        Return t.Rows.Cast(Of DataRow)().Select(AddressOf MapSale).ToList()
    End Function

    ''' <summary>Users who have rung up at least one sale, plus every active Admin and Cashier, by name.</summary>
    Public Function GetCashierLookups() As List(Of LookupItem)
        Dim t = Db.ExecuteDataTable(
            "SELECT u.user_id, u.full_name FROM users u " &
            "WHERE (u.is_active = 1 AND u.role IN ('Admin','Cashier')) OR EXISTS (SELECT 1 FROM sales s WHERE s.cashier_id = u.user_id) " &
            "ORDER BY u.full_name;")
        Return t.Rows.Cast(Of DataRow)().Select(Function(r) New LookupItem(r.Int("user_id"), r.Text("full_name"))).ToList()
    End Function

#End Region

#Region "Returns"

    Public Function InsertReturn(cn As MySqlConnection, tx As MySqlTransaction, returnNo As String, saleId As Integer,
                                 processedBy As Integer, reason As String, refund As Decimal) As Integer
        Db.ExecuteNonQuery(cn, tx,
            "INSERT INTO sale_returns (return_no, sale_id, processed_by, reason, refund_amount) VALUES (@no, @sale, @by, @reason, @refund);",
            Db.P("@no", returnNo), Db.P("@sale", saleId), Db.P("@by", processedBy), Db.P("@reason", reason), Db.P("@refund", refund))
        Return CInt(Db.LastInsertId(cn, tx))
    End Function

    Public Function InsertReturnItem(cn As MySqlConnection, tx As MySqlTransaction, returnId As Integer, saleItemId As Integer,
                                     productId As Integer, qty As Decimal, restock As Boolean) As Integer
        Db.ExecuteNonQuery(cn, tx,
            "INSERT INTO sale_return_items (return_id, sale_item_id, product_id, qty, restock) VALUES (@ret, @item, @pid, @qty, @restock);",
            Db.P("@ret", returnId), Db.P("@item", saleItemId), Db.P("@pid", productId), Db.P("@qty", qty), Db.P("@restock", If(restock, 1, 0)))
        Return CInt(Db.LastInsertId(cn, tx))
    End Function

    Public Sub AddReturnedQty(cn As MySqlConnection, tx As MySqlTransaction, saleItemId As Integer, qty As Decimal)
        Db.ExecuteNonQuery(cn, tx, "UPDATE sale_items SET qty_returned = qty_returned + @qty WHERE sale_item_id = @id;",
                           Db.P("@qty", qty), Db.P("@id", saleItemId))
    End Sub

    ''' <summary>Returns from <paramref name="fromDate"/> on (all when Nothing), newest first.</summary>
    Public Function GetReturns(fromDate As DateTime?, Optional limit As Integer = 200) As List(Of SaleReturnRow)
        Dim t = Db.ExecuteDataTable(
            "SELECT r.return_id, r.return_no, r.sale_id, s.invoice_no, u.full_name AS processed_by_name, r.reason, r.refund_amount, r.created_at, " &
            "       (SELECT GROUP_CONCAT(CONCAT(TRIM(TRAILING '.' FROM TRIM(TRAILING '0' FROM ri.qty)), ' ', p.unit, ' ', p.name, " &
            "                IF(ri.restock = 1, '', ' (damaged)')) ORDER BY ri.return_item_id SEPARATOR ', ') " &
            "        FROM sale_return_items ri JOIN products p ON p.product_id = ri.product_id WHERE ri.return_id = r.return_id) AS items_text " &
            "FROM sale_returns r JOIN sales s ON s.sale_id = r.sale_id JOIN users u ON u.user_id = r.processed_by " &
            "WHERE (@from IS NULL OR r.created_at >= @from) ORDER BY r.created_at DESC, r.return_id DESC LIMIT @limit;",
            Db.P("@from", fromDate), Db.P("@limit", limit))
        Return t.Rows.Cast(Of DataRow)().Select(
            Function(r) New SaleReturnRow With {
                .ReturnId = r.Int("return_id"), .ReturnNo = r.Text("return_no"), .SaleId = r.Int("sale_id"),
                .InvoiceNo = r.Text("invoice_no"), .ProcessedByName = r.Text("processed_by_name"), .Reason = r.Str("reason"),
                .RefundAmount = r.Dec("refund_amount"), .CreatedAt = r.Dt("created_at"), .ItemsText = r.Text("items_text")
            }).ToList()
    End Function

#End Region

#Region "Admin PIN"

    ''' <summary>Active Admins that have a PIN set.</summary>
    Public Function GetAdminPins() As List(Of AdminPinCredential)
        Dim t = Db.ExecuteDataTable(
            "SELECT user_id, full_name, admin_pin_hash FROM users " &
            "WHERE role = 'Admin' AND is_active = 1 AND admin_pin_hash IS NOT NULL AND admin_pin_hash <> '';")
        Return t.Rows.Cast(Of DataRow)().Select(
            Function(r) New AdminPinCredential With {.UserId = r.Int("user_id"), .FullName = r.Text("full_name"), .PinHash = r.Text("admin_pin_hash")}).ToList()
    End Function

#End Region

#Region "End of day"

    ''' <summary>Per cashier for [day, day+1): completed sales, voids, payment split, VAT and invoice range.</summary>
    Public Function GetDaySales(day As DateTime, cashierId As Integer?) As DataTable
        Return Db.ExecuteDataTable(
            "SELECT s.cashier_id, u.full_name AS cashier_name, " &
            "       SUM(s.status = 'Completed') AS transactions, " &
            "       COALESCE(SUM(CASE WHEN s.status = 'Completed' THEN s.subtotal END), 0) AS gross, " &
            "       COALESCE(SUM(CASE WHEN s.status = 'Completed' THEN s.discount_total END), 0) AS discounts, " &
            "       COALESCE(SUM(CASE WHEN s.status = 'Completed' THEN s.total END), 0) AS sales_total, " &
            "       COALESCE(SUM(CASE WHEN s.status = 'Completed' THEN s.vatable_sales END), 0) AS vatable, " &
            "       COALESCE(SUM(CASE WHEN s.status = 'Completed' THEN s.vat_amount END), 0) AS vat, " &
            "       COALESCE(SUM(CASE WHEN s.status = 'Completed' THEN s.vat_exempt_sales END), 0) AS vat_exempt, " &
            "       COALESCE(SUM(CASE WHEN s.status = 'Completed' THEN s.zero_rated_sales END), 0) AS zero_rated, " &
            "       SUM(s.status = 'Voided') AS void_count, " &
            "       COALESCE(SUM(CASE WHEN s.status = 'Voided' THEN s.total END), 0) AS void_amount, " &
            "       COALESCE(SUM(CASE WHEN s.status = 'Completed' AND s.payment_method = 'Cash' THEN s.total END), 0) AS cash, " &
            "       COALESCE(SUM(CASE WHEN s.status = 'Completed' AND s.payment_method = 'GCash' THEN s.total END), 0) AS gcash, " &
            "       COALESCE(SUM(CASE WHEN s.status = 'Completed' AND s.payment_method = 'Maya' THEN s.total END), 0) AS maya, " &
            "       COALESCE(SUM(CASE WHEN s.status = 'Completed' AND s.payment_method = 'Card' THEN s.total END), 0) AS card, " &
            "       MIN(s.invoice_no) AS first_invoice, MAX(s.invoice_no) AS last_invoice " &
            "FROM sales s JOIN users u ON u.user_id = s.cashier_id " &
            "WHERE s.sale_date >= @from AND s.sale_date < @to AND (@cashier IS NULL OR s.cashier_id = @cashier) " &
            "GROUP BY s.cashier_id, u.full_name ORDER BY u.full_name;",
            Db.P("@from", day.Date), Db.P("@to", day.Date.AddDays(1)), Db.P("@cashier", cashierId))
    End Function

    ''' <summary>Returns processed in [day, day+1), per user who processed them.</summary>
    Public Function GetDayReturns(day As DateTime, cashierId As Integer?) As DataTable
        Return Db.ExecuteDataTable(
            "SELECT r.processed_by AS cashier_id, u.full_name AS cashier_name, COUNT(*) AS return_count, " &
            "       COALESCE(SUM(r.refund_amount), 0) AS refund_amount " &
            "FROM sale_returns r JOIN users u ON u.user_id = r.processed_by " &
            "WHERE r.created_at >= @from AND r.created_at < @to AND (@cashier IS NULL OR r.processed_by = @cashier) " &
            "GROUP BY r.processed_by, u.full_name;",
            Db.P("@from", day.Date), Db.P("@to", day.Date.AddDays(1)), Db.P("@cashier", cashierId))
    End Function

#End Region

#Region "Mapping"

    Friend Shared Function ParseStatus(value As String) As SaleStatus
        Return If(String.Equals(value, "Voided", StringComparison.OrdinalIgnoreCase), SaleStatus.Voided, SaleStatus.Completed)
    End Function

    Friend Shared Function ParseVatType(value As String) As SaleVatType
        Dim t As SaleVatType
        If [Enum].TryParse(If(value, ""), True, t) Then Return t
        Return SaleVatType.Regular
    End Function

    Friend Shared Function ParseMethod(value As String) As PaymentMethod
        Dim m As PaymentMethod
        If [Enum].TryParse(If(value, ""), True, m) Then Return m
        Return PaymentMethod.Cash
    End Function

    Friend Shared Function MapSale(r As DataRow) As Sale
        Return New Sale With {
            .SaleId = r.Int("sale_id"),
            .InvoiceNo = r.Text("invoice_no"),
            .CashierId = r.Int("cashier_id"),
            .CashierName = r.Text("cashier_name"),
            .SaleDate = r.Dt("sale_date"),
            .Subtotal = r.Dec("subtotal"),
            .DiscountTotal = r.Dec("discount_total"),
            .VatableSales = r.Dec("vatable_sales"),
            .VatAmount = r.Dec("vat_amount"),
            .Total = r.Dec("total"),
            .AmountPaid = r.Dec("amount_paid"),
            .ChangeDue = r.Dec("change_due"),
            .PaymentMethod = ParseMethod(r.Text("payment_method")),
            .PaymentRef = r.Str("payment_ref"),
            .CustomerName = r.Str("customer_name"),
            .CustomerTin = r.Str("customer_tin"),
            .CustomerAddress = r.Str("customer_address"),
            .VatType = ParseVatType(r.Text("vat_type")),
            .VatExemptSales = r.Dec("vat_exempt_sales"),
            .ZeroRatedSales = r.Dec("zero_rated_sales"),
            .ExemptionRef = r.Str("exemption_ref"),
            .Status = ParseStatus(r.Text("status")),
            .VoidedBy = r.IntOrNothing("voided_by"),
            .VoidedByName = r.Str("voided_by_name"),
            .VoidReason = r.Str("void_reason"),
            .ItemCount = r.Int("item_count"),
            .RefundTotal = r.Dec("refund_total")
        }
    End Function

    Private Shared Function MapItem(r As DataRow) As SaleItem
        Return New SaleItem With {
            .SaleItemId = r.Int("sale_item_id"),
            .SaleId = r.Int("sale_id"),
            .ProductId = r.Int("product_id"),
            .ProductName = r.Text("product_name"),
            .Sku = r.Text("sku"),
            .Unit = r.Text("unit"),
            .Qty = r.Dec("qty"),
            .UnitPrice = r.Dec("unit_price"),
            .Discount = r.Dec("discount"),
            .LineTotal = r.Dec("line_total"),
            .QtyReturned = r.Dec("qty_returned")
        }
    End Function

#End Region

End Class
