Option Strict On
Option Explicit On

Imports MySqlConnector

''' <summary>SQL for the damaged_stock table.</summary>
Public Class DamagedStockRepository

    Private Const SelectColumns As String =
        "SELECT d.damage_id, d.product_id, p.name AS product_name, p.sku, p.unit, p.cost_price, p.preferred_supplier_id, " &
        "       d.qty, d.source, d.reason, d.status, d.reference_id, d.reported_by, u.full_name AS reported_by_name, d.created_at, " &
        "       (SELECT sr.sret_no FROM supplier_returns sr WHERE sr.damage_id = d.damage_id ORDER BY sr.sret_id DESC LIMIT 1) AS sret_no " &
        "FROM damaged_stock d " &
        "JOIN products p ON p.product_id = d.product_id " &
        "JOIN users u ON u.user_id = d.reported_by "

    ''' <summary>Damage records, open ones (Reported) first, newest first. <paramref name="status"/> Nothing = all.</summary>
    Public Function GetList(status As DamageStatus?, search As String) As List(Of DamagedStock)
        Dim t = Db.ExecuteDataTable(SelectColumns &
            "WHERE (@status IS NULL OR d.status = @status) AND (@search IS NULL OR p.name LIKE @like OR p.sku LIKE @like) " &
            "ORDER BY d.status = 'Reported' DESC, d.created_at DESC, d.damage_id DESC LIMIT 2000;",
            Db.P("@status", If(status.HasValue, status.Value.ToString(), Nothing)),
            Db.P("@search", NullIfBlank(search)), Db.P("@like", LikePattern(search)))
        Return t.Rows.Cast(Of DataRow)().Select(AddressOf Map).ToList()
    End Function

    Public Function LockById(cn As MySqlConnection, tx As MySqlTransaction, damageId As Integer) As DamagedStock
        ' Lock only the damage row (a FOR UPDATE on the joined query would also lock users and products).
        If Db.ExecuteScalar(cn, tx, "SELECT damage_id FROM damaged_stock WHERE damage_id = @id FOR UPDATE;",
                            Db.P("@id", damageId)) Is Nothing Then Return Nothing
        Dim t = Db.ExecuteDataTable(cn, tx, SelectColumns & "WHERE d.damage_id = @id;", Db.P("@id", damageId))
        Return If(t.Rows.Count = 0, Nothing, Map(t.Rows(0)))
    End Function

    Public Function Insert(cn As MySqlConnection, tx As MySqlTransaction, productId As Integer, qty As Decimal,
                           source As DamageSource, reason As String, referenceId As Integer?, reportedBy As Integer) As Integer
        Db.ExecuteNonQuery(cn, tx,
            "INSERT INTO damaged_stock (product_id, qty, source, reason, status, reference_id, reported_by) " &
            "VALUES (@pid, @qty, @source, @reason, 'Reported', @ref, @by);",
            Db.P("@pid", productId), Db.P("@qty", qty), Db.P("@source", source.ToString()), Db.P("@reason", reason),
            Db.P("@ref", referenceId), Db.P("@by", reportedBy))
        Return CInt(Db.LastInsertId(cn, tx))
    End Function

    Public Sub SetStatus(cn As MySqlConnection, tx As MySqlTransaction, damageId As Integer, status As DamageStatus)
        Db.ExecuteNonQuery(cn, tx, "UPDATE damaged_stock SET status = @status WHERE damage_id = @id;",
                           Db.P("@status", status.ToString()), Db.P("@id", damageId))
    End Sub

    Private Shared Function Map(r As DataRow) As DamagedStock
        Return New DamagedStock With {
            .DamageId = r.Int("damage_id"),
            .ProductId = r.Int("product_id"),
            .ProductName = r.Text("product_name"),
            .Sku = r.Text("sku"),
            .Unit = r.Text("unit"),
            .CostPrice = r.Dec("cost_price"),
            .PreferredSupplierId = r.IntOrNothing("preferred_supplier_id"),
            .Qty = r.Dec("qty"),
            .Source = CType([Enum].Parse(GetType(DamageSource), r.Text("source"), True), DamageSource),
            .Reason = r.Str("reason"),
            .Status = CType([Enum].Parse(GetType(DamageStatus), r.Text("status"), True), DamageStatus),
            .ReferenceId = r.IntOrNothing("reference_id"),
            .ReportedBy = r.Int("reported_by"),
            .ReportedByName = r.Text("reported_by_name"),
            .CreatedAt = r.Dt("created_at"),
            .SupplierReturnNo = r.Str("sret_no")
        }
    End Function

End Class
