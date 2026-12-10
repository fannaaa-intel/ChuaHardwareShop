Option Strict On
Option Explicit On

Imports System.Configuration
Imports MySqlConnector

''' <summary>
''' Connection factory and query helpers for the chua_hardware_shop database.
''' The connection string is read from App.config ("ChuaDb").
'''
''' Rules (Plan.md section 3):
''' <list type="bullet">
''' <item>Only parameterized SQL: pass values as <see cref="MySqlParameter"/>s (see <see cref="P"/>).</item>
''' <item>Anything that touches more than one table runs inside <see cref="RunInTransaction(Action(Of MySqlConnection, MySqlTransaction))"/>
''' and uses the (cn, tx) overloads, so it commits or rolls back as one unit.</item>
''' <item>Forms never call this class. Repositories and Core classes do.</item>
''' </list>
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

    ''' <summary>
    ''' Builds a parameter. <c>Nothing</c> (including an empty Nullable) is sent as SQL NULL.
    ''' Example: <c>Db.P("@id", userId)</c>
    ''' </summary>
    Public Shared Function P(name As String, value As Object) As MySqlParameter
        Return New MySqlParameter(name, If(value, DBNull.Value))
    End Function

#Region "Synchronous helpers (own connection)"

    ''' <summary>Runs INSERT / UPDATE / DELETE on its own connection. Returns the rows affected.</summary>
    Public Shared Function ExecuteNonQuery(sql As String, ParamArray parameters As MySqlParameter()) As Integer
        Using cn = GetConnection()
            cn.Open()
            Using cmd = CreateCommand(cn, Nothing, sql, parameters)
                Return cmd.ExecuteNonQuery()
            End Using
        End Using
    End Function

    ''' <summary>Returns the first column of the first row, or <c>Nothing</c> when there is no row or it is NULL.</summary>
    Public Shared Function ExecuteScalar(sql As String, ParamArray parameters As MySqlParameter()) As Object
        Using cn = GetConnection()
            cn.Open()
            Using cmd = CreateCommand(cn, Nothing, sql, parameters)
                Return NullToNothing(cmd.ExecuteScalar())
            End Using
        End Using
    End Function

    ''' <summary>Runs a SELECT and returns all rows.</summary>
    Public Shared Function ExecuteDataTable(sql As String, ParamArray parameters As MySqlParameter()) As DataTable
        Using cn = GetConnection()
            cn.Open()
            Using cmd = CreateCommand(cn, Nothing, sql, parameters)
                Return LoadTable(cmd)
            End Using
        End Using
    End Function

#End Region

#Region "Synchronous helpers (inside a transaction)"

    ''' <summary>INSERT / UPDATE / DELETE inside the caller's transaction.</summary>
    Public Shared Function ExecuteNonQuery(cn As MySqlConnection, tx As MySqlTransaction, sql As String,
                                           ParamArray parameters As MySqlParameter()) As Integer
        RequireOpen(cn)
        Using cmd = CreateCommand(cn, tx, sql, parameters)
            Return cmd.ExecuteNonQuery()
        End Using
    End Function

    ''' <summary>Scalar query inside the caller's transaction. NULL comes back as <c>Nothing</c>.</summary>
    Public Shared Function ExecuteScalar(cn As MySqlConnection, tx As MySqlTransaction, sql As String,
                                         ParamArray parameters As MySqlParameter()) As Object
        RequireOpen(cn)
        Using cmd = CreateCommand(cn, tx, sql, parameters)
            Return NullToNothing(cmd.ExecuteScalar())
        End Using
    End Function

    ''' <summary>SELECT inside the caller's transaction (use it with FOR UPDATE to lock rows).</summary>
    Public Shared Function ExecuteDataTable(cn As MySqlConnection, tx As MySqlTransaction, sql As String,
                                            ParamArray parameters As MySqlParameter()) As DataTable
        RequireOpen(cn)
        Using cmd = CreateCommand(cn, tx, sql, parameters)
            Return LoadTable(cmd)
        End Using
    End Function

    ''' <summary>The AUTO_INCREMENT id of the last INSERT on this connection.</summary>
    Public Shared Function LastInsertId(cn As MySqlConnection, tx As MySqlTransaction) As Long
        Return Convert.ToInt64(ExecuteScalar(cn, tx, "SELECT LAST_INSERT_ID();"), Globalization.CultureInfo.InvariantCulture)
    End Function

