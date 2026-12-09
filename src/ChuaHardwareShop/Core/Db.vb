Option Strict On
Option Explicit On

Imports System.Configuration
Imports MySqlConnector

''' <summary>
''' Connection factory for the chua_hardware_shop database.
''' The connection string is read from App.config ("ChuaDb"); no SQL lives in this file.
''' Query helpers and transactions are added in Phase 2.
''' </summary>
Public NotInheritable Class Db

    Private Const ConnectionName As String = "ChuaDb"

    ''' <summary>How long the startup check waits for MySQL before giving up.</summary>
    Private Const TestTimeoutSeconds As UInteger = 5UI

    Private Sub New()
    End Sub

    ''' <summary>The "ChuaDb" connection string from App.config.</summary>
    Public Shared ReadOnly Property ConnectionString As String
        Get
            Dim setting As ConnectionStringSettings = ConfigurationManager.ConnectionStrings(ConnectionName)
            If setting Is Nothing OrElse String.IsNullOrWhiteSpace(setting.ConnectionString) Then
                Throw New ConfigurationErrorsException(
                    "The connection string """ & ConnectionName & """ is missing from App.config.")
            End If
            Return setting.ConnectionString
        End Get
    End Property

    ''' <summary>
    ''' Returns a new, closed connection. The caller opens it and disposes it:
    ''' <c>Using cn = Db.GetConnection() : cn.Open() ... End Using</c>
    ''' </summary>
    Public Shared Function GetConnection() As MySqlConnection
        Return New MySqlConnection(ConnectionString)
    End Function

    ''' <summary>Opens and closes one connection. True when the database can be reached.</summary>
    Public Shared Function TestConnection() As Boolean
        Dim ignored As String = Nothing
        Return TestConnection(ignored)
    End Function

    ''' <summary>
    ''' Opens and closes one connection. When it fails, <paramref name="friendlyMessage"/>
    ''' says what to do in words the shop staff can act on.
    ''' </summary>
    Public Shared Function TestConnection(ByRef friendlyMessage As String) As Boolean
        friendlyMessage = Nothing
        Try
            ' Same settings as App.config, but a short timeout so a stopped server fails fast.
            Dim builder As New MySqlConnectionStringBuilder(ConnectionString) With {
                .ConnectionTimeout = TestTimeoutSeconds
            }
            Using cn As New MySqlConnection(builder.ConnectionString)
                cn.Open()
                Using cmd As New MySqlCommand("SELECT 1;", cn)
                    cmd.ExecuteScalar()
                End Using
            End Using
            Return True

        Catch ex As MySqlException
            friendlyMessage = DescribeFailure(ex)
            Return False
        Catch ex As ConfigurationErrorsException
            friendlyMessage = ex.Message & Environment.NewLine & Environment.NewLine &
                "Reinstall the app or restore its ChuaHardwareShop.exe.config file."
            Return False
        Catch ex As ArgumentException
            ' The connection string in App.config could not be parsed.
            friendlyMessage = "The database settings in ChuaHardwareShop.exe.config are not valid." &
                Environment.NewLine & Environment.NewLine & ex.Message
            Return False
        End Try
    End Function

    Private Shared Function DescribeFailure(ex As MySqlException) As String
        Dim nl As String = Environment.NewLine
        Select Case ex.ErrorCode
            Case MySqlErrorCode.UnknownDatabase
                Return "MySQL is running, but the database ""chua_hardware_shop"" was not found." & nl & nl &
                    "Open phpMyAdmin (http://localhost/phpmyadmin) and import" & nl &
                    "database\01_schema.sql, then database\02_seed.sql."
            Case MySqlErrorCode.AccessDenied
                Return "MySQL refused the login for this app." & nl & nl &
                    "Check the user name and password (Uid / Pwd) in ChuaHardwareShop.exe.config."
            Case Else
                ' Server stopped, wrong port, or the PC cannot reach it.
                Return "Cannot connect to the database." & nl & nl &
                    "Start MySQL in XAMPP Control Panel, then open Chua Hardware Shop again." & nl & nl &
                    "Details: " & ex.Message
        End Select
    End Function

End Class
