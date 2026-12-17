Option Strict On
Option Explicit On

''' <summary>
''' Change-password dialog (borderless, 440 px wide): current, new and confirm fields.
''' Opened from the user menu, and right after login when a default password was used.
''' </summary>
Public Class frmChangePassword
    Inherits BorderlessWindow

    Private ReadOnly _auth As AuthService
    Private ReadOnly _txtCurrent As New ModernTextBox With {.Icon = Icons.Lock, .PlaceholderText = "Current password", .IsPassword = True, .MaxLength = 100}
    Private ReadOnly _txtNew As New ModernTextBox With {.Icon = Icons.Key, .PlaceholderText = "New password", .IsPassword = True, .MaxLength = 100}
    Private ReadOnly _txtConfirm As New ModernTextBox With {.Icon = Icons.Key, .PlaceholderText = "Type the new password again", .IsPassword = True, .MaxLength = 100}
    Private ReadOnly _lblError As New Label With {.AutoSize = False, .UseMnemonic = False}
    Private ReadOnly _btnSave As New Button With {.Text = "Save password"}
    Private ReadOnly _btnCancel As New Button With {.Text = "Cancel", .DialogResult = DialogResult.Cancel}
    Private _busy As Boolean

    ''' <summary>Set when the password was changed; shown by the caller after the dialog closes.</summary>
    Public Property SuccessMessage As String

    ''' <param name="required">True right after a login with a default password: the subtitle explains why.</param>
    Public Sub New(Optional required As Boolean = False, Optional auth As AuthService = Nothing)
        _auth = If(auth, New AuthService())
        Text = "Change password"
        Resizable = False
        ShowInTaskbar = False
        StartPosition = FormStartPosition.CenterParent
        BackColor = Theme.Card
        ClientSize = New Size(440, 492)
        Padding = New Padding(1)
        BuildLayout(required)
    End Sub

    Private Sub BuildLayout(required As Boolean)
        Dim x = 32
        Dim w = 440 - 64
        Dim title As New Label With {.Text = "Change password", .Font = Theme.FontSubheader, .ForeColor = Theme.Ink,
                                     .AutoSize = False, .Bounds = New Rectangle(x, 26, w, 30), .UseMnemonic = False}
        Dim subtitle As New Label With {
            .Text = If(required, "You signed in with a default password. Choose your own before you continue.",
                                 "Enter your current password, then the new one twice."),
            .Font = Theme.FontLabel, .ForeColor = Theme.Muted, .AutoSize = False, .Bounds = New Rectangle(x, 58, w, 36), .UseMnemonic = False}

        Dim y = 104
        For Each pair In {Tuple.Create("Current password", _txtCurrent), Tuple.Create("New password", _txtNew), Tuple.Create("Confirm new password", _txtConfirm)}
            Controls.Add(New Label With {.Text = pair.Item1, .Font = Theme.FontLabelSemibold, .ForeColor = Theme.TextSecondary,
                                         .AutoSize = False, .Bounds = New Rectangle(x, y, w, 18)})
            pair.Item2.Bounds = New Rectangle(x - 3, y + 19, w + 6, 50)
            Controls.Add(pair.Item2)
            y += 78
        Next

        Dim hint As New Label With {
            .Text = "At least " & AuthService.MinPasswordLength & " characters, different from the current and default passwords.",
            .Font = Theme.FontCaption, .ForeColor = Theme.Muted, .AutoSize = False, .Bounds = New Rectangle(x, y, w, 32)}
        _lblError.Font = Theme.FontLabel
        _lblError.ForeColor = Theme.Danger
        _lblError.Bounds = New Rectangle(x, y + 32, w, 36)

        _btnCancel.Bounds = New Rectangle(x + w - 260, 492 - 32 - 40, 100, 40)
        _btnSave.Bounds = New Rectangle(x + w - 150, 492 - 32 - 40, 150, 40)
        UiHelpers.StyleSecondaryButton(_btnCancel)
        UiHelpers.StyleAccentButton(_btnSave)
        AddHandler _btnSave.Click, AddressOf Save_Click

        Controls.AddRange(New Control() {title, subtitle, hint, _lblError, _btnCancel, _btnSave})
        AcceptButton = _btnSave
        CancelButton = _btnCancel
        MakeDraggable(title)
        MakeDraggable(Me)
        AddHandler _txtCurrent.TextChanged, Sub(s, e) _lblError.Text = ""
        AddHandler _txtNew.TextChanged, Sub(s, e) _lblError.Text = ""
        AddHandler _txtConfirm.TextChanged, Sub(s, e) _lblError.Text = ""
    End Sub

    Protected Overrides Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        _txtCurrent.Focus()
    End Sub

    ''' <summary>1 px frame, since the window has no border.</summary>
    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        MyBase.OnPaint(e)
        Using pen As New Pen(Theme.BorderStrong)
            e.Graphics.DrawRectangle(pen, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1)
        End Using
    End Sub

    Private Async Sub Save_Click(sender As Object, e As EventArgs)
        If _busy Then Return
        Dim problem = AuthService.ValidateNewPassword(_txtCurrent.Text, _txtNew.Text, _txtConfirm.Text)
        If problem IsNot Nothing Then
            _lblError.Text = problem
            Return
        End If

        SetBusy(True)
        Dim result As PasswordChangeResult = Nothing
        Dim failure As Exception = Nothing
        Try
            result = Await _auth.ChangePasswordAsync(_txtCurrent.Text, _txtNew.Text, _txtConfirm.Text)
        Catch ex As Exception
            failure = ex
        End Try
        If IsDisposed Then Return
        SetBusy(False)

        If failure IsNot Nothing Then
            UiHelpers.ShowError("The password was not changed.", failure)
            Return
        End If
        If Not result.Success Then
            _lblError.Text = result.Message
            Return
        End If
        ' Close first; the caller shows the success message once this dialog is gone,
        ' so "Done" never sits on top of a finished form.
        SuccessMessage = result.Message
        DialogResult = DialogResult.OK
        Close()
    End Sub

    Private Sub SetBusy(busy As Boolean)
        _busy = busy
        _btnSave.Enabled = Not busy
        _btnCancel.Enabled = Not busy
        _btnSave.Text = If(busy, "Saving…", "Save password")
        UseWaitCursor = busy
    End Sub

End Class
