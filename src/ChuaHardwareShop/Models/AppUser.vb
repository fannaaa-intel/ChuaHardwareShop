Option Strict On
Option Explicit On

''' <summary>A row of the users table, without the password or PIN hashes.</summary>
Public Class AppUser

    Public Property UserId As Integer
    Public Property Username As String = ""
    Public Property FullName As String = ""
    Public Property Role As UserRole
    Public Property IsActive As Boolean = True
    Public Property LastLogin As DateTime?
    Public Property CreatedAt As DateTime

    ''' <summary>"Inventory Clerk", "Procurement Officer", ...</summary>
    Public ReadOnly Property RoleName As String
        Get
            Return RoleDisplayName(Role)
        End Get
    End Property

    ''' <summary>First word of the full name, for "Good morning, Maria".</summary>
    Public ReadOnly Property FirstName As String
        Get
            Dim parts = NameParts()
            Return If(parts.Length > 0, parts(0), Username)
        End Get
    End Property

    ''' <summary>Up to two letters for the avatar: "Maria Santos" -> "MS".</summary>
    Public ReadOnly Property Initials As String
        Get
            Dim parts = NameParts()
            If parts.Length = 0 Then
                Return If(String.IsNullOrEmpty(Username), "?", Username.Substring(0, 1).ToUpperInvariant())
            End If
            If parts.Length = 1 Then Return parts(0).Substring(0, 1).ToUpperInvariant()
            Return (parts(0).Substring(0, 1) & parts(parts.Length - 1).Substring(0, 1)).ToUpperInvariant()
        End Get
    End Property

    Private Function NameParts() As String()
        Return If(FullName, "").Split(New Char() {" "c}, StringSplitOptions.RemoveEmptyEntries)
    End Function

End Class
