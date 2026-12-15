Option Strict On
Option Explicit On

Imports System.Globalization
Imports System.Runtime.CompilerServices

''' <summary>Typed, NULL-safe reads from a DataRow for the repositories' Map functions.</summary>
Friend Module RowReader

    <Extension>
    Friend Function Int(row As DataRow, column As String) As Integer
        Return Convert.ToInt32(row(column), CultureInfo.InvariantCulture)
    End Function

    <Extension>
    Friend Function IntOrNothing(row As DataRow, column As String) As Integer?
        If row.IsNull(column) Then Return Nothing
        Return Convert.ToInt32(row(column), CultureInfo.InvariantCulture)
    End Function

    <Extension>
    Friend Function Lng(row As DataRow, column As String) As Long
        Return Convert.ToInt64(row(column), CultureInfo.InvariantCulture)
    End Function

    <Extension>
    Friend Function Dec(row As DataRow, column As String) As Decimal
        If row.IsNull(column) Then Return 0D
        Return Convert.ToDecimal(row(column), CultureInfo.InvariantCulture)
    End Function

    <Extension>
    Friend Function Str(row As DataRow, column As String) As String
        If row.IsNull(column) Then Return Nothing
        Return Convert.ToString(row(column), CultureInfo.InvariantCulture)
    End Function

    ''' <summary>Like <see cref="Str"/> but "" instead of Nothing.</summary>
    <Extension>
    Friend Function Text(row As DataRow, column As String) As String
        Return If(row.Str(column), "")
    End Function

    <Extension>
    Friend Function Bool(row As DataRow, column As String) As Boolean
        If row.IsNull(column) Then Return False
        Return Convert.ToBoolean(row(column), CultureInfo.InvariantCulture)
    End Function

    <Extension>
    Friend Function Dt(row As DataRow, column As String) As DateTime
        Return Convert.ToDateTime(row(column), CultureInfo.InvariantCulture)
    End Function

    ''' <summary>Escapes % and _ so user text is matched literally inside LIKE '%…%'.</summary>
    Friend Function LikePattern(search As String) As String
        Dim s = If(search, "").Trim().Replace("\", "\\").Replace("%", "\%").Replace("_", "\_")
        Return "%" & s & "%"
    End Function

    ''' <summary>
    ''' Word-by-word product search: every typed word must appear in the name (spaces in the name ignored, so "2x4" finds
    ''' "2 x 4 in"), the SKU, the barcode or <paramref name="extraNameColumn"/>, in any order: "lumber 2x4" finds
    ''' "Coco Lumber 2 x 4 in x 10 ft". An exact barcode always matches. Adds its parameters to <paramref name="parameters"/>;
    ''' returns "1=1" for an empty search.
    ''' </summary>
    Friend Function ProductSearchCondition(search As String, parameters As List(Of MySqlConnector.MySqlParameter),
                                           Optional extraNameColumn As String = Nothing) As String
        Dim text = If(search, "").Trim()
        If text.Length = 0 Then Return "1=1"
        Dim words = text.Split({" "c, ControlChars.Tab}, StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.OrdinalIgnoreCase).Take(8).ToList()
        Dim parts As New List(Of String)
        For i = 0 To words.Count - 1
            Dim name = "@psw" & i.ToString(CultureInfo.InvariantCulture)
            parameters.Add(Db.P(name, LikePattern(words(i))))
            parts.Add("(p.name LIKE " & name & " OR REPLACE(p.name, ' ', '') LIKE " & name & " OR p.sku LIKE " & name &
                      " OR p.barcode LIKE " & name & If(extraNameColumn Is Nothing, "", " OR " & extraNameColumn & " LIKE " & name) & ")")
        Next
        parameters.Add(Db.P("@psexact", text))
        Return "(p.barcode = @psexact OR (" & String.Join(" AND ", parts) & "))"
    End Function

    ''' <summary>Trimmed text, or Nothing when empty (sent to MySQL as NULL).</summary>
    Friend Function NullIfBlank(value As String) As String
        If String.IsNullOrWhiteSpace(value) Then Return Nothing
        Return value.Trim()
    End Function

End Module
