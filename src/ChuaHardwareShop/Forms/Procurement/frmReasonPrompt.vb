Option Strict On
Option Explicit On

''' <summary>Asks for a required reason (reject a PR, cancel a PO) and runs the action with it.</summary>
Public Class frmReasonPrompt
    Inherits DialogBase

    Private ReadOnly _txtReason As ModernTextBox
    Private ReadOnly _action As Action(Of String)

    ''' <param name="action">Runs on a worker thread with the reason; a BusinessRuleException keeps the dialog open.</param>
    Public Sub New(title As String, subtitle As String, buttonText As String, placeholder As String, note As String, action As Action(Of String))
        MyBase.New(title, subtitle, New Size(560, 330), buttonText)
        _action = action
        EnterKey = DialogEnterKey.Save
        _txtReason = NewTextBox(placeholder, 200)
        Dim grid = AddFieldGrid(1, 1)
        AddField(grid, "Reason", _txtReason, 0, 0)
        If Not String.IsNullOrEmpty(note) Then AddNote(note, 48)
    End Sub

    Protected Overrides Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        _txtReason.Focus()
    End Sub

    Protected Overrides Function PrepareSave() As Action
        Dim reason = _txtReason.Text.Trim()
        If reason.Length = 0 Then
            ErrorText = "Enter the reason."
            _txtReason.Focus()
            Return Nothing
        End If
        Return Sub() _action(reason)
    End Function

End Class
