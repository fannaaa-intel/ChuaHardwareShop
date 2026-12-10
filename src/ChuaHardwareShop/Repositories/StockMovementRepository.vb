Option Strict On
Option Explicit On

Imports System.Globalization

''' <summary>
''' Read-only SQL for the stock ledger (stock_movements). Rows are written only by
''' <see cref="StockRepository"/> on behalf of <see cref="StockService"/>.
''' </summary>
Public Class StockMovementRepository

    ' Joins every source document so the ledger can show INV-…, GR-…, RET-…, SRET-… numbers.
    Private Const SelectColumns As String =
        "SELECT m.movement_id, m.product_id, p.name AS product_name, p.sku, p.unit, m.movement_type, m.qty_change, " &
        "       m.balance_after, m.reference_type, m.reference_id, m.remarks, u.full_name AS user_name, m.created_at, " &
        "       CASE m.reference_type " &
        "         WHEN 'Sale' THEN sa.invoice_no " &
        "         WHEN 'SaleReturn' THEN sr.return_no " &
        "         WHEN 'GoodsReceipt' THEN gr.gr_no " &
        "         WHEN 'SupplierReturn' THEN sret.sret_no " &
        "         WHEN 'StockAdjustment' THEN CONCAT('ADJ #', m.reference_id) " &
        "         WHEN 'DamagedStock' THEN CONCAT('DMG #', m.reference_id) " &
        "         ELSE NULL END AS reference_text " &
        "FROM stock_movements m " &
        "JOIN products p ON p.product_id = m.product_id " &
        "JOIN users u ON u.user_id = m.user_id " &
        "LEFT JOIN sales sa ON m.reference_type = 'Sale' AND sa.sale_id = m.reference_id " &
        "LEFT JOIN sale_returns sr ON m.reference_type = 'SaleReturn' AND sr.return_id = m.reference_id " &
        "LEFT JOIN goods_receipts gr ON m.reference_type = 'GoodsReceipt' AND gr.gr_id = m.reference_id " &
        "LEFT JOIN supplier_returns sret ON m.reference_type = 'SupplierReturn' AND sret.sret_id = m.reference_id "

    ''' <summary>
    ''' Movements from <paramref name="fromDate"/> (inclusive) to <paramref name="toDate"/> (exclusive).
    ''' One product: oldest first, so the balance reads as a running balance. All products: newest first.
    ''' </summary>
    Public Function GetLedger(productId As Integer?, fromDate As DateTime?, toDate As DateTime?,
                              movementType As StockMovementType?, Optional limit As Integer = 5000) As List(Of StockMovement)
        Dim order = If(productId.HasValue, "ORDER BY m.created_at, m.movement_id ", "ORDER BY m.created_at DESC, m.movement_id DESC ")
        Dim t = Db.ExecuteDataTable(SelectColumns &
            "WHERE (@pid IS NULL OR m.product_id = @pid) AND (@from IS NULL OR m.created_at >= @from) " &
            "  AND (@to IS NULL OR m.created_at < @to) AND (@type IS NULL OR m.movement_type = @type) " &
            order & "LIMIT @limit;",
            Db.P("@pid", productId), Db.P("@from", fromDate), Db.P("@to", toDate),
            Db.P("@type", If(movementType.HasValue, MovementDbValue(movementType.Value), Nothing)),
            Db.P("@limit", limit))
        Return t.Rows.Cast(Of DataRow)().Select(AddressOf Map).ToList()
    End Function

    ''' <summary>The product's balance just before <paramref name="fromDate"/> (0 when it had no movement yet).</summary>
    Public Function GetBalanceBefore(productId As Integer, fromDate As DateTime) As Decimal
        Dim value = Db.ExecuteScalar(
            "SELECT balance_after FROM stock_movements WHERE product_id = @pid AND created_at < @from " &
            "ORDER BY created_at DESC, movement_id DESC LIMIT 1;",
            Db.P("@pid", productId), Db.P("@from", fromDate))
        Return If(value Is Nothing, 0D, Convert.ToDecimal(value, CultureInfo.InvariantCulture))
    End Function

    ''' <summary>The newest <paramref name="count"/> movements of all products.</summary>
    Public Async Function GetRecentAsync(count As Integer) As Task(Of List(Of StockMovement))
        Dim t = Await Db.ExecuteDataTableAsync(SelectColumns & "ORDER BY m.created_at DESC, m.movement_id DESC LIMIT @n;",
                                               Db.P("@n", count)).ConfigureAwait(False)
        Return t.Rows.Cast(Of DataRow)().Select(AddressOf Map).ToList()
    End Function

    Private Shared Function Map(r As DataRow) As StockMovement
        Return New StockMovement With {
            .MovementId = r.Lng("movement_id"),
            .ProductId = r.Int("product_id"),
            .ProductName = r.Text("product_name"),
            .Sku = r.Text("sku"),
            .Unit = r.Text("unit"),
            .MovementType = ParseMovementType(r.Text("movement_type")),
            .QtyChange = r.Dec("qty_change"),
            .BalanceAfter = r.Dec("balance_after"),
            .ReferenceType = r.Str("reference_type"),
            .ReferenceId = r.IntOrNothing("reference_id"),
            .ReferenceText = r.Str("reference_text"),
            .Remarks = r.Str("remarks"),
            .UserName = r.Text("user_name"),
            .CreatedAt = r.Dt("created_at")
        }
    End Function

End Class
