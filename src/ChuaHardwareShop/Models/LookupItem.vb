Option Strict On
Option Explicit On

''' <summary>An id + name pair for combo boxes (categories, suppliers, parent products ...).</summary>
Public Class LookupItem

    Public Sub New(id As Integer, name As String)
        Me.Id = id
        Me.Name = If(name, "")
    End Sub

    Public ReadOnly Property Id As Integer
    Public ReadOnly Property Name As String

    Public Overrides Function ToString() As String
        Return Name
    End Function

End Class
