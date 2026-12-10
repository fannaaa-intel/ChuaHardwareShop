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

    ''' <summary>Trimmed text, or Nothing when empty (sent to MySQL as NULL).</summary>
    Friend Function NullIfBlank(value As String) As String
        If String.IsNullOrWhiteSpace(value) Then Return Nothing
        Return value.Trim()
    End Function

End Module
