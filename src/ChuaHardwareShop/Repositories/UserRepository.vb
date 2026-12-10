Option Strict On
Option Explicit On

Imports System.Globalization
Imports MySqlConnector

''' <summary>A user plus the password hash, for login checks only. Never passed to forms.</summary>
Public NotInheritable Class UserCredential
    Public Sub New(user As AppUser, passwordHash As String)
        Me.User = user
        Me.PasswordHash = passwordHash
    End Sub

    Public ReadOnly Property User As AppUser
    Public ReadOnly Property PasswordHash As String
End Class

''' <summary>SQL for the users table.</summary>
Public Class UserRepository

    Private Const SelectColumns As String =
        "SELECT user_id, username, password_hash, full_name, role, is_active, last_login, created_at FROM users "

    ''' <summary>The user with this username (case-insensitive), or <c>Nothing</c>.</summary>
    Public Function GetByUsername(username As String) As UserCredential
        Dim table = Db.ExecuteDataTable(SelectColumns & "WHERE username = @username LIMIT 1;",
                                        Db.P("@username", username))
        Return If(table.Rows.Count = 0, Nothing, Map(table.Rows(0)))
    End Function

    ''' <summary>The user with this id, or <c>Nothing</c>.</summary>
    Public Function GetById(userId As Integer) As UserCredential
        Dim table = Db.ExecuteDataTable(SelectColumns & "WHERE user_id = @id LIMIT 1;", Db.P("@id", userId))
        Return If(table.Rows.Count = 0, Nothing, Map(table.Rows(0)))
    End Function

    Public Sub UpdateLastLogin(userId As Integer, cn As MySqlConnection, tx As MySqlTransaction)
        Db.ExecuteNonQuery(cn, tx, "UPDATE users SET last_login = NOW() WHERE user_id = @id;", Db.P("@id", userId))
    End Sub

    Public Sub UpdatePasswordHash(userId As Integer, passwordHash As String, cn As MySqlConnection, tx As MySqlTransaction)
        Db.ExecuteNonQuery(cn, tx, "UPDATE users SET password_hash = @hash WHERE user_id = @id;",
                           Db.P("@hash", passwordHash), Db.P("@id", userId))
    End Sub

