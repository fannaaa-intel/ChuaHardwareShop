Option Strict On
Option Explicit On

Imports System.Globalization

''' <summary>
''' Cached read of the settings table. Loaded on first use; call <see cref="Reload"/> after
''' Admin → Settings saves, so every screen sees the new values.
''' </summary>
Public NotInheritable Class AppSettings

    Private Shared ReadOnly SyncRoot As New Object()
    Private Shared _cache As Dictionary(Of String, String)

    Private Sub New()
    End Sub

    ''' <summary>Reads every setting from the database again.</summary>
    Public Shared Sub Reload()
        Dim table = Db.ExecuteDataTable("SELECT setting_key, setting_value FROM settings;")
        Dim map As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        For Each row As DataRow In table.Rows
            Dim key = Convert.ToString(row("setting_key"), CultureInfo.InvariantCulture)
            map(key) = If(row.IsNull("setting_value"), "", Convert.ToString(row("setting_value"), CultureInfo.InvariantCulture))
        Next
        SyncLock SyncRoot
            _cache = map
        End SyncLock
    End Sub

    ''' <summary>True when the key exists in the settings table.</summary>
    Public Shared Function Contains(key As String) As Boolean
        Return Values().ContainsKey(key)
    End Function

    Public Shared Function GetString(key As String, Optional defaultValue As String = "") As String
        Dim value As String = Nothing
        If Values().TryGetValue(key, value) AndAlso value IsNot Nothing Then Return value
        Return defaultValue
    End Function

    Public Shared Function GetDecimal(key As String, defaultValue As Decimal) As Decimal
        Dim result As Decimal
        If Decimal.TryParse(GetString(key, Nothing), NumberStyles.Number, CultureInfo.InvariantCulture, result) Then Return result
        Return defaultValue
    End Function

    Public Shared Function GetInteger(key As String, defaultValue As Integer) As Integer
        Dim result As Integer
        If Integer.TryParse(GetString(key, Nothing), NumberStyles.Integer, CultureInfo.InvariantCulture, result) Then Return result
        Return defaultValue
    End Function

    ''' <summary>Accepts 1/0, true/false, yes/no, on/off.</summary>
    Public Shared Function GetBoolean(key As String, defaultValue As Boolean) As Boolean
        Dim text = GetString(key, Nothing)
        If text Is Nothing Then Return defaultValue
        Select Case text.Trim().ToLowerInvariant()
            Case "1", "true", "yes", "on" : Return True
            Case "0", "false", "no", "off" : Return False
            Case Else : Return defaultValue
        End Select
    End Function

#Region "Typed settings (keys from 02_seed.sql)"

    Public Shared ReadOnly Property StoreName As String
        Get
            Return GetString("store_name", "Chua Hardware Shop")
        End Get
    End Property

    Public Shared ReadOnly Property StoreAddress As String
        Get
            Return GetString("store_address")
        End Get
    End Property

    Public Shared ReadOnly Property Tin As String
        Get
            Return GetString("tin")
        End Get
    End Property

    Public Shared ReadOnly Property VatRegistered As Boolean
        Get
            Return GetBoolean("vat_registered", True)
        End Get
    End Property

    ''' <summary>VAT rate in percent, e.g. 12.</summary>
    Public Shared ReadOnly Property VatRate As Decimal
        Get
            Return GetDecimal("vat_rate", 12D)
        End Get
    End Property

    Public Shared ReadOnly Property ReceiptFooter As String
        Get
            Return GetString("receipt_footer")
        End Get
    End Property

    Public Shared ReadOnly Property AllowNegativeStock As Boolean
        Get
            Return GetBoolean("allow_negative_stock", False)
        End Get
    End Property

    Public Shared ReadOnly Property DefaultReorderLevel As Decimal
        Get
            Return GetDecimal("default_reorder_level", 10D)
        End Get
    End Property

#End Region

    Private Shared Function Values() As Dictionary(Of String, String)
        Dim current As Dictionary(Of String, String)
        SyncLock SyncRoot
            current = _cache
        End SyncLock
        If current Is Nothing Then
            Reload()
            SyncLock SyncRoot
                current = _cache
            End SyncLock
        End If
        Return current
    End Function

End Class
