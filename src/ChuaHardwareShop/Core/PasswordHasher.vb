Option Strict On
Option Explicit On

''' <summary>BCrypt wrapper for passwords and Admin PINs. Cost 11, the same as the seeded users.</summary>
Public NotInheritable Class PasswordHasher

    Public Const WorkFactor As Integer = 11

    Private Sub New()
    End Sub

    ''' <summary>Returns a new BCrypt hash (salt included) for <paramref name="plainText"/>.</summary>
    Public Shared Function Hash(plainText As String) As String
        If plainText Is Nothing Then Throw New ArgumentNullException(NameOf(plainText))
        Return BCrypt.Net.BCrypt.HashPassword(plainText, WorkFactor)
    End Function

    ''' <summary>True when <paramref name="plainText"/> matches <paramref name="storedHash"/>. A damaged hash never matches.</summary>
    Public Shared Function Verify(plainText As String, storedHash As String) As Boolean
        If plainText Is Nothing OrElse String.IsNullOrEmpty(storedHash) Then Return False
        Try
            Return BCrypt.Net.BCrypt.Verify(plainText, storedHash)
        Catch ex As BCrypt.Net.SaltParseException
            Return False
        Catch ex As ArgumentException
            Return False
        End Try
    End Function

End Class
