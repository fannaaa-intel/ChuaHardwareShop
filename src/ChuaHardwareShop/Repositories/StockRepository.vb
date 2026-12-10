Option Strict On
Option Explicit On

Imports MySqlConnector

''' <summary>The locked stock figures of one product.</summary>
Friend NotInheritable Class LockedStock
    Public Property ProductId As Integer
    Public Property Name As String = ""
    Public Property Unit As String = ""
    Public Property StockQty As Decimal
    Public Property DamagedQty As Decimal
End Class

''' <summary>
''' ★ The only SQL in the app that writes products.stock_qty, products.damaged_qty and stock_movements.
''' Used by <see cref="StockService"/> and nothing else (Plan.md section 5, stock rule).
''' Every method runs inside the caller's transaction.
''' </summary>
Friend NotInheritable Class StockRepository

    Private Sub New()
    End Sub

    ''' <summary>SELECT … FOR UPDATE: other transactions wait on this product until ours commits.</summary>
    Friend Shared Function LockProduct(cn As MySqlConnection, tx As MySqlTransaction, productId As Integer) As LockedStock
        Dim t = Db.ExecuteDataTable(cn, tx,
            "SELECT product_id, name, unit, stock_qty, damaged_qty FROM products WHERE product_id = @id FOR UPDATE;",
            Db.P("@id", productId))
        If t.Rows.Count = 0 Then Return Nothing
        Dim r = t.Rows(0)
        Return New LockedStock With {
            .ProductId = r.Int("product_id"),
            .Name = r.Text("name"),
            .Unit = r.Text("unit"),
            .StockQty = r.Dec("stock_qty"),
            .DamagedQty = r.Dec("damaged_qty")
        }
    End Function

    Friend Shared Sub UpdateStockQty(cn As MySqlConnection, tx As MySqlTransaction, productId As Integer, newQty As Decimal)
        Db.ExecuteNonQuery(cn, tx, "UPDATE products SET stock_qty = @qty WHERE product_id = @id;",
                           Db.P("@qty", newQty), Db.P("@id", productId))
    End Sub

    Friend Shared Sub UpdateDamagedQty(cn As MySqlConnection, tx As MySqlTransaction, productId As Integer, newQty As Decimal)
        Db.ExecuteNonQuery(cn, tx, "UPDATE products SET damaged_qty = @qty WHERE product_id = @id;",
                           Db.P("@qty", newQty), Db.P("@id", productId))
    End Sub

    ''' <summary>Writes one ledger row and returns its movement_id.</summary>
    Friend Shared Function InsertMovement(cn As MySqlConnection, tx As MySqlTransaction, productId As Integer,
                                          movementType As String, qtyChange As Decimal, balanceAfter As Decimal,
                                          referenceType As String, referenceId As Integer?, remarks As String,
                                          userId As Integer) As Long
        Db.ExecuteNonQuery(cn, tx,
            "INSERT INTO stock_movements (product_id, movement_type, qty_change, balance_after, reference_type, reference_id, remarks, user_id) " &
            "VALUES (@product_id, @type, @qty, @balance, @ref_type, @ref_id, @remarks, @user_id);",
            Db.P("@product_id", productId), Db.P("@type", movementType), Db.P("@qty", qtyChange),
            Db.P("@balance", balanceAfter), Db.P("@ref_type", referenceType), Db.P("@ref_id", referenceId),
            Db.P("@remarks", remarks), Db.P("@user_id", userId))
        Return Db.LastInsertId(cn, tx)
    End Function

End Class
