Option Strict On
Option Explicit On

Imports System.Globalization
Imports MySqlConnector

''' <summary>
''' Document numbers from the number_series table.
'''
''' Formats:
''' <list type="bullet">
''' <item>INV (sales invoices): INV-20261209-0283 — date-stamped; the counter is yearly, so it never repeats.</item>
''' <item>Everything else: PR-2026-0007, PO-2026-0012, GR-…, RET-…, SRET-…</item>
''' </list>
''' The counter resets to 1 when the year changes. The row is locked with SELECT … FOR UPDATE,
''' so two cashiers on the LAN never get the same number. The date comes from the database server,
''' not the PC clock.
''' </summary>
Public NotInheritable Class NumberSeries

    Public Const Invoice As String = "INV"
    Public Const PurchaseRequest As String = "PR"
    Public Const PurchaseOrder As String = "PO"
    Public Const GoodsReceipt As String = "GR"
    Public Const SaleReturn As String = "RET"
    Public Const SupplierReturn As String = "SRET"

    ''' <summary>Series whose numbers carry the full date (yyyyMMdd) instead of the year.</summary>
    Private Shared ReadOnly DateStampedSeries As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {Invoice}

    Private Sub New()
    End Sub

    ''' <summary>
    ''' Reserves and returns the next number inside the caller's transaction. If the transaction
    ''' rolls back, the number is released again (no gaps from failed sales).
    ''' </summary>
    Public Shared Function NextNumber(seriesKey As String, cn As MySqlConnection, tx As MySqlTransaction) As String
        If String.IsNullOrWhiteSpace(seriesKey) Then Throw New ArgumentException("A series key is required.", NameOf(seriesKey))
        If cn Is Nothing OrElse tx Is Nothing Then
            Throw New ArgumentNullException(NameOf(tx), "NextNumber must run inside the caller's transaction (Db.RunInTransaction).")
        End If

        Dim rows = Db.ExecuteDataTable(cn, tx,
            "SELECT prefix, last_number, `year`, NOW() AS db_now " &
            "FROM number_series WHERE series_key = @key FOR UPDATE;",
            Db.P("@key", seriesKey))
        If rows.Rows.Count = 0 Then
            Throw New InvalidOperationException("Number series """ & seriesKey & """ is missing from the number_series table.")
        End If

        Dim row = rows.Rows(0)
        Dim prefix = Convert.ToString(row("prefix"), CultureInfo.InvariantCulture)
        Dim lastNumber = Convert.ToInt32(row("last_number"), CultureInfo.InvariantCulture)
        Dim seriesYear = Convert.ToInt32(row("year"), CultureInfo.InvariantCulture)
        Dim dbNow = Convert.ToDateTime(row("db_now"), CultureInfo.InvariantCulture)

        If seriesYear <> dbNow.Year Then
            lastNumber = 0
            seriesYear = dbNow.Year
        End If
        Dim nextValue = lastNumber + 1

        Db.ExecuteNonQuery(cn, tx,
            "UPDATE number_series SET last_number = @n, `year` = @y WHERE series_key = @key;",
            Db.P("@n", nextValue), Db.P("@y", seriesYear), Db.P("@key", seriesKey))

        Return BuildNumber(seriesKey, prefix, nextValue, dbNow)
    End Function

    ''' <summary>Reserves a number in its own transaction (for a document saved separately).</summary>
    Public Shared Function NextNumber(seriesKey As String) As String
        Return Db.RunInTransaction(Function(cn, tx) NextNumber(seriesKey, cn, tx))
    End Function

    ''' <summary>Formats a number without touching the database: ("INV", "INV-", 1, 2026-12-09) -> INV-20261209-0001.</summary>
    Public Shared Function BuildNumber(seriesKey As String, prefix As String, number As Integer, documentDate As DateTime) As String
        Dim stamp = If(DateStampedSeries.Contains(seriesKey),
                       documentDate.ToString("yyyyMMdd", CultureInfo.InvariantCulture),
                       documentDate.ToString("yyyy", CultureInfo.InvariantCulture))
        Return prefix & stamp & "-" & number.ToString("0000", CultureInfo.InvariantCulture)
    End Function

End Class
