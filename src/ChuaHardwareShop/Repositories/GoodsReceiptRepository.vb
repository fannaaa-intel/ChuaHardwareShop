Option Strict On
Option Explicit On

Imports MySqlConnector

''' <summary>SQL for goods_receipts / goods_receipt_items, and the price history built from them.</summary>
Public Class GoodsReceiptRepository

    Public Function InsertHeader(cn As MySqlConnection, tx As MySqlTransaction, grNo As String, poId As Integer, supplierDrNo As String,
                                 receivedBy As Integer, remarks As String) As Integer
        Db.ExecuteNonQuery(cn, tx,
            "INSERT INTO goods_receipts (gr_no, po_id, supplier_dr_no, received_by, received_at, remarks) " &
            "VALUES (@no, @po, @dr, @by, NOW(), @remarks);",
            Db.P("@no", grNo), Db.P("@po", poId), Db.P("@dr", supplierDrNo), Db.P("@by", receivedBy), Db.P("@remarks", remarks))
        Return CInt(Db.LastInsertId(cn, tx))
    End Function

    Public Function InsertItem(cn As MySqlConnection, tx As MySqlTransaction, grId As Integer, poItemId As Integer, productId As Integer,
                               qtyGood As Decimal, qtyDamaged As Decimal, unitCost As Decimal) As Integer
        Db.ExecuteNonQuery(cn, tx,
            "INSERT INTO goods_receipt_items (gr_id, po_item_id, product_id, qty_received, qty_damaged, unit_cost) " &
            "VALUES (@gr, @poi, @pid, @good, @damaged, @cost);",
            Db.P("@gr", grId), Db.P("@poi", poItemId), Db.P("@pid", productId), Db.P("@good", qtyGood),
            Db.P("@damaged", qtyDamaged), Db.P("@cost", unitCost))
        Return CInt(Db.LastInsertId(cn, tx))
    End Function

    ''' <summary>Receipts from <paramref name="fromDate"/> on (Nothing = all), newest first; optionally of one PO.</summary>
    Public Function GetList(fromDate As DateTime?, poId As Integer?, Optional limit As Integer = 500) As List(Of GoodsReceipt)
        Dim t = Db.ExecuteDataTable(
            "SELECT gr.gr_id, gr.gr_no, gr.po_id, po.po_no, s.name AS supplier_name, gr.supplier_dr_no, u.full_name AS received_by_name, " &
            "       gr.received_at, gr.remarks, COUNT(gri.gr_item_id) AS line_count, COALESCE(SUM(gri.qty_received), 0) AS good_qty, " &
            "       COALESCE(SUM(gri.qty_damaged), 0) AS damaged_qty, COALESCE(SUM(gri.qty_received * gri.unit_cost), 0) AS good_value " &
            "FROM goods_receipts gr " &
            "JOIN purchase_orders po ON po.po_id = gr.po_id JOIN suppliers s ON s.supplier_id = po.supplier_id " &
            "JOIN users u ON u.user_id = gr.received_by " &
            "LEFT JOIN goods_receipt_items gri ON gri.gr_id = gr.gr_id " &
            "WHERE (@from IS NULL OR gr.received_at >= @from) AND (@po IS NULL OR gr.po_id = @po) " &
            "GROUP BY gr.gr_id, gr.gr_no, gr.po_id, po.po_no, s.name, gr.supplier_dr_no, u.full_name, gr.received_at, gr.remarks " &
            "ORDER BY gr.received_at DESC, gr.gr_id DESC LIMIT @n;",
            Db.P("@from", fromDate), Db.P("@po", poId), Db.P("@n", limit))
        Return t.Rows.Cast(Of DataRow)().Select(
            Function(r) New GoodsReceipt With {
                .GrId = r.Int("gr_id"), .GrNo = r.Text("gr_no"), .PoId = r.Int("po_id"), .PoNo = r.Text("po_no"),
                .SupplierName = r.Text("supplier_name"), .SupplierDrNo = r.Str("supplier_dr_no"),
                .ReceivedByName = r.Text("received_by_name"), .ReceivedAt = r.Dt("received_at"), .Remarks = r.Str("remarks"),
                .LineCount = r.Int("line_count"), .GoodQty = r.Dec("good_qty"), .DamagedQty = r.Dec("damaged_qty"),
                .GoodValue = Math.Round(r.Dec("good_value"), 2)
            }).ToList()
    End Function

    ''' <summary>
    ''' One row per product and supplier that ever delivered it: newest cost, the price it had before that (the newest
    ''' different cost, so repeat deliveries at the same price still show the last change), lowest / highest, number of
    ''' receipts and the product's current cost.
    ''' </summary>
    Public Function GetPriceHistory(search As String, supplierId As Integer?) As List(Of PriceHistoryRow)
        Dim t = Db.ExecuteDataTable(
            "SELECT y.*, " &
            "       (SELECT gri.unit_cost FROM goods_receipt_items gri JOIN goods_receipts gr ON gr.gr_id = gri.gr_id " &
            "          JOIN purchase_orders po ON po.po_id = gr.po_id " &
            "          WHERE gri.product_id = y.product_id AND po.supplier_id = y.supplier_id AND gri.qty_received > 0 AND gri.unit_cost <> y.last_cost " &
            "          ORDER BY gr.received_at DESC, gri.gr_item_id DESC LIMIT 1) AS prev_cost " &
            "FROM (SELECT x.product_id, p.name AS product_name, p.sku, p.unit, p.cost_price, x.supplier_id, s.name AS supplier_name, " &
            "       x.receipts, x.lowest, x.highest, x.last_at, " &
            "       (SELECT gri.unit_cost FROM goods_receipt_items gri JOIN goods_receipts gr ON gr.gr_id = gri.gr_id " &
            "          JOIN purchase_orders po ON po.po_id = gr.po_id WHERE gri.product_id = x.product_id AND po.supplier_id = x.supplier_id AND gri.qty_received > 0 " &
            "          ORDER BY gr.received_at DESC, gri.gr_item_id DESC LIMIT 1) AS last_cost " &
            "FROM (SELECT gri.product_id, po.supplier_id, COUNT(*) AS receipts, MIN(gri.unit_cost) AS lowest, MAX(gri.unit_cost) AS highest, " &
            "             MAX(gr.received_at) AS last_at " &
            "      FROM goods_receipt_items gri JOIN goods_receipts gr ON gr.gr_id = gri.gr_id JOIN purchase_orders po ON po.po_id = gr.po_id " &
            "      WHERE gri.qty_received > 0 AND (@sup IS NULL OR po.supplier_id = @sup) GROUP BY gri.product_id, po.supplier_id) x " &
            "JOIN products p ON p.product_id = x.product_id JOIN suppliers s ON s.supplier_id = x.supplier_id " &
            "WHERE (@search IS NULL OR p.name LIKE @like OR p.sku LIKE @like OR s.name LIKE @like)) y " &
            "ORDER BY y.product_name, y.supplier_name;",
            Db.P("@sup", supplierId), Db.P("@search", NullIfBlank(search)), Db.P("@like", LikePattern(search)))
        Return t.Rows.Cast(Of DataRow)().Select(
            Function(r) New PriceHistoryRow With {
                .ProductId = r.Int("product_id"), .ProductName = r.Text("product_name"), .Sku = r.Text("sku"), .Unit = r.Text("unit"),
                .CurrentCost = r.Dec("cost_price"), .SupplierId = r.Int("supplier_id"), .SupplierName = r.Text("supplier_name"),
                .ReceiptCount = r.Int("receipts"), .LowestCost = r.Dec("lowest"), .HighestCost = r.Dec("highest"),
                .LastReceivedAt = r.Dt("last_at"), .LastCost = r.Dec("last_cost"),
                .PreviousCost = If(r.IsNull("prev_cost"), CType(Nothing, Decimal?), r.Dec("prev_cost"))
            }).ToList()
    End Function

    ''' <summary>Every receipt of one product (optionally from one supplier), newest first.</summary>
    Public Function GetPriceEntries(productId As Integer, supplierId As Integer?) As List(Of PriceHistoryEntry)
        Dim t = Db.ExecuteDataTable(
            "SELECT gr.received_at, gr.gr_no, po.po_no, s.name AS supplier_name, gri.qty_received + gri.qty_damaged AS qty, gri.unit_cost " &
            "FROM goods_receipt_items gri JOIN goods_receipts gr ON gr.gr_id = gri.gr_id " &
            "JOIN purchase_orders po ON po.po_id = gr.po_id JOIN suppliers s ON s.supplier_id = po.supplier_id " &
            "WHERE gri.product_id = @pid AND gri.qty_received > 0 AND (@sup IS NULL OR po.supplier_id = @sup) " &
            "ORDER BY gr.received_at DESC, gri.gr_item_id DESC LIMIT 100;",
            Db.P("@pid", productId), Db.P("@sup", supplierId))
        Return t.Rows.Cast(Of DataRow)().Select(
            Function(r) New PriceHistoryEntry With {
                .ReceivedAt = r.Dt("received_at"), .GrNo = r.Text("gr_no"), .PoNo = r.Text("po_no"),
                .SupplierName = r.Text("supplier_name"), .Qty = r.Dec("qty"), .UnitCost = r.Dec("unit_cost")
            }).ToList()
    End Function

End Class