#Region "User management (Admin > Users)"

    ''' <summary>Users for the Users page: active first, then by name. <paramref name="search"/> matches username and name.</summary>
    Public Function GetList(search As String, includeInactive As Boolean) As List(Of UserListItem)
        Dim t = Db.ExecuteDataTable(
            "SELECT user_id, username, full_name, role, is_active, last_login, created_at, " &
            "       (admin_pin_hash IS NOT NULL AND admin_pin_hash <> '') AS has_pin " &
            "FROM users WHERE (@all = 1 OR is_active = 1) " &
            "  AND (@search IS NULL OR username LIKE @like OR full_name LIKE @like) " &
            "ORDER BY is_active DESC, full_name, username;",
            Db.P("@all", If(includeInactive, 1, 0)), Db.P("@search", NullIfBlank(search)), Db.P("@like", LikePattern(search)))
        Return t.Rows.Cast(Of DataRow)().Select(
            Function(r) New UserListItem With {
                .UserId = r.Int("user_id"), .Username = r.Text("username"), .FullName = r.Text("full_name"),
                .Role = ParseRole(r.Text("role")), .IsActive = r.Bool("is_active"),
                .LastLogin = If(r.IsNull("last_login"), CType(Nothing, DateTime?), r.Dt("last_login")),
                .CreatedAt = r.Dt("created_at"), .HasAdminPin = r.Bool("has_pin")
            }).ToList()
    End Function

    ''' <summary>Locks one user row and returns it (with hashes), or Nothing.</summary>
    Public Function LockById(cn As MySqlConnection, tx As MySqlTransaction, userId As Integer) As UserCredential
        Dim t = Db.ExecuteDataTable(cn, tx, SelectColumns & "WHERE user_id = @id FOR UPDATE;", Db.P("@id", userId))
        Return If(t.Rows.Count = 0, Nothing, Map(t.Rows(0)))
    End Function

    ''' <summary>
    ''' Active Admins other than <paramref name="exceptUserId"/>. Locks every Admin row, so two Admins deactivating each
    ''' other at the same moment cannot both succeed and leave the shop with no Admin.
    ''' </summary>
    Public Function CountOtherActiveAdmins(cn As MySqlConnection, tx As MySqlTransaction, exceptUserId As Integer) As Integer
        Dim t = Db.ExecuteDataTable(cn, tx, "SELECT user_id, is_active FROM users WHERE role = 'Admin' FOR UPDATE;")
        Return t.Rows.Cast(Of DataRow)().Count(Function(r) r.Int("user_id") <> exceptUserId AndAlso r.Bool("is_active"))
    End Function

    Public Function UsernameExists(cn As MySqlConnection, tx As MySqlTransaction, username As String, exceptUserId As Integer) As Boolean
        Return Db.ExecuteScalar(cn, tx, "SELECT 1 FROM users WHERE username = @u AND user_id <> @id LIMIT 1;",
                                Db.P("@u", username), Db.P("@id", exceptUserId)) IsNot Nothing
    End Function

    Public Function Insert(cn As MySqlConnection, tx As MySqlTransaction, username As String, passwordHash As String, fullName As String,
                           role As UserRole, isActive As Boolean) As Integer
        Db.ExecuteNonQuery(cn, tx,
            "INSERT INTO users (username, password_hash, full_name, role, is_active) VALUES (@u, @h, @n, @r, @a);",
            Db.P("@u", username), Db.P("@h", passwordHash), Db.P("@n", fullName), Db.P("@r", role.ToString()), Db.P("@a", If(isActive, 1, 0)))
        Return CInt(Db.LastInsertId(cn, tx))
    End Function

    ''' <summary>Saves name, username, role and active flag. A user who is no longer an Admin loses the Admin PIN.</summary>
    Public Sub Update(cn As MySqlConnection, tx As MySqlTransaction, userId As Integer, username As String, fullName As String,
                      role As UserRole, isActive As Boolean)
        Db.ExecuteNonQuery(cn, tx,
            "UPDATE users SET username = @u, full_name = @n, role = @r, is_active = @a, " &
            "       admin_pin_hash = CASE WHEN @r = 'Admin' THEN admin_pin_hash ELSE NULL END WHERE user_id = @id;",
            Db.P("@u", username), Db.P("@n", fullName), Db.P("@r", role.ToString()), Db.P("@a", If(isActive, 1, 0)), Db.P("@id", userId))
    End Sub

    Public Sub SetActive(cn As MySqlConnection, tx As MySqlTransaction, userId As Integer, isActive As Boolean)
        Db.ExecuteNonQuery(cn, tx, "UPDATE users SET is_active = @a WHERE user_id = @id;", Db.P("@a", If(isActive, 1, 0)), Db.P("@id", userId))
    End Sub

    ''' <summary>Sets (or with Nothing clears) the Admin PIN hash.</summary>
    Public Sub SetPinHash(cn As MySqlConnection, tx As MySqlTransaction, userId As Integer, pinHash As String)
        Db.ExecuteNonQuery(cn, tx, "UPDATE users SET admin_pin_hash = @h WHERE user_id = @id;", Db.P("@h", pinHash), Db.P("@id", userId))
    End Sub

    ''' <summary>user_id and PIN hash of every Admin that has a PIN (to keep PINs unique).</summary>
    Public Function GetAdminPinHashes(cn As MySqlConnection, tx As MySqlTransaction) As List(Of KeyValuePair(Of Integer, String))
        Dim t = Db.ExecuteDataTable(cn, tx, "SELECT user_id, admin_pin_hash FROM users WHERE role = 'Admin' AND admin_pin_hash IS NOT NULL AND admin_pin_hash <> '';")
        Return t.Rows.Cast(Of DataRow)().Select(Function(r) New KeyValuePair(Of Integer, String)(r.Int("user_id"), r.Text("admin_pin_hash"))).ToList()
    End Function

#End Region

    Private Shared Function Map(row As DataRow) As UserCredential
        Dim user As New AppUser With {
            .UserId = Convert.ToInt32(row("user_id"), CultureInfo.InvariantCulture),
            .Username = Convert.ToString(row("username"), CultureInfo.InvariantCulture),
            .FullName = Convert.ToString(row("full_name"), CultureInfo.InvariantCulture),
            .Role = ParseRole(Convert.ToString(row("role"), CultureInfo.InvariantCulture)),
            .IsActive = Convert.ToBoolean(row("is_active"), CultureInfo.InvariantCulture),
            .LastLogin = If(row.IsNull("last_login"), CType(Nothing, DateTime?),
                            Convert.ToDateTime(row("last_login"), CultureInfo.InvariantCulture)),
            .CreatedAt = Convert.ToDateTime(row("created_at"), CultureInfo.InvariantCulture)
        }
        Return New UserCredential(user, Convert.ToString(row("password_hash"), CultureInfo.InvariantCulture))
    End Function

End Class
