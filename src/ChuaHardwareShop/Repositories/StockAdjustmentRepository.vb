Option Strict On
Option Explicit On

Imports MySqlConnector

''' <summary>SQL for the stock_adjustments table.</summary>
Public Class StockAdjustmentRepository

    Private Const SelectColumns As String =
        "SELECT a.adjustment_id, a.product_id, p.name AS product_name, p.sku, p.unit, p.stock_qty, a.qty_change, a.reason, " &
        "       a.status, a.requested_by, ru.full_name AS requested_by_name, a.approved_by, au.full_name AS approved_by_name, a.remarks, a.created_at " &
        "FROM stock_adjustments a " &
        "JOIN products p ON p.product_id = a.product_id " &
        "JOIN users ru ON ru.user_id = a.requested_by " &
        "LEFT JOIN users au ON au.user_id = a.approved_by "

    ''' <summary>Adjustments, Pending first, newest first. <paramref name="status"/> Nothing = all.</summary>
    Public Function GetList(status As String, search As String) As List(Of StockAdjustment)
        Dim t = Db.ExecuteDataTable(SelectColumns &
            "WHERE (@status IS NULL OR a.status = @status) AND (@search IS NULL OR p.name LIKE @like OR p.sku LIKE @like) " &
            "ORDER BY a.status = 'Pending' DESC, a.created_at DESC, a.adjustment_id DESC LIMIT 2000;",
            Db.P("@status", NullIfBlank(status)), Db.P("@search", NullIfBlank(search)), Db.P("@like", LikePattern(search)))
        Return t.Rows.Cast(Of DataRow)().Select(AddressOf Map).ToList()
    End Function

    ''' <summary>Locks the adjustment row until the transaction ends (so two Admins cannot approve it twice).</summary>
    Public Function LockById(cn As MySqlConnection, tx As MySqlTransaction, adjustmentId As Integer) As StockAdjustment
        ' Lock only the adjustment row (a FOR UPDATE on the joined query would also lock users and products).
        If Db.ExecuteScalar(cn, tx, "SELECT adjustment_id FROM stock_adjustments WHERE adjustment_id = @id FOR UPDATE;",
                            Db.P("@id", adjustmentId)) Is Nothing Then Return Nothing
        Dim t = Db.ExecuteDataTable(cn, tx, SelectColumns & "WHERE a.adjustment_id = @id;", Db.P("@id", adjustmentId))
        Return If(t.Rows.Count = 0, Nothing, Map(t.Rows(0)))
    End Function

    Public Function Insert(cn As MySqlConnection, tx As MySqlTransaction, productId As Integer, qtyChange As Decimal,
                           reason As String, requestedBy As Integer) As Integer
        Db.ExecuteNonQuery(cn, tx,
            "INSERT INTO stock_adjustments (product_id, qty_change, reason, status, requested_by) " &
            "VALUES (@pid, @qty, @reason, 'Pending', @by);",
            Db.P("@pid", productId), Db.P("@qty", qtyChange), Db.P("@reason", reason), Db.P("@by", requestedBy))
        Return CInt(Db.LastInsertId(cn, tx))
    End Function

    ''' <summary>Approved / Rejected by <paramref name="approvedBy"/>, with the Admin's remarks (Nothing = none).</summary>
    Public Sub SetStatus(cn As MySqlConnection, tx As MySqlTransaction, adjustmentId As Integer, status As String, approvedBy As Integer,
                         Optional remarks As String = Nothing)
        Db.ExecuteNonQuery(cn, tx,
            "UPDATE stock_adjustments SET status = @status, approved_by = @by, remarks = @remarks WHERE adjustment_id = @id;",
            Db.P("@status", status), Db.P("@by", approvedBy), Db.P("@remarks", remarks), Db.P("@id", adjustmentId))
    End Sub

    Private Shared Function Map(r As DataRow) As StockAdjustment
        Return New StockAdjustment With {
            .AdjustmentId = r.Int("adjustment_id"),
            .ProductId = r.Int("product_id"),
            .ProductName = r.Text("product_name"),
            .Sku = r.Text("sku"),
            .Unit = r.Text("unit"),
            .CurrentStock = r.Dec("stock_qty"),
            .QtyChange = r.Dec("qty_change"),
            .Reason = r.Text("reason"),
            .Status = r.Text("status"),
            .RequestedBy = r.Int("requested_by"),
            .RequestedByName = r.Text("requested_by_name"),
            .ApprovedBy = r.IntOrNothing("approved_by"),
            .ApprovedByName = r.Str("approved_by_name"),
            .Remarks = r.Str("remarks"),
            .CreatedAt = r.Dt("created_at")
        }
    End Function

End Class
