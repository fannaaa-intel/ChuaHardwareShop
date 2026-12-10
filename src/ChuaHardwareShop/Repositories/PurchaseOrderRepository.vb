Option Strict On
Option Explicit On

Imports MySqlConnector

''' <summary>SQL for purchase_orders / purchase_order_items.</summary>
Public Class PurchaseOrderRepository

    Private Const SelectColumns As String =
        "SELECT po.po_id, po.po_no, po.pr_id, pr.pr_no, po.supplier_id, s.name AS supplier_name, s.contact_person, s.phone, " &
        "       s.address, s.terms, po.status, po.order_date, po.expected_date, po.total_amount, " &
        "       po.created_by, uc.full_name AS created_by_name, po.approved_by, ua.full_name AS approved_by_name, po.remarks, " &
        "       (SELECT COUNT(*) FROM purchase_order_items i WHERE i.po_id = po.po_id) AS item_count, " &
        "       (SELECT COALESCE(SUM(i.qty_ordered), 0) FROM purchase_order_items i WHERE i.po_id = po.po_id) AS qty_ordered, " &
        "       (SELECT COALESCE(SUM(i.qty_received), 0) FROM purchase_order_items i WHERE i.po_id = po.po_id) AS qty_received, " &
        "       (SELECT COUNT(*) FROM purchase_order_items i WHERE i.po_id = po.po_id AND i.qty_received < i.qty_ordered) AS open_lines " &
        "FROM purchase_orders po " &
        "JOIN suppliers s ON s.supplier_id = po.supplier_id " &
        "JOIN users uc ON uc.user_id = po.created_by " &
        "LEFT JOIN users ua ON ua.user_id = po.approved_by " &
        "LEFT JOIN purchase_requests pr ON pr.pr_id = po.pr_id "

    Private Const ItemColumns As String =
        "SELECT i.po_item_id, i.po_id, i.product_id, p.name AS product_name, p.sku, p.unit, i.qty_ordered, i.qty_received, " &
        "       i.unit_cost, i.line_total, " &
        "       (SELECT COALESCE(SUM(g.qty_damaged), 0) FROM goods_receipt_items g WHERE g.po_item_id = i.po_item_id) AS qty_damaged " &
        "FROM purchase_order_items i JOIN products p ON p.product_id = i.product_id "

    ''' <summary>
    ''' POs: open ones first (by expected date), then newest. <paramref name="statuses"/> Nothing or empty = all.
    ''' Search matches the PO no., the PR no., the supplier and the products on it.
    ''' </summary>
    Public Function GetList(statuses As IList(Of String), supplierId As Integer?, search As String) As List(Of PurchaseOrder)
        Dim all = statuses Is Nothing OrElse statuses.Count = 0
        Dim t = Db.ExecuteDataTable(SelectColumns &
            "WHERE (@all = 1 OR FIND_IN_SET(po.status, @statuses) > 0) AND (@sup IS NULL OR po.supplier_id = @sup) " &
            "  AND (@search IS NULL OR po.po_no LIKE @like OR pr.pr_no LIKE @like OR s.name LIKE @like " &
            "       OR EXISTS (SELECT 1 FROM purchase_order_items i JOIN products p ON p.product_id = i.product_id " &
            "                  WHERE i.po_id = po.po_id AND (p.name LIKE @like OR p.sku LIKE @like))) " &
            "ORDER BY po.status IN ('Draft','ForApproval','Approved','PartiallyReceived') DESC, po.order_date DESC, po.po_id DESC LIMIT 1000;",
            Db.P("@all", If(all, 1, 0)), Db.P("@statuses", If(all, "", String.Join(",", statuses))), Db.P("@sup", supplierId),
            Db.P("@search", NullIfBlank(search)), Db.P("@like", LikePattern(search)))
        Return t.Rows.Cast(Of DataRow)().Select(AddressOf Map).ToList()
    End Function

    ''' <summary>One PO with its lines, or Nothing.</summary>
    Public Function GetById(poId As Integer) As PurchaseOrder
        Dim t = Db.ExecuteDataTable(SelectColumns & "WHERE po.po_id = @id;", Db.P("@id", poId))
        If t.Rows.Count = 0 Then Return Nothing
        Dim po = Map(t.Rows(0))
        po.Items = Db.ExecuteDataTable(ItemColumns & "WHERE i.po_id = @id ORDER BY i.po_item_id;", Db.P("@id", poId)) _
            .Rows.Cast(Of DataRow)().Select(AddressOf MapItem).ToList()
        Return po
    End Function

    ''' <summary>Locks the PO and its lines (FOR UPDATE) and returns them, or Nothing.</summary>
    Public Function LockById(cn As MySqlConnection, tx As MySqlTransaction, poId As Integer) As PurchaseOrder
        If Db.ExecuteScalar(cn, tx, "SELECT po_id FROM purchase_orders WHERE po_id = @id FOR UPDATE;",
                            Db.P("@id", poId)) Is Nothing Then Return Nothing
        Db.ExecuteDataTable(cn, tx, "SELECT po_item_id FROM purchase_order_items WHERE po_id = @id FOR UPDATE;", Db.P("@id", poId))
        Dim t = Db.ExecuteDataTable(cn, tx, SelectColumns & "WHERE po.po_id = @id;", Db.P("@id", poId))
        Dim po = Map(t.Rows(0))
        po.Items = Db.ExecuteDataTable(cn, tx, ItemColumns & "WHERE i.po_id = @id ORDER BY i.po_item_id;", Db.P("@id", poId)) _
            .Rows.Cast(Of DataRow)().Select(AddressOf MapItem).ToList()
        Return po
    End Function

    ''' <summary>Approved / partially received POs, oldest expected date first (the Receiving picker).</summary>
    Public Function GetReceivable() As List(Of PurchaseOrder)
        Dim t = Db.ExecuteDataTable(SelectColumns &
            "WHERE po.status IN ('Approved','PartiallyReceived') " &
            "ORDER BY po.expected_date IS NULL, po.expected_date, po.po_id;")
        Return t.Rows.Cast(Of DataRow)().Select(AddressOf Map).ToList()
    End Function

    Public Function InsertHeader(cn As MySqlConnection, tx As MySqlTransaction, poNo As String, prId As Integer?, supplierId As Integer,
                                 status As String, expectedDate As DateTime?, createdBy As Integer) As Integer
        Db.ExecuteNonQuery(cn, tx,
            "INSERT INTO purchase_orders (po_no, pr_id, supplier_id, status, order_date, expected_date, total_amount, created_by) " &
            "VALUES (@no, @pr, @sup, @status, NOW(), @expected, 0, @by);",
            Db.P("@no", poNo), Db.P("@pr", prId), Db.P("@sup", supplierId), Db.P("@status", status),
            Db.P("@expected", expectedDate), Db.P("@by", createdBy))
        Return CInt(Db.LastInsertId(cn, tx))
    End Function

    Public Sub UpdateHeader(cn As MySqlConnection, tx As MySqlTransaction, poId As Integer, supplierId As Integer, expectedDate As DateTime?)
        Db.ExecuteNonQuery(cn, tx, "UPDATE purchase_orders SET supplier_id = @sup, expected_date = @expected WHERE po_id = @id;",
                           Db.P("@sup", supplierId), Db.P("@expected", expectedDate), Db.P("@id", poId))
    End Sub

    Public Sub InsertItem(cn As MySqlConnection, tx As MySqlTransaction, poId As Integer, productId As Integer, qty As Decimal, unitCost As Decimal)
        Db.ExecuteNonQuery(cn, tx,
            "INSERT INTO purchase_order_items (po_id, product_id, qty_ordered, qty_received, unit_cost, line_total) " &
            "VALUES (@po, @pid, @qty, 0, @cost, ROUND(@qty * @cost, 2));",
            Db.P("@po", poId), Db.P("@pid", productId), Db.P("@qty", qty), Db.P("@cost", unitCost))
    End Sub

    ''' <summary>Removes every line of a Draft PO before its lines are saved again.</summary>
    Public Sub DeleteItems(cn As MySqlConnection, tx As MySqlTransaction, poId As Integer)
        Db.ExecuteNonQuery(cn, tx, "DELETE FROM purchase_order_items WHERE po_id = @po;", Db.P("@po", poId))
    End Sub

    ''' <summary>total_amount = sum of the line totals. Returns the new total.</summary>
    Public Function RecalculateTotal(cn As MySqlConnection, tx As MySqlTransaction, poId As Integer) As Decimal
        Db.ExecuteNonQuery(cn, tx,
            "UPDATE purchase_orders SET total_amount = (SELECT COALESCE(SUM(line_total), 0) FROM purchase_order_items WHERE po_id = @id) " &
            "WHERE po_id = @id;", Db.P("@id", poId))
        Return Convert.ToDecimal(Db.ExecuteScalar(cn, tx, "SELECT total_amount FROM purchase_orders WHERE po_id = @id;", Db.P("@id", poId)),
                                 Globalization.CultureInfo.InvariantCulture)
    End Function

    Public Sub SetStatus(cn As MySqlConnection, tx As MySqlTransaction, poId As Integer, status As String)
        Db.ExecuteNonQuery(cn, tx, "UPDATE purchase_orders SET status = @s WHERE po_id = @id;", Db.P("@s", status), Db.P("@id", poId))
    End Sub

    ''' <summary>For approval → Approved, with the Admin's remarks (Nothing = none).</summary>
    Public Sub SetApproved(cn As MySqlConnection, tx As MySqlTransaction, poId As Integer, approvedBy As Integer, Optional remarks As String = Nothing)
        Db.ExecuteNonQuery(cn, tx, "UPDATE purchase_orders SET status = 'Approved', approved_by = @by, remarks = @remarks WHERE po_id = @id;",
                           Db.P("@by", approvedBy), Db.P("@remarks", remarks), Db.P("@id", poId))
    End Sub

    ''' <summary>Admin rejection: For approval → Draft with the reason in the remarks, so Procurement can fix and resubmit, or cancel it.</summary>
    Public Sub ReturnToDraft(cn As MySqlConnection, tx As MySqlTransaction, poId As Integer, remarks As String)
        Db.ExecuteNonQuery(cn, tx, "UPDATE purchase_orders SET status = 'Draft', approved_by = NULL, remarks = @remarks WHERE po_id = @id;",
                           Db.P("@remarks", remarks), Db.P("@id", poId))
    End Sub

    ''' <summary>Adds good units to a line's qty_received.</summary>
    Public Sub AddReceived(cn As MySqlConnection, tx As MySqlTransaction, poItemId As Integer, qty As Decimal)
        Db.ExecuteNonQuery(cn, tx, "UPDATE purchase_order_items SET qty_received = qty_received + @q WHERE po_item_id = @id;",
                           Db.P("@q", qty), Db.P("@id", poItemId))
    End Sub

    ''' <summary>
    ''' The cost of the newest receipt of <paramref name="productId"/> from <paramref name="supplierId"/>, else the cost on
    ''' the newest non-cancelled PO line from that supplier, else Nothing.
    ''' </summary>
    Public Function GetLastCost(cn As MySqlConnection, tx As MySqlTransaction, productId As Integer, supplierId As Integer) As Decimal?
        Dim v = Db.ExecuteScalar(cn, tx,
            "SELECT COALESCE(" &
            "  (SELECT gri.unit_cost FROM goods_receipt_items gri JOIN goods_receipts gr ON gr.gr_id = gri.gr_id " &
            "     JOIN purchase_orders po ON po.po_id = gr.po_id " &
            "     WHERE gri.product_id = @pid AND po.supplier_id = @sup AND gri.qty_received > 0 ORDER BY gr.received_at DESC, gri.gr_item_id DESC LIMIT 1), " &
            "  (SELECT i.unit_cost FROM purchase_order_items i JOIN purchase_orders po ON po.po_id = i.po_id " &
            "     WHERE i.product_id = @pid AND po.supplier_id = @sup AND po.status <> 'Cancelled' ORDER BY po.order_date DESC, i.po_item_id DESC LIMIT 1));",
            Db.P("@pid", productId), Db.P("@sup", supplierId))
        If v Is Nothing Then Return Nothing
        Return Convert.ToDecimal(v, Globalization.CultureInfo.InvariantCulture)
    End Function

    ''' <summary>Newest received cost of every product ever delivered by <paramref name="supplierId"/> (PO editor defaults).</summary>
    Public Function GetLastCosts(supplierId As Integer) As Dictionary(Of Integer, Decimal)
        Dim t = Db.ExecuteDataTable(
            "SELECT x.product_id, " &
            "  (SELECT gri.unit_cost FROM goods_receipt_items gri JOIN goods_receipts gr ON gr.gr_id = gri.gr_id " &
            "     JOIN purchase_orders po ON po.po_id = gr.po_id " &
            "     WHERE gri.product_id = x.product_id AND po.supplier_id = @sup AND gri.qty_received > 0 ORDER BY gr.received_at DESC, gri.gr_item_id DESC LIMIT 1) AS cost " &
            "FROM (SELECT DISTINCT gri.product_id FROM goods_receipt_items gri JOIN goods_receipts gr ON gr.gr_id = gri.gr_id " &
            "      JOIN purchase_orders po ON po.po_id = gr.po_id WHERE po.supplier_id = @sup AND gri.qty_received > 0) x;",
            Db.P("@sup", supplierId))
        Dim result As New Dictionary(Of Integer, Decimal)
        For Each r As DataRow In t.Rows
            If Not r.IsNull("cost") Then result(r.Int("product_id")) = r.Dec("cost")
        Next
        Return result
    End Function

    Friend Shared Function Map(r As DataRow) As PurchaseOrder
        Return New PurchaseOrder With {
            .PoId = r.Int("po_id"),
            .PoNo = r.Text("po_no"),
            .PrId = r.IntOrNothing("pr_id"),
            .PrNo = r.Str("pr_no"),
            .SupplierId = r.Int("supplier_id"),
            .SupplierName = r.Text("supplier_name"),
            .SupplierContact = r.Str("contact_person"),
            .SupplierPhone = r.Str("phone"),
            .SupplierAddress = r.Str("address"),
            .SupplierTerms = r.Str("terms"),
            .Status = r.Text("status"),
            .OrderDate = r.Dt("order_date"),
            .ExpectedDate = If(r.IsNull("expected_date"), CType(Nothing, DateTime?), r.Dt("expected_date")),
            .TotalAmount = r.Dec("total_amount"),
            .CreatedBy = r.Int("created_by"),
            .CreatedByName = r.Text("created_by_name"),
            .ApprovedBy = r.IntOrNothing("approved_by"),
            .ApprovedByName = r.Str("approved_by_name"),
            .Remarks = r.Str("remarks"),
            .ItemCount = r.Int("item_count"),
            .QtyOrderedTotal = r.Dec("qty_ordered"),
            .QtyReceivedTotal = r.Dec("qty_received"),
            .OpenLineCount = r.Int("open_lines")
        }
    End Function

    Private Shared Function MapItem(r As DataRow) As PurchaseOrderItem
        Return New PurchaseOrderItem With {
            .PoItemId = r.Int("po_item_id"),
            .PoId = r.Int("po_id"),
            .ProductId = r.Int("product_id"),
            .ProductName = r.Text("product_name"),
            .Sku = r.Text("sku"),
            .Unit = r.Text("unit"),
            .QtyOrdered = r.Dec("qty_ordered"),
            .QtyReceived = r.Dec("qty_received"),
            .QtyDamaged = r.Dec("qty_damaged"),
            .UnitCost = r.Dec("unit_cost"),
            .LineTotal = r.Dec("line_total")
        }
    End Function

End Class
