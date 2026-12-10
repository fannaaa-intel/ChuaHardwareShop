Option Strict On
Option Explicit On

Imports MySqlConnector

''' <summary>
''' Brings a database imported from an older 01_schema.sql / 02_seed.sql up to date at startup, so nobody has to
''' re-import (and lose data) after an update. Every step is idempotent (ADD COLUMN IF NOT EXISTS, INSERT IGNORE).
''' Phase 6: review remarks on purchase_orders and stock_adjustments, backup settings.
''' </summary>
Public NotInheritable Class SchemaUpgrade

    Private Shared ReadOnly Steps As String() = {
        "ALTER TABLE purchase_orders ADD COLUMN IF NOT EXISTS remarks VARCHAR(255) NULL AFTER approved_by;",
        "ALTER TABLE stock_adjustments ADD COLUMN IF NOT EXISTS remarks VARCHAR(255) NULL AFTER approved_by;",
        "INSERT IGNORE INTO settings (setting_key, setting_value) VALUES ('mysql_bin_path', 'C:\\xampp\\mysql\\bin'), ('backup_folder', '');"
    }

    Private Sub New()
    End Sub

    ''' <summary>Runs every step. Returns Nothing on success, else a message for the user (the app still starts).</summary>
    Public Shared Function Run() As String
        Try
            For Each stepSql In Steps
                Db.ExecuteNonQuery(stepSql)
            Next
            Return Nothing
        Catch ex As MySqlException
            Trace.TraceError("Schema upgrade failed: " & ex.ToString())
            Return "The database could not be updated for this version of " & UiHelpers.AppTitle & "." & Environment.NewLine & Environment.NewLine &
                   "Approvals may not work until it is. Ask whoever set up the database to give the app's MySQL user the ALTER privilege," &
                   " or re-import database\01_schema.sql and 02_seed.sql (this deletes the data: back up first)." & Environment.NewLine & Environment.NewLine &
                   "Details: " & ex.Message
        End Try
    End Function

End Class
