Option Strict On
Option Explicit On

Imports MySqlConnector

''' <summary>
''' Writes to audit_logs (Plan.md section 5, row 9: "anything important is logged and visible to Admin").
'''
''' Pass the caller's transaction when the logged action is part of one: the log row then commits
''' or rolls back with the action. Without a transaction a failed log write is traced and swallowed,
''' because the action it describes has already been saved.
''' </summary>
Public NotInheritable Class AuditLogger

    Private Const MaxActionLength As Integer = 100
    Private Const MaxDetailsLength As Integer = 60000

    Private Sub New()
    End Sub

    ''' <summary>Logs as the signed-in user (or NULL when nobody is signed in).</summary>
    Public Shared Sub Log(auditModule As AuditModule, action As String, details As String,
                          Optional tx As MySqlTransaction = Nothing)
        LogAs(CurrentUserId(), auditModule, action, details, tx)
    End Sub

    ''' <summary>Logs as the signed-in user, using an app module (Admin / POS / Inventory / Procurement).</summary>
    Public Shared Sub Log(appModule As AppModule, action As String, details As String,
                          Optional tx As MySqlTransaction = Nothing)
        LogAs(CurrentUserId(), ToAuditModule(appModule), action, details, tx)
    End Sub

    ''' <summary>Logs for a specific user id, e.g. a failed login before anyone is signed in. <c>Nothing</c> = no user.</summary>
    Public Shared Sub LogAs(userId As Integer?, auditModule As AuditModule, action As String, details As String,
                            Optional tx As MySqlTransaction = Nothing)
        Dim parameters = BuildParameters(userId, auditModule, action, details)
        If tx IsNot Nothing Then
            ' Part of the caller's unit of work: let any failure roll the whole thing back.
            AuditLogRepository.Insert(tx.Connection, tx, parameters)
            Return
        End If

        Try
            AuditLogRepository.Insert(parameters)
        Catch ex As MySqlException
            Trace.TraceWarning("Audit log write failed (" & action & "): " & ex.Message)
        End Try
    End Sub

    ''' <summary>Async log as the signed-in user, outside any transaction.</summary>
    Public Shared Async Function LogAsync(auditModule As AuditModule, action As String, details As String) As Task
        Try
            Await AuditLogRepository.InsertAsync(BuildParameters(CurrentUserId(), auditModule, action, details)).ConfigureAwait(False)
        Catch ex As MySqlException
            Trace.TraceWarning("Audit log write failed (" & action & "): " & ex.Message)
        End Try
    End Function

    Private Shared Function CurrentUserId() As Integer?
        If Session.IsLoggedIn Then Return Session.UserId
        Return Nothing
    End Function

    Private Shared Function BuildParameters(userId As Integer?, auditModule As AuditModule,
                                            action As String, details As String) As MySqlParameter()
        If String.IsNullOrWhiteSpace(action) Then Throw New ArgumentException("An audit action is required.", NameOf(action))
        Return {
            Db.P("@user_id", userId),
            Db.P("@module", auditModule.ToString()),
            Db.P("@action", Truncate(action.Trim(), MaxActionLength)),
            Db.P("@details", If(details Is Nothing, Nothing, Truncate(details, MaxDetailsLength)))
        }
    End Function

    Private Shared Function Truncate(text As String, maxLength As Integer) As String
        Return If(text.Length <= maxLength, text, text.Substring(0, maxLength))
    End Function

End Class
