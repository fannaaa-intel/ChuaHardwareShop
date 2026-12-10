Option Strict On
Option Explicit On

Imports MySqlConnector

''' <summary>SQL for the suppliers table: pickers (Inventory, Procurement) and supplier maintenance (Phase 5).</summary>
Public Class SupplierRepository

    ''' <summary>Value of good units received, from the receipts (not the PO totals).</summary>
    Private Const SelectColumns As String =
        "SELECT s.supplier_id, s.name, s.contact_person, s.phone, s.email, s.address, s.terms, s.is_active, " &
        "  (SELECT COUNT(*) FROM purchase_orders po WHERE po.supplier_id = s.supplier_id) AS po_count, " &
        "  (SELECT COUNT(*) FROM purchase_orders po WHERE po.supplier_id = s.supplier_id " &
        "     AND po.status IN ('Draft','ForApproval','Approved','PartiallyReceived')) AS open_po_count, " &
        "  (SELECT MAX(po.order_date) FROM purchase_orders po WHERE po.supplier_id = s.supplier_id AND po.status <> 'Cancelled') AS last_order, " &
        "  (SELECT COALESCE(SUM(gri.qty_received * gri.unit_cost), 0) FROM goods_receipt_items gri " &
        "     JOIN goods_receipts gr ON gr.gr_id = gri.gr_id JOIN purchase_orders po ON po.po_id = gr.po_id " &
        "     WHERE po.supplier_id = s.supplier_id) AS total_purchased " &
        "FROM suppliers s "

    ''' <summary>Active suppliers, plus <paramref name="alsoId"/> even if inactive (so a saved choice still shows).</summary>
    Public Function GetLookups(Optional alsoId As Integer? = Nothing) As List(Of LookupItem)
        Dim t = Db.ExecuteDataTable(
            "SELECT supplier_id, name FROM suppliers WHERE is_active = 1 OR supplier_id = @also ORDER BY name;",
            Db.P("@also", alsoId))
        Return t.Rows.Cast(Of DataRow)().Select(Function(r) New LookupItem(r.Int("supplier_id"), r.Text("name"))).ToList()
    End Function

    ''' <summary>Suppliers by name. <paramref name="active"/> Nothing = all.</summary>
    Public Function GetList(active As Boolean?, search As String) As List(Of Supplier)
        Dim t = Db.ExecuteDataTable(SelectColumns &
            "WHERE (@active IS NULL OR s.is_active = @active) " &
            "  AND (@search IS NULL OR s.name LIKE @like OR s.contact_person LIKE @like OR s.phone LIKE @like OR s.email LIKE @like) " &
            "ORDER BY s.is_active DESC, s.name;",
            Db.P("@active", If(active.HasValue, CType(If(active.Value, 1, 0), Object), Nothing)),
            Db.P("@search", NullIfBlank(search)), Db.P("@like", LikePattern(search)))
        Return t.Rows.Cast(Of DataRow)().Select(AddressOf Map).ToList()
    End Function

    Public Function GetById(supplierId As Integer) As Supplier
        Dim t = Db.ExecuteDataTable(SelectColumns & "WHERE s.supplier_id = @id;", Db.P("@id", supplierId))
        Return If(t.Rows.Count = 0, Nothing, Map(t.Rows(0)))
    End Function

    Public Function GetById(cn As MySqlConnection, tx As MySqlTransaction, supplierId As Integer) As Supplier
        Dim t = Db.ExecuteDataTable(cn, tx, SelectColumns & "WHERE s.supplier_id = @id;", Db.P("@id", supplierId))
        Return If(t.Rows.Count = 0, Nothing, Map(t.Rows(0)))
    End Function

    Public Function NameExists(cn As MySqlConnection, tx As MySqlTransaction, name As String, excludeId As Integer) As Boolean
        Return Db.ExecuteScalar(cn, tx, "SELECT 1 FROM suppliers WHERE name = @name AND supplier_id <> @id LIMIT 1;",
                                Db.P("@name", name), Db.P("@id", excludeId)) IsNot Nothing
    End Function

    Public Function Insert(cn As MySqlConnection, tx As MySqlTransaction, s As Supplier) As Integer
        Db.ExecuteNonQuery(cn, tx,
            "INSERT INTO suppliers (name, contact_person, phone, email, address, terms, is_active) " &
            "VALUES (@name, @contact, @phone, @email, @address, @terms, 1);",
            Db.P("@name", s.Name), Db.P("@contact", s.ContactPerson), Db.P("@phone", s.Phone), Db.P("@email", s.Email),
            Db.P("@address", s.Address), Db.P("@terms", s.Terms))
        Return CInt(Db.LastInsertId(cn, tx))
    End Function

    Public Sub Update(cn As MySqlConnection, tx As MySqlTransaction, s As Supplier)
        Db.ExecuteNonQuery(cn, tx,
            "UPDATE suppliers SET name = @name, contact_person = @contact, phone = @phone, email = @email, " &
            "address = @address, terms = @terms WHERE supplier_id = @id;",
            Db.P("@name", s.Name), Db.P("@contact", s.ContactPerson), Db.P("@phone", s.Phone), Db.P("@email", s.Email),
            Db.P("@address", s.Address), Db.P("@terms", s.Terms), Db.P("@id", s.SupplierId))
    End Sub

    Public Sub SetActive(cn As MySqlConnection, tx As MySqlTransaction, supplierId As Integer, active As Boolean)
        Db.ExecuteNonQuery(cn, tx, "UPDATE suppliers SET is_active = @a WHERE supplier_id = @id;",
                           Db.P("@a", If(active, 1, 0)), Db.P("@id", supplierId))
    End Sub

    ''' <summary>Active products that name this supplier as preferred.</summary>
    Public Function CountPreferredProducts(cn As MySqlConnection, tx As MySqlTransaction, supplierId As Integer) As Integer
        Return Convert.ToInt32(Db.ExecuteScalar(cn, tx,
            "SELECT COUNT(*) FROM products WHERE preferred_supplier_id = @id AND is_active = 1;", Db.P("@id", supplierId)),
            Globalization.CultureInfo.InvariantCulture)
    End Function

    Private Shared Function Map(r As DataRow) As Supplier
        Return New Supplier With {
            .SupplierId = r.Int("supplier_id"),
            .Name = r.Text("name"),
            .ContactPerson = r.Str("contact_person"),
            .Phone = r.Str("phone"),
            .Email = r.Str("email"),
            .Address = r.Str("address"),
            .Terms = r.Str("terms"),
            .IsActive = r.Bool("is_active"),
            .PoCount = r.Int("po_count"),
            .OpenPoCount = r.Int("open_po_count"),
            .LastOrderDate = If(r.IsNull("last_order"), CType(Nothing, DateTime?), r.Dt("last_order")),
            .TotalPurchased = r.Dec("total_purchased")
        }
    End Function

End Class
