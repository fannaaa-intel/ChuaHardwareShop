Option Strict On
Option Explicit On

Imports System.Globalization
Imports MySqlConnector

''' <summary>SQL for product_images: one JPEG per product.</summary>
Public Class ProductImageRepository

    ''' <summary>The stored JPEG, or Nothing when the product has no photo.</summary>
    Public Function GetImage(productId As Integer) As Byte()
        Return TryCast(Db.ExecuteScalar("SELECT image FROM product_images WHERE product_id = @id;", Db.P("@id", productId)), Byte())
    End Function

    ''' <summary>The JPEGs of several products at once (gallery thumbnails). Products without a photo are left out.</summary>
    Public Function GetImages(productIds As IEnumerable(Of Integer)) As Dictionary(Of Integer, Byte())
        Dim result As New Dictionary(Of Integer, Byte())
        Dim ids = productIds.Distinct().ToList()
        ' Small batches keep each result well under max_allowed_packet.
        For i = 0 To ids.Count - 1 Step 20
            Dim batch = ids.Skip(i).Take(20).ToList()
            Dim list = String.Join(",", batch.Select(Function(id) id.ToString(CultureInfo.InvariantCulture)))
            Dim t = Db.ExecuteDataTable("SELECT product_id, image FROM product_images WHERE product_id IN (" & list & ");")
            For Each r As DataRow In t.Rows
                Dim bytes = TryCast(r("image"), Byte())
                If bytes IsNot Nothing Then result(r.Int("product_id")) = bytes
            Next
        Next
        Return result
    End Function

    Public Sub Save(cn As MySqlConnection, tx As MySqlTransaction, productId As Integer, jpeg As Byte())
        Dim p As New MySqlParameter("@img", MySqlDbType.MediumBlob) With {.Value = jpeg}
        Db.ExecuteNonQuery(cn, tx,
            "INSERT INTO product_images (product_id, image) VALUES (@id, @img) " &
            "ON DUPLICATE KEY UPDATE image = VALUES(image), updated_at = CURRENT_TIMESTAMP;",
            Db.P("@id", productId), p)
    End Sub

    ''' <summary>Returns True when a photo was deleted.</summary>
    Public Function Delete(cn As MySqlConnection, tx As MySqlTransaction, productId As Integer) As Boolean
        Return Db.ExecuteNonQuery(cn, tx, "DELETE FROM product_images WHERE product_id = @id;", Db.P("@id", productId)) > 0
    End Function

End Class