#End Region

#Region "Asynchronous helpers"

    ''' <summary>Async <see cref="ExecuteNonQuery(String, MySqlParameter())"/>. Safe to await from the UI thread.</summary>
    Public Shared Async Function ExecuteNonQueryAsync(sql As String, ParamArray parameters As MySqlParameter()) As Task(Of Integer)
        Using cn = GetConnection()
            Await cn.OpenAsync().ConfigureAwait(False)
            Using cmd = CreateCommand(cn, Nothing, sql, parameters)
                Return Await cmd.ExecuteNonQueryAsync().ConfigureAwait(False)
            End Using
        End Using
    End Function

    ''' <summary>Async <see cref="ExecuteScalar(String, MySqlParameter())"/>.</summary>
    Public Shared Async Function ExecuteScalarAsync(sql As String, ParamArray parameters As MySqlParameter()) As Task(Of Object)
        Using cn = GetConnection()
            Await cn.OpenAsync().ConfigureAwait(False)
            Using cmd = CreateCommand(cn, Nothing, sql, parameters)
                Return NullToNothing(Await cmd.ExecuteScalarAsync().ConfigureAwait(False))
            End Using
        End Using
    End Function

    ''' <summary>Async <see cref="ExecuteDataTable(String, MySqlParameter())"/>. Dashboards use this.</summary>
    Public Shared Async Function ExecuteDataTableAsync(sql As String, ParamArray parameters As MySqlParameter()) As Task(Of DataTable)
        Using cn = GetConnection()
            Await cn.OpenAsync().ConfigureAwait(False)
            Using cmd = CreateCommand(cn, Nothing, sql, parameters)
                Using reader = Await cmd.ExecuteReaderAsync().ConfigureAwait(False)
                    Dim table As New DataTable()
                    table.Locale = Globalization.CultureInfo.InvariantCulture
                    table.Load(reader)
                    Return table
                End Using
            End Using
        End Using
    End Function

    ''' <summary>INSERT / UPDATE / DELETE inside the caller's transaction, async.</summary>
    Public Shared Async Function ExecuteNonQueryAsync(cn As MySqlConnection, tx As MySqlTransaction, sql As String,
                                                      ParamArray parameters As MySqlParameter()) As Task(Of Integer)
        RequireOpen(cn)
        Using cmd = CreateCommand(cn, tx, sql, parameters)
            Return Await cmd.ExecuteNonQueryAsync().ConfigureAwait(False)
        End Using
    End Function

    ''' <summary>Scalar query inside the caller's transaction, async.</summary>
    Public Shared Async Function ExecuteScalarAsync(cn As MySqlConnection, tx As MySqlTransaction, sql As String,
                                                    ParamArray parameters As MySqlParameter()) As Task(Of Object)
        RequireOpen(cn)
        Using cmd = CreateCommand(cn, tx, sql, parameters)
            Return NullToNothing(Await cmd.ExecuteScalarAsync().ConfigureAwait(False))
        End Using
    End Function

#End Region

#Region "Transactions"

    ''' <summary>
    ''' Opens a connection, starts a transaction, runs <paramref name="work"/> and commits.
    ''' If <paramref name="work"/> throws, the transaction is rolled back and the exception is re-thrown,
    ''' so a failed sale or receipt never leaves half-written rows.
    ''' </summary>
    Public Shared Sub RunInTransaction(work As Action(Of MySqlConnection, MySqlTransaction))
        If work Is Nothing Then Throw New ArgumentNullException(NameOf(work))
        Using cn = GetConnection()
            cn.Open()
            Using tx = cn.BeginTransaction()
                Try
                    work(cn, tx)
                    tx.Commit()
                Catch
                    SafeRollback(tx)
                    Throw
                End Try
            End Using
        End Using
    End Sub

    ''' <summary>Same as <see cref="RunInTransaction(Action(Of MySqlConnection, MySqlTransaction))"/> but returns a value (e.g. the new id).</summary>
    Public Shared Function RunInTransaction(Of T)(work As Func(Of MySqlConnection, MySqlTransaction, T)) As T
        If work Is Nothing Then Throw New ArgumentNullException(NameOf(work))
        Using cn = GetConnection()
            cn.Open()
            Using tx = cn.BeginTransaction()
                Try
                    Dim result As T = work(cn, tx)
                    tx.Commit()
                    Return result
                Catch
                    SafeRollback(tx)
                    Throw
                End Try
            End Using
        End Using
    End Function

    ''' <summary>Async transaction. Commits when <paramref name="work"/> completes, rolls back if it throws.</summary>
    Public Shared Async Function RunInTransactionAsync(work As Func(Of MySqlConnection, MySqlTransaction, Task)) As Task
        If work Is Nothing Then Throw New ArgumentNullException(NameOf(work))
        Using cn = GetConnection()
            Await cn.OpenAsync().ConfigureAwait(False)
            Using tx = Await cn.BeginTransactionAsync().ConfigureAwait(False)
                Dim failed As Boolean = True
                Try
                    Await work(cn, tx).ConfigureAwait(False)
                    Await tx.CommitAsync().ConfigureAwait(False)
                    failed = False
                Finally
                    ' VB cannot Await inside Catch/Finally, so the rollback is synchronous.
                    If failed Then SafeRollback(tx)
                End Try
            End Using
        End Using
    End Function

    ''' <summary>Async transaction that returns a value.</summary>
    Public Shared Async Function RunInTransactionAsync(Of T)(work As Func(Of MySqlConnection, MySqlTransaction, Task(Of T))) As Task(Of T)
        If work Is Nothing Then Throw New ArgumentNullException(NameOf(work))
        Using cn = GetConnection()
            Await cn.OpenAsync().ConfigureAwait(False)
            Using tx = Await cn.BeginTransactionAsync().ConfigureAwait(False)
                Dim failed As Boolean = True
                Try
                    Dim result As T = Await work(cn, tx).ConfigureAwait(False)
                    Await tx.CommitAsync().ConfigureAwait(False)
                    failed = False
                    Return result
                Finally
                    If failed Then SafeRollback(tx)
                End Try
            End Using
        End Using
    End Function

    Private Shared Sub SafeRollback(tx As MySqlTransaction)
        Try
            tx.Rollback()
        Catch ex As MySqlException
            ' The connection is already broken; the server discards the open transaction anyway.
            Trace.TraceWarning("Rollback failed: " & ex.Message)
        Catch ex As InvalidOperationException
            Trace.TraceWarning("Rollback failed: " & ex.Message)
        End Try
    End Sub

#End Region

#Region "Startup check"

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

    ''' <summary>Turns a MySQL error into a message the shop staff can act on.</summary>
    Public Shared Function DescribeFailure(ex As MySqlException) As String
        If ex Is Nothing Then Return "The database reported an error."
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
                    "Start MySQL in XAMPP Control Panel, then try again." & nl & nl &
                    "Details: " & ex.Message
        End Select
    End Function

