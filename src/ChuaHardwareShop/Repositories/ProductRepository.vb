Option Strict On
Option Explicit On

Imports System.Globalization
Imports MySqlConnector

''' <summary>Filters for the products list.</summary>
Public Class ProductFilter
    ''' <summary>Matches name or SKU (contains) or barcode (exact).</summary>
    Public Property Search As String
    Public Property CategoryId As Integer?
    ''' <summary>Nothing = any stock level.</summary>
    Public Property Status As StockStatus?
    Public Property IncludeInactive As Boolean
End Class

''' <summary>
''' SQL for the products table. Writes here never touch stock_qty or damaged_qty:
''' those belong to <see cref="StockService"/> alone.
''' </summary>
Public Class ProductRepository

    Private Const SelectColumns As String =
        "SELECT p.product_id, p.sku, p.barcode, p.name, p.parent_product_id, pp.name AS parent_name, p.variant_label, " &
        "       p.category_id, c.name AS category_name, p.unit, p.cost_price, p.selling_price, p.stock_qty, p.damaged_qty, " &
        "       p.reorder_level, p.reorder_qty, p.preferred_supplier_id, s.name AS supplier_name, p.is_active, " &
        "       p.created_at, p.updated_at, " &
        "       (SELECT COUNT(*) FROM products v WHERE v.parent_product_id = p.product_id) AS variation_count, " &
        "       pim.updated_at AS image_updated_at " &
        "FROM products p " &
        "JOIN categories c ON c.category_id = p.category_id " &
        "LEFT JOIN products pp ON pp.product_id = p.parent_product_id " &
        "LEFT JOIN suppliers s ON s.supplier_id = p.preferred_supplier_id " &
        "LEFT JOIN product_images pim ON pim.product_id = p.product_id "

    ' Low = at or below the reorder level but above zero; Out = zero or below.
    Private Const StatusCondition As String =
        "(@status IS NULL " &
        " OR (@status = 0 AND p.stock_qty > p.reorder_level AND p.stock_qty > 0) " &
        " OR (@status = 1 AND p.stock_qty > 0 AND p.stock_qty <= p.reorder_level) " &
        " OR (@status = 2 AND p.stock_qty <= 0)) "

    ''' <summary>Products for the list, variations right under their parent.</summary>
    Public Function GetList(filter As ProductFilter) As List(Of Product)
        If filter Is Nothing Then filter = New ProductFilter()
        Dim t = Db.ExecuteDataTable(SelectColumns &
            "WHERE (@all = 1 OR p.is_active = 1) " &
            "  AND (@search IS NULL OR p.name LIKE @like OR p.sku LIKE @like OR p.barcode = @search OR pp.name LIKE @like) " &
            "  AND (@cat IS NULL OR p.category_id = @cat) AND " & StatusCondition &
            "ORDER BY COALESCE(pp.name, p.name), p.parent_product_id IS NOT NULL, p.variant_label, p.name;",
            Db.P("@all", If(filter.IncludeInactive, 1, 0)),
            Db.P("@search", NullIfBlank(filter.Search)), Db.P("@like", LikePattern(filter.Search)),
            Db.P("@cat", filter.CategoryId),
            Db.P("@status", If(filter.Status.HasValue, CType(CInt(filter.Status.Value), Integer?), Nothing)))
        Return t.Rows.Cast(Of DataRow)().Select(Function(r) Map(Of Product)(r)).ToList()
    End Function

    Public Function GetById(productId As Integer) As Product
        Dim t = Db.ExecuteDataTable(SelectColumns & "WHERE p.product_id = @id;", Db.P("@id", productId))
        Return If(t.Rows.Count = 0, Nothing, Map(Of Product)(t.Rows(0)))
    End Function

    Public Function GetById(cn As MySqlConnection, tx As MySqlTransaction, productId As Integer) As Product
        Dim t = Db.ExecuteDataTable(cn, tx, SelectColumns & "WHERE p.product_id = @id;", Db.P("@id", productId))
        Return If(t.Rows.Count = 0, Nothing, Map(Of Product)(t.Rows(0)))
    End Function

    Public Function GetVariations(parentId As Integer) As List(Of Product)
        Dim t = Db.ExecuteDataTable(SelectColumns & "WHERE p.parent_product_id = @id ORDER BY p.variant_label, p.name;",
                                    Db.P("@id", parentId))
        Return t.Rows.Cast(Of DataRow)().Select(Function(r) Map(Of Product)(r)).ToList()
    End Function

    ''' <summary>Active products for pickers (adjustments, damage reports, ledger), by name.</summary>
    Public Function GetActiveForPicker() As List(Of Product)
        Dim t = Db.ExecuteDataTable(SelectColumns & "WHERE p.is_active = 1 ORDER BY p.name;")
        Return t.Rows.Cast(Of DataRow)().Select(Function(r) Map(Of Product)(r)).ToList()
    End Function

    ''' <summary>Active products that are not variations themselves, except <paramref name="excludeId"/>.</summary>
    Public Function GetParentCandidates(excludeId As Integer, Optional alsoId As Integer? = Nothing) As List(Of LookupItem)
        Dim t = Db.ExecuteDataTable(
            "SELECT product_id, name, sku FROM products " &
            "WHERE ((is_active = 1 AND parent_product_id IS NULL) OR product_id = @also) AND product_id <> @exclude ORDER BY name;",
            Db.P("@exclude", excludeId), Db.P("@also", alsoId))
        Return t.Rows.Cast(Of DataRow)().Select(Function(r) New LookupItem(r.Int("product_id"), r.Text("name") & " (" & r.Text("sku") & ")")).ToList()
    End Function

    ''' <summary>
    ''' Active products at or below their reorder level (or out of stock), with the open PR that already
    ''' asks for them and what is on order on open POs.
    ''' </summary>
    Public Function GetLowStock(search As String, categoryId As Integer?, status As StockStatus?, Optional limit As Integer = 1000) As List(Of LowStockItem)
        Dim t = Db.ExecuteDataTable(
            SelectColumns.Replace("FROM products p ",
                ", (SELECT pr.pr_no FROM purchase_request_items pri JOIN purchase_requests pr ON pr.pr_id = pri.pr_id " &
                "   WHERE pri.product_id = p.product_id AND pr.status IN ('Draft','Pending','Approved') " &
                "   ORDER BY pr.pr_id DESC LIMIT 1) AS open_pr_no, " &
                "  (SELECT COALESCE(SUM(poi.qty_ordered - poi.qty_received), 0) FROM purchase_order_items poi " &
                "   JOIN purchase_orders po ON po.po_id = poi.po_id " &
                "   WHERE poi.product_id = p.product_id AND po.status IN ('Draft','ForApproval','Approved','PartiallyReceived')) AS on_order_qty " &
                "FROM products p ") &
            "WHERE p.is_active = 1 AND (p.stock_qty <= 0 OR p.stock_qty <= p.reorder_level) " &
            "  AND (@search IS NULL OR p.name LIKE @like OR p.sku LIKE @like OR p.barcode = @search) " &
            "  AND (@cat IS NULL OR p.category_id = @cat) AND " & StatusCondition &
            "ORDER BY (p.stock_qty > 0), CASE WHEN p.reorder_level > 0 THEN p.stock_qty / p.reorder_level ELSE 0 END, p.name " &
            "LIMIT @limit;",
            Db.P("@search", NullIfBlank(search)), Db.P("@like", LikePattern(search)), Db.P("@cat", categoryId),
            Db.P("@status", If(status.HasValue, CType(CInt(status.Value), Integer?), Nothing)), Db.P("@limit", limit))
        Return t.Rows.Cast(Of DataRow)().Select(
            Function(r)
                Dim item = Map(Of LowStockItem)(r)
                item.OpenPrNo = r.Str("open_pr_no")
                item.OnOrderQty = r.Dec("on_order_qty")
                Return item
            End Function).ToList()
    End Function

    Public Function SkuExists(cn As MySqlConnection, tx As MySqlTransaction, sku As String, excludeId As Integer) As Boolean
        Return Count(cn, tx, "SELECT COUNT(*) FROM products WHERE sku = @v AND product_id <> @id;", sku, excludeId) > 0
    End Function

    Public Function BarcodeExists(cn As MySqlConnection, tx As MySqlTransaction, barcode As String, excludeId As Integer) As Boolean
        Return Count(cn, tx, "SELECT COUNT(*) FROM products WHERE barcode = @v AND product_id <> @id;", barcode, excludeId) > 0
    End Function

    Public Function Insert(cn As MySqlConnection, tx As MySqlTransaction, p As Product) As Integer
        ' stock_qty and damaged_qty start at their defaults (0); opening stock goes through StockService.
        Db.ExecuteNonQuery(cn, tx,
            "INSERT INTO products (sku, barcode, name, parent_product_id, variant_label, category_id, unit, cost_price, " &
            "  selling_price, reorder_level, reorder_qty, preferred_supplier_id, is_active) " &
            "VALUES (@sku, @barcode, @name, @parent, @variant, @cat, @unit, @cost, @price, @rlevel, @rqty, @supplier, 1);",
            WriteParameters(p))
        Return CInt(Db.LastInsertId(cn, tx))
    End Function

    ''' <summary>Saves the master data. stock_qty and damaged_qty are deliberately not in this statement.</summary>
    Public Sub Update(cn As MySqlConnection, tx As MySqlTransaction, p As Product)
        Dim parameters = WriteParameters(p).ToList()
        parameters.Add(Db.P("@id", p.ProductId))
        Db.ExecuteNonQuery(cn, tx,
            "UPDATE products SET sku = @sku, barcode = @barcode, name = @name, parent_product_id = @parent, " &
            "  variant_label = @variant, category_id = @cat, unit = @unit, cost_price = @cost, selling_price = @price, " &
            "  reorder_level = @rlevel, reorder_qty = @rqty, preferred_supplier_id = @supplier " &
            "WHERE product_id = @id;", parameters.ToArray())
    End Sub

    ''' <summary>Procurement receiving: the product's cost becomes the latest delivered cost (Plan.md section 5, row 6).</summary>
    Public Sub UpdateCostPrice(cn As MySqlConnection, tx As MySqlTransaction, productId As Integer, costPrice As Decimal)
        Db.ExecuteNonQuery(cn, tx, "UPDATE products SET cost_price = @cost WHERE product_id = @id;",
                           Db.P("@cost", costPrice), Db.P("@id", productId))
    End Sub

    Public Sub SetActive(cn As MySqlConnection, tx As MySqlTransaction, productId As Integer, active As Boolean)
        Db.ExecuteNonQuery(cn, tx, "UPDATE products SET is_active = @active WHERE product_id = @id;",
                           Db.P("@active", If(active, 1, 0)), Db.P("@id", productId))
    End Sub

    Public Function CountActiveVariations(cn As MySqlConnection, tx As MySqlTransaction, parentId As Integer) As Integer
        Return Convert.ToInt32(Db.ExecuteScalar(cn, tx,
            "SELECT COUNT(*) FROM products WHERE parent_product_id = @id AND is_active = 1;", Db.P("@id", parentId)),
            CultureInfo.InvariantCulture)
    End Function

    Private Shared Function WriteParameters(p As Product) As MySqlParameter()
        Return {
            Db.P("@sku", p.Sku), Db.P("@barcode", NullIfBlank(p.Barcode)), Db.P("@name", p.Name),
            Db.P("@parent", p.ParentProductId), Db.P("@variant", NullIfBlank(p.VariantLabel)), Db.P("@cat", p.CategoryId),
            Db.P("@unit", p.Unit), Db.P("@cost", p.CostPrice), Db.P("@price", p.SellingPrice),
            Db.P("@rlevel", p.ReorderLevel), Db.P("@rqty", p.ReorderQty), Db.P("@supplier", p.PreferredSupplierId)
        }
    End Function

    Private Shared Function Count(cn As MySqlConnection, tx As MySqlTransaction, sql As String, value As String, excludeId As Integer) As Integer
        Return Convert.ToInt32(Db.ExecuteScalar(cn, tx, sql, Db.P("@v", value), Db.P("@id", excludeId)), CultureInfo.InvariantCulture)
    End Function

    Friend Shared Function Map(Of T As {Product, New})(r As DataRow) As T
        Return New T With {
            .ProductId = r.Int("product_id"),
            .Sku = r.Text("sku"),
            .Barcode = r.Str("barcode"),
            .Name = r.Text("name"),
            .ParentProductId = r.IntOrNothing("parent_product_id"),
            .ParentName = r.Str("parent_name"),
            .VariantLabel = r.Str("variant_label"),
            .CategoryId = r.Int("category_id"),
            .CategoryName = r.Text("category_name"),
            .Unit = r.Text("unit"),
            .CostPrice = r.Dec("cost_price"),
            .SellingPrice = r.Dec("selling_price"),
            .StockQty = r.Dec("stock_qty"),
            .DamagedQty = r.Dec("damaged_qty"),
            .ReorderLevel = r.Dec("reorder_level"),
            .ReorderQty = r.Dec("reorder_qty"),
            .PreferredSupplierId = r.IntOrNothing("preferred_supplier_id"),
            .SupplierName = r.Str("supplier_name"),
            .IsActive = r.Bool("is_active"),
            .CreatedAt = r.Dt("created_at"),
            .UpdatedAt = r.Dt("updated_at"),
            .VariationCount = r.Int("variation_count"),
            .ImageUpdatedAt = If(r.IsNull("image_updated_at"), CType(Nothing, DateTime?), r.Dt("image_updated_at"))
        }
    End Function

End Class
