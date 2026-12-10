Option Strict On
Option Explicit On

Imports System.Globalization
Imports System.IO
Imports System.Text

''' <summary>
''' Writes unexpected errors to a daily text file: %LOCALAPPDATA%\ChuaHardwareShop\logs\error-yyyyMMdd.log.
''' A file, not audit_logs, because the error may be that the database is down. Files older than
''' <see cref="KeepDays"/> days are deleted. Logging never throws: a failure to log must not hide the real error.
''' </summary>
Public NotInheritable Class ErrorLog

    Public Const KeepDays As Integer = 30
    Private Shared ReadOnly WriteLock As New Object()
    Private Shared _cleaned As Boolean

    Private Sub New()
    End Sub

    ''' <summary>The folder of the log files.</summary>
    Public Shared ReadOnly Property Folder As String
        Get
            Return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ChuaHardwareShop", "logs")
        End Get
    End Property

    ''' <summary>Appends one entry: time, user, where it happened, and the full exception (with inner exceptions and stack).</summary>
    Public Shared Sub Write(context As String, ex As Exception)
        Try
            Dim sb As New StringBuilder()
            sb.Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture))
            sb.Append(" | ").Append(If(Session.IsLoggedIn, Session.CurrentUser.Username, "(not signed in)"))
            sb.Append(" | ").AppendLine(If(context, ""))
            sb.AppendLine(If(ex Is Nothing, "(no exception)", ex.ToString()))
            sb.AppendLine(New String("-"c, 80))

            SyncLock WriteLock
                Directory.CreateDirectory(Folder)
                Dim file = Path.Combine(Folder, "error-" & DateTime.Today.ToString("yyyyMMdd", CultureInfo.InvariantCulture) & ".log")
                IO.File.AppendAllText(file, sb.ToString(), Encoding.UTF8)
                If Not _cleaned Then
                    _cleaned = True
                    DeleteOldFiles()
                End If
            End SyncLock
        Catch
            ' Never let logging fail the caller.
        End Try
        Trace.TraceError(context & ": " & If(ex Is Nothing, "", ex.ToString()))
    End Sub

    Private Shared Sub DeleteOldFiles()
        Dim cutoff = DateTime.Today.AddDays(-KeepDays)
        For Each f In Directory.GetFiles(Folder, "error-*.log")
            Try
                If IO.File.GetLastWriteTime(f) < cutoff Then IO.File.Delete(f)
            Catch
            End Try
        Next
    End Sub

End Class