#End Region

#Region "Internals"

    Private Shared Function CreateCommand(cn As MySqlConnection, tx As MySqlTransaction, sql As String,
                                          parameters As MySqlParameter()) As MySqlCommand
        If String.IsNullOrWhiteSpace(sql) Then Throw New ArgumentException("SQL text is required.", NameOf(sql))
        Dim cmd As New MySqlCommand(sql, cn, tx)
        If parameters IsNot Nothing Then
            For Each parameter In parameters
                If parameter IsNot Nothing Then cmd.Parameters.Add(parameter)
            Next
        End If
        Return cmd
    End Function

    Private Shared Function LoadTable(cmd As MySqlCommand) As DataTable
        Using reader = cmd.ExecuteReader()
            Dim table As New DataTable()
            table.Locale = Globalization.CultureInfo.InvariantCulture
            table.Load(reader)
            Return table
        End Using
    End Function

    Private Shared Function NullToNothing(value As Object) As Object
        If value Is Nothing OrElse TypeOf value Is DBNull Then Return Nothing
        Return value
    End Function

    Private Shared Sub RequireOpen(cn As MySqlConnection)
        If cn Is Nothing Then Throw New ArgumentNullException(NameOf(cn))
        If cn.State <> ConnectionState.Open Then
            Throw New InvalidOperationException("The connection must be open. Use Db.RunInTransaction to get one.")
        End If
    End Sub

#End Region

End Class
