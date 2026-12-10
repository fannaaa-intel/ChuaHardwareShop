Option Strict On
Option Explicit On

Imports MySqlConnector

''' <summary>SQL for the number_series table. Used only by <see cref="NumberSeries"/>, inside the caller's transaction.</summary>
Friend NotInheritable Class NumberSeriesRepository

    Private Sub New()
    End Sub

    ''' <summary>The series row locked until the transaction ends, with the database server's clock. Columns: prefix, last_number, year, db_now.</summary>
    Friend Shared Function Lock(cn As MySqlConnection, tx As MySqlTransaction, seriesKey As String) As DataRow
        Dim rows = Db.ExecuteDataTable(cn, tx,
            "SELECT prefix, last_number, `year`, NOW() AS db_now " &
            "FROM number_series WHERE series_key = @key FOR UPDATE;",
            Db.P("@key", seriesKey))
        Return If(rows.Rows.Count = 0, Nothing, rows.Rows(0))
    End Function

    Friend Shared Sub Save(cn As MySqlConnection, tx As MySqlTransaction, seriesKey As String, lastNumber As Integer, seriesYear As Integer)
        Db.ExecuteNonQuery(cn, tx,
            "UPDATE number_series SET last_number = @n, `year` = @y WHERE series_key = @key;",
            Db.P("@n", lastNumber), Db.P("@y", seriesYear), Db.P("@key", seriesKey))
    End Sub

End Class
