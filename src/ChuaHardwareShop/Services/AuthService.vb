Option Strict On
Option Explicit On

''' <summary>The outcome of a login attempt.</summary>
Public NotInheritable Class LoginResult
    Public Property Success As Boolean
    Public Property Message As String = ""
    Public Property User As AppUser

    ''' <summary>Set when sign-in is locked: the time (UTC) it opens again.</summary>
    Public Property LockedUntilUtc As DateTime?

    ''' <summary>True when the user signed in with one of the seeded default passwords.</summary>
    Public Property UsesDefaultPassword As Boolean
End Class

''' <summary>The outcome of a password change.</summary>
Public NotInheritable Class PasswordChangeResult
    Public Property Success As Boolean
    Public Property Message As String = ""
End Class

''' <summary>
''' Login, logout and password changes.
''' After <see cref="MaxFailedAttempts"/> wrong passwords for the same username, sign-in for that
''' username is locked for <see cref="LockDuration"/>. Every attempt is written to the audit log.
''' </summary>
Public Class AuthService

    Public Const MaxFailedAttempts As Integer = 5
    Public Shared ReadOnly LockDuration As TimeSpan = TimeSpan.FromMinutes(1)
    Public Const MinPasswordLength As Integer = 6

    ' The seed's passwords (02_seed.sql). Signing in with one of them prompts a change.
    Private Shared ReadOnly DefaultPasswords As String() = {"admin123", "pass123"}

    ' A valid BCrypt hash used to spend the same time on unknown usernames (no timing hint).
    Private Shared ReadOnly DummyHash As String = PasswordHasher.Hash("not-a-real-password")

    Private NotInheritable Class FailureInfo
        Public Count As Integer
        Public LockedUntilUtc As DateTime
    End Class

    Private Shared ReadOnly FailuresLock As New Object()
    Private Shared ReadOnly Failures As New Dictionary(Of String, FailureInfo)(StringComparer.OrdinalIgnoreCase)

    Private ReadOnly _users As UserRepository

    Public Sub New()
        Me.New(New UserRepository())
    End Sub

    Public Sub New(users As UserRepository)
        If users Is Nothing Then Throw New ArgumentNullException(NameOf(users))
        _users = users
    End Sub

#Region "Login / logout"

    ''' <summary>Runs <see cref="Login"/> on a worker thread (BCrypt is slow on purpose).</summary>
    Public Function LoginAsync(username As String, password As String) As Task(Of LoginResult)
        Return Task.Run(Function() Login(username, password))
    End Function

    ''' <summary>
    ''' Checks the username and password. On success: updates last_login, writes the audit row
    ''' (one transaction) and starts the <see cref="Session"/>.
    ''' </summary>
    Public Function Login(username As String, password As String) As LoginResult
        Dim name = If(username, "").Trim()
        If name.Length = 0 OrElse String.IsNullOrEmpty(password) Then
            Return Fail("Enter your username and password.")
        End If

        Dim remaining = GetLockRemaining(name)
        If remaining > TimeSpan.Zero Then
            Return Fail(LockMessage(remaining), DateTime.UtcNow.Add(remaining))
        End If

        Dim credential = _users.GetByUsername(name)
        Dim passwordOk As Boolean
        If credential Is Nothing Then
            PasswordHasher.Verify(password, DummyHash)
            passwordOk = False
        Else
            passwordOk = PasswordHasher.Verify(password, credential.PasswordHash)
        End If

        If Not passwordOk Then Return RegisterFailure(name, credential)

        Dim user = credential.User
        If Not user.IsActive Then
            AuditLogger.LogAs(user.UserId, AuditModule.System, "Login Blocked",
                              user.Username & " tried to sign in, but the account is deactivated")
            Return Fail("This account is deactivated. Ask the Admin to turn it back on.")
        End If

        ClearFailures(name)
        Db.RunInTransaction(
            Sub(cn, tx)
                _users.UpdateLastLogin(user.UserId, cn, tx)
                AuditLogger.LogAs(user.UserId, AuditModule.System, "Login", user.Username & " signed in", tx)
            End Sub)
        Session.Start(user)

        Return New LoginResult With {
            .Success = True,
            .User = user,
            .Message = "Welcome, " & user.FirstName & ".",
            .UsesDefaultPassword = DefaultPasswords.Contains(password)
        }
    End Function

    ''' <summary>Ends the session and writes the audit row.</summary>
    Public Sub Logout(Optional reason As String = Nothing)
        If Not Session.IsLoggedIn Then Return
        Dim user = Session.CurrentUser
        Dim details = user.Username & " signed out" & If(String.IsNullOrEmpty(reason), "", " (" & reason & ")")
        AuditLogger.LogAs(user.UserId, AuditModule.System, "Logout", details)
        Session.Clear()
    End Sub

    ''' <summary>How long sign-in stays locked for this username (zero when it is not locked).</summary>
    Public Shared Function GetLockRemaining(username As String) As TimeSpan
        Dim key = If(username, "").Trim()
        SyncLock FailuresLock
            Dim info As FailureInfo = Nothing
            If Not Failures.TryGetValue(key, info) Then Return TimeSpan.Zero
            Dim left = info.LockedUntilUtc - DateTime.UtcNow
            Return If(left > TimeSpan.Zero, left, TimeSpan.Zero)
        End SyncLock
    End Function

    ''' <summary>"Too many failed tries. Try again in 45 seconds."</summary>
    Public Shared Function LockMessage(remaining As TimeSpan) As String
        Dim seconds = CInt(Math.Ceiling(remaining.TotalSeconds))
        Return "Too many failed tries. Try again in " & seconds & If(seconds = 1, " second.", " seconds.")
    End Function

    Private Function RegisterFailure(name As String, credential As UserCredential) As LoginResult
        Dim count As Integer
        Dim locked As Boolean
        Dim lockedUntil As DateTime
        SyncLock FailuresLock
            Dim info As FailureInfo = Nothing
            If Not Failures.TryGetValue(name, info) Then
                info = New FailureInfo()
                Failures(name) = info
            End If
            info.Count += 1
            count = info.Count
            If info.Count >= MaxFailedAttempts Then
                info.Count = 0
                info.LockedUntilUtc = DateTime.UtcNow.Add(LockDuration)
                locked = True
                lockedUntil = info.LockedUntilUtc
            End If
        End SyncLock

        Dim userId As Integer? = If(credential Is Nothing, CType(Nothing, Integer?), credential.User.UserId)
        Dim shownName = If(name.Length > 50, name.Substring(0, 50), name)
        AuditLogger.LogAs(userId, AuditModule.System, "Login Failed",
                          "Wrong username or password for """ & shownName & """ (try " &
                          If(locked, MaxFailedAttempts, count) & " of " & MaxFailedAttempts & ")")

        If locked Then
            AuditLogger.LogAs(userId, AuditModule.System, "Login Locked",
                              "Sign-in for """ & shownName & """ locked for " & CInt(LockDuration.TotalSeconds) & " seconds")
            Return Fail(LockMessage(LockDuration), lockedUntil)
        End If

        Dim left = MaxFailedAttempts - count
        Return Fail("Wrong username or password. " & left & If(left = 1, " try", " tries") & " left before sign-in is locked.")
    End Function

    Private Shared Sub ClearFailures(name As String)
        SyncLock FailuresLock
            Failures.Remove(name)
        End SyncLock
    End Sub

    Private Shared Function Fail(message As String, Optional lockedUntilUtc As DateTime? = Nothing) As LoginResult
        Return New LoginResult With {.Success = False, .Message = message, .LockedUntilUtc = lockedUntilUtc}
    End Function

#End Region

#Region "Password change"

    ''' <summary>Returns an error message, or <c>Nothing</c> when the new password is acceptable.</summary>
    Public Shared Function ValidateNewPassword(currentPassword As String, newPassword As String, confirmPassword As String) As String
        If String.IsNullOrEmpty(currentPassword) Then Return "Enter your current password."
        If String.IsNullOrEmpty(newPassword) Then Return "Enter a new password."
        If newPassword.Length < MinPasswordLength Then Return "The new password needs at least " & MinPasswordLength & " characters."
        If newPassword.Trim().Length <> newPassword.Length Then Return "The new password cannot start or end with a space."
        If newPassword <> confirmPassword Then Return "The new passwords do not match."
        If newPassword = currentPassword Then Return "The new password must be different from the current one."
        If DefaultPasswords.Contains(newPassword) Then Return "Choose a password other than the default ones."
        Return Nothing
    End Function

    Public Function ChangePasswordAsync(currentPassword As String, newPassword As String, confirmPassword As String) As Task(Of PasswordChangeResult)
        Return Task.Run(Function() ChangePassword(currentPassword, newPassword, confirmPassword))
    End Function

    ''' <summary>Changes the signed-in user's password after checking the current one.</summary>
    Public Function ChangePassword(currentPassword As String, newPassword As String, confirmPassword As String) As PasswordChangeResult
        If Not Session.IsLoggedIn Then Throw New InvalidOperationException("Nobody is signed in.")

        Dim problem = ValidateNewPassword(currentPassword, newPassword, confirmPassword)
        If problem IsNot Nothing Then Return New PasswordChangeResult With {.Message = problem}

        Dim userId = Session.UserId
        Dim credential = _users.GetById(userId)
        If credential Is Nothing OrElse Not PasswordHasher.Verify(currentPassword, credential.PasswordHash) Then
            AuditLogger.LogAs(userId, AuditModule.System, "Change Password Failed", "Current password was wrong")
            Return New PasswordChangeResult With {.Message = "Your current password is not correct."}
        End If

        Dim newHash = PasswordHasher.Hash(newPassword)
        Db.RunInTransaction(
            Sub(cn, tx)
                _users.UpdatePasswordHash(userId, newHash, cn, tx)
                AuditLogger.LogAs(userId, AuditModule.System, "Change Password", credential.User.Username & " changed their password", tx)
            End Sub)
        Return New PasswordChangeResult With {.Success = True, .Message = "Your password has been changed."}
    End Function

#End Region

End Class
