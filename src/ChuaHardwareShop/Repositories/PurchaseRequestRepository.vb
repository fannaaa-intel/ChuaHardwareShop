Option Strict On
Option Explicit On

Imports MySqlConnector

''' <summary>SQL for purchase_requests / purchase_request_items: creation (Inventory low stock and Procurement),
''' the PR list, approval and conversion.</summary>
Public Class PurchaseRequestRepository

    Private Const SelectColumns As String =
        "SELECT pr.pr_id, pr.pr_no, pr.requested_by, ur.full_name AS requested_by_name, pr.source, pr.status, pr.remarks, " &
        "       pr.approved_by, ua.full_name AS approved_by_name, pr.approved_at, pr.created_at, " &
        "       (SELECT COUNT(*) FROM purchase_request_items i WHERE i.pr_id = pr.pr_id) AS item_count, " &
        "       (SELECT COALESCE(SUM(i.qty_requested * p.cost_price), 0) FROM purchase_request_items i " &
        "          JOIN products p ON p.product_id = i.product_id WHERE i.pr_id = pr.pr_id) AS est_total, " &
        "       (SELECT GROUP_CONCAT(po.po_no ORDER BY po.po_id SEPARATOR ', ') FROM purchase_orders po WHERE po.pr_id = pr.pr_id) AS po_nos " &
        "FROM purchase_requests pr " &
        "JOIN users ur ON ur.user_id = pr.requested_by " &
        "LEFT JOIN users ua ON ua.user_id = pr.approved_by "

    Private Const ItemColumns As String =
        "SELECT i.pr_item_id, i.product_id, p.name AS product_name, p.sku, p.unit, i.qty_requested, i.current_stock_snapshot, " &
        "       p.stock_qty, p.cost_price, p.preferred_supplier_id, s.name AS supplier_name " &
        "FROM purchase_request_items i " &
        "JOIN products p ON p.product_id = i.product_id " &
        "LEFT JOIN suppliers s ON s.supplier_id = p.preferred_supplier_id "

    Public Function InsertHeader(cn As MySqlConnection, tx As MySqlTransaction, prNo As String, requestedBy As Integer,
                                 source As String, status As String, remarks As String) As Integer
        Db.ExecuteNonQuery(cn, tx,
            "INSERT INTO purchase_requests (pr_no, requested_by, source, status, remarks) " &
            "VALUES (@no, @by, @source, @status, @remarks);",
            Db.P("@no", prNo), Db.P("@by", requestedBy), Db.P("@source", source), Db.P("@status", status),
            Db.P("@remarks", remarks))
        Return CInt(Db.LastInsertId(cn, tx))
    End Function

    Public Sub InsertItem(cn As MySqlConnection, tx As MySqlTransaction, prId As Integer, productId As Integer,
                          qtyRequested As Decimal, currentStock As Decimal)
        Db.ExecuteNonQuery(cn, tx,
            "INSERT INTO purchase_request_items (pr_id, product_id, qty_requested, current_stock_snapshot) " &
            "VALUES (@pr, @pid, @qty, @stock);",
            Db.P("@pr", prId), Db.P("@pid", productId), Db.P("@qty", qtyRequested), Db.P("@stock", currentStock))
    End Sub

    ''' <summary>Removes every line of a (Draft) PR before its lines are saved again.</summary>
    Public Sub DeleteItems(cn As MySqlConnection, tx As MySqlTransaction, prId As Integer)
        Db.ExecuteNonQuery(cn, tx, "DELETE FROM purchase_request_items WHERE pr_id = @pr;", Db.P("@pr", prId))
    End Sub

    ''' <summary>The newest Draft / Pending / Approved PR that already asks for the product, or Nothing.</summary>
    Public Function FindOpenPrNo(cn As MySqlConnection, tx As MySqlTransaction, productId As Integer,
                                 Optional excludePrId As Integer = 0) As String
        Return CType(Db.ExecuteScalar(cn, tx,
            "SELECT pr.pr_no FROM purchase_request_items pri JOIN purchase_requests pr ON pr.pr_id = pri.pr_id " &
            "WHERE pri.product_id = @pid AND pr.status IN ('Draft','Pending','Approved') AND pr.pr_id <> @ex " &
            "ORDER BY pr.pr_id DESC LIMIT 1;",
            Db.P("@pid", productId), Db.P("@ex", excludePrId)), String)
    End Function

    ''' <summary>
    ''' PRs newest first. <paramref name="statuses"/> Nothing or empty = all. Search matches the PR no., remarks,
    ''' requester and the products on it.
    ''' </summary>
    Public Function GetList(statuses As IList(Of String), search As String) As List(Of PurchaseRequest)
        Dim all = statuses Is Nothing OrElse statuses.Count = 0
        Dim list = If(all, "", String.Join(",", statuses))
        Dim t = Db.ExecuteDataTable(SelectColumns &
            "WHERE (@all = 1 OR FIND_IN_SET(pr.status, @statuses) > 0) " &
            "  AND (@search IS NULL OR pr.pr_no LIKE @like OR pr.remarks LIKE @like OR ur.full_name LIKE @like " &
            "       OR EXISTS (SELECT 1 FROM purchase_request_items i JOIN products p ON p.product_id = i.product_id " &
            "                  WHERE i.pr_id = pr.pr_id AND (p.name LIKE @like OR p.sku LIKE @like))) " &
            "ORDER BY FIELD(pr.status, 'Pending', 'Approved', 'Draft') = 0, FIELD(pr.status, 'Pending', 'Approved', 'Draft'), " &
            "         pr.created_at DESC, pr.pr_id DESC LIMIT 1000;",
            Db.P("@all", If(all, 1, 0)), Db.P("@statuses", list),
            Db.P("@search", NullIfBlank(search)), Db.P("@like", LikePattern(search)))
        Return t.Rows.Cast(Of DataRow)().Select(AddressOf Map).ToList()
    End Function

    ''' <summary>One PR with its lines, or Nothing.</summary>
    Public Function GetById(prId As Integer) As PurchaseRequest
        Dim t = Db.ExecuteDataTable(SelectColumns & "WHERE pr.pr_id = @id;", Db.P("@id", prId))
        If t.Rows.Count = 0 Then Return Nothing
        Dim pr = Map(t.Rows(0))
        pr.Items = Db.ExecuteDataTable(ItemColumns & "WHERE i.pr_id = @id ORDER BY i.pr_item_id;", Db.P("@id", prId)) _
            .Rows.Cast(Of DataRow)().Select(AddressOf MapItem).ToList()
        Return pr
    End Function

    ''' <summary>Locks the PR row for the rest of the transaction and returns it with its lines, or Nothing.</summary>
    Public Function LockById(cn As MySqlConnection, tx As MySqlTransaction, prId As Integer) As PurchaseRequest
        If Db.ExecuteScalar(cn, tx, "SELECT pr_id FROM purchase_requests WHERE pr_id = @id FOR UPDATE;",
                            Db.P("@id", prId)) Is Nothing Then Return Nothing
        Dim t = Db.ExecuteDataTable(cn, tx, SelectColumns & "WHERE pr.pr_id = @id;", Db.P("@id", prId))
        Dim pr = Map(t.Rows(0))
        pr.Items = Db.ExecuteDataTable(cn, tx, ItemColumns & "WHERE i.pr_id = @id ORDER BY i.pr_item_id;", Db.P("@id", prId)) _
            .Rows.Cast(Of DataRow)().Select(AddressOf MapItem).ToList()
        Return pr
    End Function

    Public Sub UpdateRemarks(cn As MySqlConnection, tx As MySqlTransaction, prId As Integer, remarks As String)
        Db.ExecuteNonQuery(cn, tx, "UPDATE purchase_requests SET remarks = @r WHERE pr_id = @id;",
                           Db.P("@r", remarks), Db.P("@id", prId))
    End Sub

    Public Sub SetStatus(cn As MySqlConnection, tx As MySqlTransaction, prId As Integer, status As String)
        Db.ExecuteNonQuery(cn, tx, "UPDATE purchase_requests SET status = @s WHERE pr_id = @id;",
                           Db.P("@s", status), Db.P("@id", prId))
    End Sub

    ''' <summary>Approve or reject: the status plus who decided and when (database time).</summary>
    Public Sub SetDecision(cn As MySqlConnection, tx As MySqlTransaction, prId As Integer, status As String, decidedBy As Integer,
                           remarks As String)
        Db.ExecuteNonQuery(cn, tx,
            "UPDATE purchase_requests SET status = @s, approved_by = @by, approved_at = NOW(), remarks = @r WHERE pr_id = @id;",
            Db.P("@s", status), Db.P("@by", decidedBy), Db.P("@r", remarks), Db.P("@id", prId))
    End Sub

    Private Shared Function Map(r As DataRow) As PurchaseRequest
        Return New PurchaseRequest With {
            .PrId = r.Int("pr_id"),
            .PrNo = r.Text("pr_no"),
            .RequestedBy = r.Int("requested_by"),
            .RequestedByName = r.Text("requested_by_name"),
            .Source = r.Text("source"),
            .Status = r.Text("status"),
            .Remarks = r.Str("remarks"),
            .ApprovedBy = r.IntOrNothing("approved_by"),
            .ApprovedByName = r.Str("approved_by_name"),
            .ApprovedAt = If(r.IsNull("approved_at"), CType(Nothing, DateTime?), r.Dt("approved_at")),
            .CreatedAt = r.Dt("created_at"),
            .ItemCount = r.Int("item_count"),
            .EstimatedTotal = Math.Round(r.Dec("est_total"), 2),
            .PoNos = r.Str("po_nos")
        }
    End Function

    Private Shared Function MapItem(r As DataRow) As PurchaseRequestItem
        Return New PurchaseRequestItem With {
            .PrItemId = r.Int("pr_item_id"),
            .ProductId = r.Int("product_id"),
            .ProductName = r.Text("product_name"),
            .Sku = r.Text("sku"),
            .Unit = r.Text("unit"),
            .QtyRequested = r.Dec("qty_requested"),
            .CurrentStockSnapshot = r.Dec("current_stock_snapshot"),
            .StockNow = r.Dec("stock_qty"),
            .CostPrice = r.Dec("cost_price"),
            .PreferredSupplierId = r.IntOrNothing("preferred_supplier_id"),
            .PreferredSupplierName = r.Str("supplier_name")
        }
    End Function

End Class
