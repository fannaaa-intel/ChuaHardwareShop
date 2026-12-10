Option Strict On
Option Explicit On

''' <summary>
''' Sets a user's Admin PIN (pin = True) or resets their password: the value twice, hidden.
''' The rules live in <see cref="AdminService.SetAdminPin"/> and <see cref="AdminService.ResetPassword"/>.
''' </summary>
Public Class frmSetSecret
    Inherits DialogBase

    Private ReadOnly _service As AdminService
    Private ReadOnly _user As UserListItem
    Private ReadOnly _pin As Boolean
    Private ReadOnly _txtValue As ModernTextBox
    Private ReadOnly _txtConfirm As ModernTextBox

    Public Sub New(service As AdminService, user As UserListItem, pin As Boolean)
        MyBase.New(If(pin, If(user.HasAdminPin, "Change Admin PIN", "Set Admin PIN"), "Reset password"),
                   user.FullName & " · " & user.Username,
                   New Size(580, 318), If(pin, "Save PIN", "Reset password"))
        _service = service
        _user = user
        _pin = pin

        Dim maxLen = If(pin, AdminService.MaxPinLength, 72)
        _txtValue = NewTextBox(If(pin, AdminService.MinPinLength & "–" & AdminService.MaxPinLength & " digits",
                                       "At least " & AuthService.MinPasswordLength & " characters"), maxLen)
        _txtConfirm = NewTextBox("Type it again", maxLen)
        _txtValue.IsPassword = True
        _txtConfirm.IsPassword = True
        If pin Then
            AddHandler _txtValue.TextBox.KeyPress, AddressOf DigitsOnly
            AddHandler _txtConfirm.TextBox.KeyPress, AddressOf DigitsOnly
        End If

        Dim grid = AddFieldGrid(2, 1)
        AddField(grid, If(pin, "New PIN", "New password"), _txtValue, 0, 0)
        AddField(grid, If(pin, "Confirm PIN", "Confirm password"), _txtConfirm, 1, 0)
        AddNote(If(pin,
                   "The Admin PIN approves sale voids at the counter. Each Admin needs a different PIN, " &
                   "and it cannot be one digit repeated (1111).",
                   "Hand the new password to " & user.FullName & " in person, and ask them to change it after signing in " &
                   "(their name in the top bar → Change password)."), 56)
    End Sub

    Private Shared Sub DigitsOnly(sender As Object, e As KeyPressEventArgs)
        If Not Char.IsControl(e.KeyChar) AndAlso Not Char.IsDigit(e.KeyChar) Then e.Handled = True
    End Sub

    Protected Overrides Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        _txtValue.Focus()
    End Sub

    Protected Overrides Function PrepareSave() As Action
        Dim value = _txtValue.Text
        Dim confirm = _txtConfirm.Text
        If value.Length = 0 Then
            ErrorText = If(_pin, "Enter the PIN.", "Enter the new password.")
            _txtValue.Focus()
            Return Nothing
        End If
        If value <> confirm Then
            ErrorText = If(_pin, "The PINs do not match.", "The passwords do not match.")
            _txtConfirm.Focus()
            Return Nothing
        End If
        Dim id = _user.UserId
        If _pin Then Return Sub() _service.SetAdminPin(id, value, confirm)
        Return Sub() _service.ResetPassword(id, value, confirm)
    End Function

End Class
