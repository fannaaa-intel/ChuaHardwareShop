Option Strict On
Option Explicit On

''' <summary>A row of the categories table, plus how many active products use it.</summary>
Public Class Category

    Public Property CategoryId As Integer
    Public Property Name As String = ""
    Public Property IsActive As Boolean = True

    ''' <summary>Active products in this category (read-only, from the list query).</summary>
    Public Property ProductCount As Integer

    Public ReadOnly Property StatusText As String
        Get
            Return If(IsActive, "Active", "Inactive")
        End Get
    End Property

    Public Overrides Function ToString() As String
        Return Name
    End Function

End Class
