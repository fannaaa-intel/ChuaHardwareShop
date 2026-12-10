Option Strict On
Option Explicit On

''' <summary>What saving a product does to its photo.</summary>
Public Enum PhotoAction
    ''' <summary>Leave the stored photo as it is.</summary>
    Keep
    ''' <summary>Store <see cref="PhotoChange.Bytes"/> (a JPEG made by <see cref="ProductImages"/>).</summary>
    Replace
    ''' <summary>Delete the stored photo.</summary>
    Remove
End Enum

''' <summary>The photo part of a product save.</summary>
Public NotInheritable Class PhotoChange

    Public Shared ReadOnly Unchanged As New PhotoChange(PhotoAction.Keep, Nothing)

    Public Sub New(action As PhotoAction, bytes As Byte())
        Me.Action = action
        Me.Bytes = bytes
    End Sub

    Public ReadOnly Property Action As PhotoAction
    Public ReadOnly Property Bytes As Byte()

    Public Shared Function ReplaceWith(jpeg As Byte()) As PhotoChange
        Return New PhotoChange(PhotoAction.Replace, jpeg)
    End Function

    Public Shared Function RemovePhoto() As PhotoChange
        Return New PhotoChange(PhotoAction.Remove, Nothing)
    End Function

End Class
