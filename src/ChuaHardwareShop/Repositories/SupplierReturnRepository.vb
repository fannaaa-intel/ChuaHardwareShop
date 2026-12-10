Option Strict On
Option Explicit On

Imports MySqlConnector

''' <summary>SQL for the supplier_returns table and the damaged stock that can still go back to a supplier.</summary>
Public Class SupplierReturnRepository

    Public Function Insert(cn As MySqlConnection, tx As MySqlTransaction, sretNo As String, supplierId As Integer,
                           damageId As Integer?, productId As Integer, qty As Decimal, reason As String, createdBy As Integer) As Integer
        Db.ExecuteNonQuery(cn, tx,
            "INSERT INTO supplier_returns (sret_no, supplier_id, damage_id, product_id, qty, reason, created_by) " &
            "VALUES (@no, @supplier, @damage, @pid, @qty, @reason, @by);",
            Db.P("@no", sretNo), Db.P("@supplier", supplierId), Db.P("@damage", damageId), Db.P("@pid", productId),
            Db.P("@qty", qty), Db.P("@reason", reason), Db.P("@by", createdBy))
        Return CInt(Db.LastInsertId(cn, tx))
    End Function

    ''' <summary>Supplier returns from <paramref name="fromDate"/> on (Nothing = all), newest first.</summary>
    Public Function GetList(search As String, fromDate As DateTime?, supplierId As Integer?) As List(Of SupplierReturnRow)
        Dim t = Db.ExecuteDataTable(
            "SELECT sr.sret_id, sr.sret_no, sr.supplier_id, s.name AS supplier_name, sr.damage_id, d.source, sr.product_id, " &
            "       p.name AS product_name, p.unit, p.cost_price, sr.qty, sr.reason, u.full_name AS created_by_name, sr.created_at " &
            "FROM supplier_returns sr " &
            "JOIN suppliers s ON s.supplier_id = sr.supplier_id JOIN products p ON p.product_id = sr.product_id " &
            "JOIN users u ON u.user_id = sr.created_by LEFT JOIN damaged_stock d ON d.damage_id = sr.damage_id " &
            "WHERE (@from IS NULL OR sr.created_at >= @from) AND (@sup IS NULL OR sr.supplier_id = @sup) " &
            "  AND (@search IS NULL OR sr.sret_no LIKE @like OR p.name LIKE @like OR p.sku LIKE @like OR s.name LIKE @like OR sr.reason LIKE @like) " &
            "ORDER BY sr.created_at DESC, sr.sret_id DESC LIMIT 1000;",
            Db.P("@from", fromDate), Db.P("@sup", supplierId), Db.P("@search", NullIfBlank(search)), Db.P("@like", LikePattern(search)))
        Return t.Rows.Cast(Of DataRow)().Select(
            Function(r) New SupplierReturnRow With {
                .SretId = r.Int("sret_id"), .SretNo = r.Text("sret_no"), .SupplierId = r.Int("supplier_id"),
                .SupplierName = r.Text("supplier_name"), .DamageId = r.IntOrNothing("damage_id"), .DamageOrigin = r.Str("source"),
                .ProductId = r.Int("product_id"), .ProductName = r.Text("product_name"), .Unit = r.Text("unit"),
                .CostPrice = r.Dec("cost_price"), .Qty = r.Dec("qty"), .Reason = r.Str("reason"),
                .CreatedByName = r.Text("created_by_name"), .CreatedAt = r.Dt("created_at")
            }).ToList()
    End Function

    ''' <summary>
    ''' Open damage records (status Reported), each with the supplier that delivered it when it was damaged on arrival
    ''' (damaged_stock.reference_id = goods_receipt_items.gr_item_id for source Delivery).
    ''' </summary>
    Public Function GetReturnableDamage() As List(Of ReturnableDamage)
        Dim t = Db.ExecuteDataTable(
            "SELECT d.damage_id, d.product_id, p.name AS product_name, p.sku, p.unit, p.cost_price, p.preferred_supplier_id, " &
            "       d.qty, d.source, d.reason, d.status, d.reference_id, d.reported_by, u.full_name AS reported_by_name, d.created_at, " &
            "       po.supplier_id AS delivery_supplier_id, s.name AS delivery_supplier_name, gr.gr_no, po.po_no " &
            "FROM damaged_stock d " &
            "JOIN products p ON p.product_id = d.product_id JOIN users u ON u.user_id = d.reported_by " &
            "LEFT JOIN goods_receipt_items gri ON d.source = 'Delivery' AND gri.gr_item_id = d.reference_id " &
            "LEFT JOIN goods_receipts gr ON gr.gr_id = gri.gr_id " &
            "LEFT JOIN purchase_orders po ON po.po_id = gr.po_id " &
            "LEFT JOIN suppliers s ON s.supplier_id = po.supplier_id " &
            "WHERE d.status = 'Reported' ORDER BY d.source = 'Delivery' DESC, d.created_at DESC;")
        Return t.Rows.Cast(Of DataRow)().Select(
            Function(r) New ReturnableDamage With {
                .DamageId = r.Int("damage_id"), .ProductId = r.Int("product_id"), .ProductName = r.Text("product_name"),
                .Sku = r.Text("sku"), .Unit = r.Text("unit"), .CostPrice = r.Dec("cost_price"),
                .PreferredSupplierId = r.IntOrNothing("preferred_supplier_id"), .Qty = r.Dec("qty"),
                .Source = CType([Enum].Parse(GetType(DamageSource), r.Text("source"), True), DamageSource),
                .Reason = r.Str("reason"), .Status = DamageStatus.Reported, .ReferenceId = r.IntOrNothing("reference_id"),
                .ReportedBy = r.Int("reported_by"), .ReportedByName = r.Text("reported_by_name"), .CreatedAt = r.Dt("created_at"),
                .DeliverySupplierId = r.IntOrNothing("delivery_supplier_id"), .DeliverySupplierName = r.Str("delivery_supplier_name"),
                .GrNo = r.Str("gr_no"), .PoNo = r.Str("po_no")
            }).ToList()
    End Function

End Class
