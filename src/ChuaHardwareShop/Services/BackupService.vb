Option Strict On
Option Explicit On

Imports System.Globalization
Imports System.IO
Imports System.Text
Imports MySqlConnector

''' <summary>
''' Backup and restore (Plan.md 8.1) with XAMPP's own tools: mysqldump writes a .sql file to the backup folder, and mysql
''' reads one back. The tools are found in the "mysql_bin_path" setting (default C:\xampp\mysql\bin). Server, port, user
''' and database come from the app's connection string; the password goes in the MYSQL_PWD environment variable of the
''' child process, never on its command line.
''' </summary>
Public Class BackupService

    Public Const DefaultMySqlBinPath As String = "C:\xampp\mysql\bin"
    Private Const FilePrefix As String = "chua_hardware_shop_"
    Private Const ToolTimeoutMs As Integer = 10 * 60 * 1000

    Private Shared Sub RequireAdmin()
        If Not Session.IsAdmin Then Throw New UnauthorizedAccessException("Only an Admin can back up or restore the database.")
    End Sub

#Region "Folders and files"

    ''' <summary>
    ''' The folder backups go to: the "backup_folder" setting when set; else the nearest database\backups folder above the
    ''' app (the project's own folder when it runs from bin\Debug); else database\backups next to the app. Created if missing.
    ''' </summary>
    Public Shared Function GetBackupFolder() As String
        Dim configured = AppSettings.GetString("backup_folder").Trim()
        Dim folder As String
        If configured.Length > 0 Then
            folder = configured
        Else
            folder = FindProjectBackups()
            If folder Is Nothing Then folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "database", "backups")
        End If
        Directory.CreateDirectory(folder)
        Return folder
    End Function

    Private Shared Function FindProjectBackups() As String
        Dim dir = New DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory)
        While dir IsNot Nothing
            Dim candidate = Path.Combine(dir.FullName, "database", "backups")
            If Directory.Exists(candidate) Then Return candidate
            dir = dir.Parent
        End While
        Return Nothing
    End Function

    ''' <summary>The .sql files in the backup folder and its per-day subfolders (yyyy-MM-dd), newest first.</summary>
    Public Function GetBackups() As List(Of BackupFile)
        RequireAdmin()
        Dim folder = GetBackupFolder()
        Return New DirectoryInfo(folder).GetFiles("*.sql", SearchOption.AllDirectories).
            OrderByDescending(Function(f) f.LastWriteTime).
            Select(Function(f) New BackupFile With {.FullPath = f.FullName, .Name = f.Name, .CreatedAt = f.LastWriteTime, .SizeBytes = f.Length}).
            ToList()
    End Function

    ''' <summary>
    ''' 2026-12-10\chua_hardware_shop_20261210_1432.sql (one subfolder per day), or …_2.sql, …_3.sql when that name is taken.
    ''' </summary>
    Private Shared Function NewBackupPath(folder As String, suffix As String) As String
        folder = Path.Combine(folder, DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
        Directory.CreateDirectory(folder)
        Dim stem = FilePrefix & DateTime.Now.ToString("yyyyMMdd_HHmm", CultureInfo.InvariantCulture) & If(String.IsNullOrEmpty(suffix), "", "_" & suffix)
        Dim candidate = Path.Combine(folder, stem & ".sql")
        Dim n = 2
        While File.Exists(candidate)
            candidate = Path.Combine(folder, stem & "_" & n & ".sql")
            n += 1
        End While
        Return candidate
    End Function

    ''' <summary>The MySQL bin folder from settings (default C:\xampp\mysql\bin).</summary>
    Public Shared Function GetBinFolder() As String
        Dim v = AppSettings.GetString("mysql_bin_path").Trim()
        Return If(v.Length = 0, DefaultMySqlBinPath, v)
    End Function

    ''' <summary>Throws when <paramref name="folder"/> does not hold mysqldump.exe and mysql.exe.</summary>
    Public Shared Sub CheckBinFolder(folder As String)
        For Each tool In {"mysqldump.exe", "mysql.exe"}
            If String.IsNullOrWhiteSpace(folder) OrElse Not File.Exists(Path.Combine(folder, tool)) Then
                Throw New BusinessRuleException(tool & " was not found in """ & folder & """." & Environment.NewLine &
                                                "Set the MySQL bin folder in Admin → Settings (XAMPP: C:\xampp\mysql\bin).")
            End If
        Next
    End Sub

#End Region

#Region "Backup"

    ''' <summary>Dumps the whole database (tables, data, routines, triggers) to a new .sql file and returns it.</summary>
    Public Function CreateBackup() As BackupFile
        RequireAdmin()
        Dim file = Dump(Nothing)
        AuditLogger.Log(AppModule.Admin, "Backup Database", file.Name & " (" & file.SizeText & ") in " & Path.GetDirectoryName(file.FullPath))
        Return file
    End Function

    Private Function Dump(suffix As String) As BackupFile
        Dim bin = GetBinFolder()
        CheckBinFolder(bin)
        Dim cs As New MySqlConnectionStringBuilder(Db.ConnectionString)
        Dim target = NewBackupPath(GetBackupFolder(), suffix)
        Dim args = ConnectionArgs(cs) & " --single-transaction --routines --triggers --hex-blob --default-character-set=utf8mb4" &
                   " --result-file=" & Quote(target) & " " & Quote(cs.Database)
        Try
            Dim result = RunTool(Path.Combine(bin, "mysqldump.exe"), args, cs.Password, Nothing)
            If result.Item1 <> 0 Then
                Throw New BusinessRuleException("The backup failed (mysqldump exit code " & result.Item1 & ")." & ToolMessage(result.Item2))
            End If
        Catch
            TryDelete(target)
            Throw
        End Try
        Dim info As New FileInfo(target)
        If Not info.Exists OrElse info.Length = 0 Then
            TryDelete(target)
            Throw New BusinessRuleException("The backup failed: mysqldump wrote no data.")
        End If
        Return New BackupFile With {.FullPath = info.FullName, .Name = info.Name, .CreatedAt = info.LastWriteTime, .SizeBytes = info.Length}
    End Function

#End Region

#Region "Restore"

    ''' <summary>
    ''' Replaces the whole database with <paramref name="backupPath"/>. A safety backup of the current data is made first
    ''' (…_before_restore.sql) and returned. Afterwards every pooled connection is dropped and the settings are reloaded;
    ''' the caller must sign the user out, because the restored data may not have the same users.
    ''' </summary>
    Public Function RestoreBackup(backupPath As String) As BackupFile
        RequireAdmin()
        If String.IsNullOrWhiteSpace(backupPath) OrElse Not File.Exists(backupPath) Then
            Throw New BusinessRuleException("The backup file was not found.")
        End If
        CheckDumpFile(backupPath)
        Dim bin = GetBinFolder()
        CheckBinFolder(bin)

        Dim safety = Dump("before_restore")
        AuditLogger.Log(AppModule.Admin, "Backup Database", safety.Name & " (" & safety.SizeText & ", safety copy before a restore)")

        Dim cs As New MySqlConnectionStringBuilder(Db.ConnectionString)
        Dim args = ConnectionArgs(cs) & " --default-character-set=utf8mb4 --max-allowed-packet=64M " & Quote(cs.Database)
        Dim result = RunTool(Path.Combine(bin, "mysql.exe"), args, cs.Password, backupPath)
        MySqlConnection.ClearAllPools()
        If result.Item1 <> 0 Then
            Throw New BusinessRuleException("The restore failed (mysql exit code " & result.Item1 & "). " &
                                            "The database may be partly restored: restore " & safety.Name & " to undo." & ToolMessage(result.Item2))
        End If

        AppSettings.Reload()
        AuditLogger.Log(AppModule.Admin, "Restore Database", Path.GetFileName(backupPath) & " restored (safety copy: " & safety.Name & ")")
        Return safety
    End Function

    ''' <summary>Refuses files that are not a mysqldump / MariaDB dump of a database.</summary>
    Private Shared Sub CheckDumpFile(filePath As String)
        Dim head As New StringBuilder()
        Using reader As New StreamReader(filePath, Encoding.UTF8, True)
            For i = 1 To 5
                Dim line = reader.ReadLine()
                If line Is Nothing Then Exit For
                head.AppendLine(line)
            Next
        End Using
        Dim text = head.ToString()
        If text.IndexOf("dump", StringComparison.OrdinalIgnoreCase) < 0 OrElse
           (text.IndexOf("MySQL", StringComparison.OrdinalIgnoreCase) < 0 AndAlso text.IndexOf("MariaDB", StringComparison.OrdinalIgnoreCase) < 0) Then
            Throw New BusinessRuleException(Path.GetFileName(filePath) & " is not a MySQL backup made by mysqldump.")
        End If
    End Sub

#End Region

#Region "Running the tools"

    Private Shared Function ConnectionArgs(cs As MySqlConnectionStringBuilder) As String
        Dim host = If(String.IsNullOrWhiteSpace(cs.Server), "localhost", cs.Server.Split(","c)(0).Trim())
        Return "--host=" & Quote(host) & " --port=" & cs.Port.ToString(CultureInfo.InvariantCulture) &
               " --user=" & Quote(If(cs.UserID, "root"))
    End Function

    Private Shared Function Quote(value As String) As String
        Return """" & If(value, "").Replace("""", "\""") & """"
    End Function

    ''' <summary>Runs a tool hidden, optionally feeding a file to stdin. Returns the exit code and stderr.</summary>
    Private Shared Function RunTool(exe As String, args As String, password As String, stdinFile As String) As Tuple(Of Integer, String)
        Dim psi As New ProcessStartInfo(exe, args) With {
            .UseShellExecute = False,
            .CreateNoWindow = True,
            .RedirectStandardError = True,
            .RedirectStandardOutput = True,
            .RedirectStandardInput = stdinFile IsNot Nothing,
            .WorkingDirectory = Path.GetDirectoryName(exe)
        }
        psi.EnvironmentVariables("MYSQL_PWD") = If(password, "")

        Using proc = Process.Start(psi)
            Dim errTask = proc.StandardError.ReadToEndAsync()
            Dim outTask = proc.StandardOutput.ReadToEndAsync()
            If stdinFile IsNot Nothing Then
                Try
                    Using src = File.OpenRead(stdinFile)
                        src.CopyTo(proc.StandardInput.BaseStream)
                    End Using
                    proc.StandardInput.Close()
                Catch ex As IOException
                    ' mysql stopped reading (an SQL error): its exit code and stderr say why.
                    Trace.TraceWarning("Restore input stopped early: " & ex.Message)
                End Try
            End If
            If Not proc.WaitForExit(ToolTimeoutMs) Then
                Try
                    proc.Kill()
                Catch ex As InvalidOperationException
                End Try
                Throw New BusinessRuleException(Path.GetFileName(exe) & " did not finish within " & (ToolTimeoutMs \ 60000) & " minutes and was stopped.")
            End If
            proc.WaitForExit()
            Return Tuple.Create(proc.ExitCode, errTask.Result)
        End Using
    End Function

    Private Shared Function ToolMessage(stderr As String) As String
        Dim lines = If(stderr, "").Split({vbCrLf, vbLf}, StringSplitOptions.RemoveEmptyEntries).
            Where(Function(l) l.IndexOf("Using a password", StringComparison.OrdinalIgnoreCase) < 0).Take(5).ToList()
        Return If(lines.Count = 0, "", Environment.NewLine & Environment.NewLine & String.Join(Environment.NewLine, lines))
    End Function

    Private Shared Sub TryDelete(filePath As String)
        Try
            If File.Exists(filePath) Then File.Delete(filePath)
        Catch ex As IOException
        Catch ex As UnauthorizedAccessException
        End Try
    End Sub

#End Region

End Class
