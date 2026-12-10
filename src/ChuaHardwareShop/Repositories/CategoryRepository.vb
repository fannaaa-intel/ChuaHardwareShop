Option Strict On
Option Explicit On

Imports MySqlConnector

''' <summary>SQL for the categories table.</summary>
Public Class CategoryRepository

    Public Function GetAll(includeInactive As Boolean, search As String) As List(Of Category)
        Dim t = Db.ExecuteDataTable(
            "SELECT c.category_id, c.name, c.is_active, " &
            "       (SELECT COUNT(*) FROM products p WHERE p.category_id = c.category_id AND p.is_active = 1) AS product_count " &
            "FROM categories c " &
            "WHERE (@all = 1 OR c.is_active = 1) AND (@search IS NULL OR c.name LIKE @like) " &
            "ORDER BY c.is_active DESC, c.name;",
            Db.P("@all", If(includeInactive, 1, 0)), Db.P("@search", NullIfBlank(search)), Db.P("@like", LikePattern(search)))
        Return t.Rows.Cast(Of DataRow)().Select(AddressOf Map).ToList()
    End Function

    ''' <summary>Active categories for pickers, plus <paramref name="alsoId"/> (the product's current one) even if inactive.</summary>
    Public Function GetLookups(Optional alsoId As Integer? = Nothing) As List(Of LookupItem)
        Dim t = Db.ExecuteDataTable(
            "SELECT category_id, name FROM categories WHERE is_active = 1 OR category_id = @also ORDER BY name;",
            Db.P("@also", alsoId))
        Return t.Rows.Cast(Of DataRow)().Select(Function(r) New LookupItem(r.Int("category_id"), r.Text("name"))).ToList()
    End Function

    Public Function GetById(cn As MySqlConnection, tx As MySqlTransaction, categoryId As Integer) As Category
        Dim t = Db.ExecuteDataTable(cn, tx,
            "SELECT c.category_id, c.name, c.is_active, " &
            "       (SELECT COUNT(*) FROM products p WHERE p.category_id = c.category_id AND p.is_active = 1) AS product_count " &
            "FROM categories c WHERE c.category_id = @id;", Db.P("@id", categoryId))
        Return If(t.Rows.Count = 0, Nothing, Map(t.Rows(0)))
    End Function

    ''' <summary>True when another category already has this name (names are compared case-insensitively).</summary>
    Public Function NameExists(cn As MySqlConnection, tx As MySqlTransaction, name As String, excludeId As Integer) As Boolean
        Return Convert.ToInt32(Db.ExecuteScalar(cn, tx,
            "SELECT COUNT(*) FROM categories WHERE name = @name AND category_id <> @id;",
            Db.P("@name", name), Db.P("@id", excludeId)), Globalization.CultureInfo.InvariantCulture) > 0
    End Function

    Public Function Insert(cn As MySqlConnection, tx As MySqlTransaction, name As String) As Integer
        Db.ExecuteNonQuery(cn, tx, "INSERT INTO categories (name, is_active) VALUES (@name, 1);", Db.P("@name", name))
        Return CInt(Db.LastInsertId(cn, tx))
    End Function

    Public Sub Rename(cn As MySqlConnection, tx As MySqlTransaction, categoryId As Integer, name As String)
        Db.ExecuteNonQuery(cn, tx, "UPDATE categories SET name = @name WHERE category_id = @id;",
                           Db.P("@name", name), Db.P("@id", categoryId))
    End Sub

    Public Sub SetActive(cn As MySqlConnection, tx As MySqlTransaction, categoryId As Integer, active As Boolean)
        Db.ExecuteNonQuery(cn, tx, "UPDATE categories SET is_active = @active WHERE category_id = @id;",
                           Db.P("@active", If(active, 1, 0)), Db.P("@id", categoryId))
    End Sub

    Private Shared Function Map(r As DataRow) As Category
        Return New Category With {
            .CategoryId = r.Int("category_id"),
            .Name = r.Text("name"),
            .IsActive = r.Bool("is_active"),
            .ProductCount = r.Int("product_count")
        }
    End Function

End Class
