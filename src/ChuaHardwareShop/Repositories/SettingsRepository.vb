Option Strict On
Option Explicit On

Imports MySqlConnector

''' <summary>SQL for the settings table (key / value). Reading for the app goes through <see cref="AppSettings"/>.</summary>
Public Class SettingsRepository

    ''' <summary>Every key and value, by key.</summary>
    Public Function GetAll() As Dictionary(Of String, String)
        Dim t = Db.ExecuteDataTable("SELECT setting_key, setting_value FROM settings ORDER BY setting_key;")
        Dim map As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        For Each r As DataRow In t.Rows
            map(r.Text("setting_key")) = r.Text("setting_value")
        Next
        Return map
    End Function

    ''' <summary>Every key and value, locked until the transaction ends (so two saves cannot interleave).</summary>
    Public Function LockAll(cn As MySqlConnection, tx As MySqlTransaction) As Dictionary(Of String, String)
        Dim t = Db.ExecuteDataTable(cn, tx, "SELECT setting_key, setting_value FROM settings FOR UPDATE;")
        Dim map As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        For Each r As DataRow In t.Rows
            map(r.Text("setting_key")) = r.Text("setting_value")
        Next
        Return map
    End Function

    Public Sub Upsert(cn As MySqlConnection, tx As MySqlTransaction, key As String, value As String)
        Db.ExecuteNonQuery(cn, tx,
            "INSERT INTO settings (setting_key, setting_value) VALUES (@k, @v) ON DUPLICATE KEY UPDATE setting_value = VALUES(setting_value);",
            Db.P("@k", key), Db.P("@v", value))
    End Sub

End Class
