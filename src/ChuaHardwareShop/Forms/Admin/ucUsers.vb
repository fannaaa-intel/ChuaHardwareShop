Option Strict On
Option Explicit On

''' <summary>
''' User management (Plan.md 8.1): add and edit users, activate / deactivate them, reset passwords and set the Admin PIN.
''' The rules (not yourself, always one active Admin, unique PINs) live in <see cref="AdminService"/>; the buttons only
''' follow them so the obvious cases are disabled up front.
''' </summary>
Public Class ucUsers
    Inherits ListPageBase

    Private ReadOnly _service As New AdminService()
    Private ReadOnly _search As ModernTextBox
    Private ReadOnly _scope As ModernComboBox
    Private ReadOnly _btnPin As Button
    Private ReadOnly _btnPassword As Button
    Private ReadOnly _btnActive As Button
    Private ReadOnly _btnEdit As Button
    Private ReadOnly _pinMenu As New ContextMenuStrip With {.ShowImageMargin = False, .Font = Theme.FontBody, .BackColor = Theme.Card}
    Private _selectId As Integer

    Public Sub New()
        _search = AddSearch("Search name or username", 260)
        _scope = AddFilter(150, "Active users", "All users")

        _btnPin = AddButton("Set Admin PIN", False, AddressOf PinClicked)
        _btnPassword = AddButton("Reset password", False, Sub() SetSecret(False))
        _btnActive = AddButton("Deactivate", False, AddressOf ToggleActive)
        _btnEdit = AddButton("Edit", False, Sub() EditUser(SelectedItem(Of UserListItem)()))
        AddButton("Add user", True, Sub() EditUser(Nothing))
        _btnActive.Width = Math.Max(_btnActive.Width, TextRenderer.MeasureText("Deactivate", Theme.FontBodySemibold).Width + 36)

        _pinMenu.Items.Add("Change PIN", Nothing, Sub(s, e) SetSecret(True))
        _pinMenu.Items.Add(New ToolStripSeparator())
        _pinMenu.Items.Add("Clear PIN", Nothing, Sub(s, e) ClearPin())

        Card.Title = "Users"
        Card.EmptyMessage = "No users match."
        Card.BadgeColumn = "StatusText"
        Dim g = Card.Grid
        UiHelpers.AddColumn(g, "FullName", "Name", 190)
        UiHelpers.AddColumn(g, "Username", "Username", 120)
        UiHelpers.AddColumn(g, "RoleName", "Role", 140)
        UiHelpers.AddColumn(g, "StatusText", "Status", 90)
        UiHelpers.AddColumn(g, "PinText", "Admin PIN", 90)
        UiHelpers.AddColumn(g, "LastLoginText", "Last sign-in", 150)
        MuteMissingPin()
        Card.Preview.Icon = Icons.People
        Card.Preview.Actions.Add(New PreviewAction("Edit user", Sub(o) EditUser(DirectCast(o, UserListItem)), primary:=True,
                                                   isAvailable:=Function(o) Not ReadOnlyMode))
    End Sub

    ''' <summary>"Not set" in the PIN column shows in amber: that Admin cannot approve voids yet.</summary>
    Private Sub MuteMissingPin()
        AddHandler Card.Grid.CellFormatting,
            Sub(s, e)
                If e.RowIndex < 0 OrElse e.ColumnIndex < 0 Then Return
                If Card.Grid.Columns(e.ColumnIndex).Name <> "PinText" Then Return
                If String.Equals(Convert.ToString(e.Value, Globalization.CultureInfo.InvariantCulture), "Not set", StringComparison.Ordinal) Then
                    e.CellStyle.ForeColor = Theme.Warning
                    e.CellStyle.SelectionForeColor = Theme.Warning
                End If
            End Sub
    End Sub

    Protected Overrides Function BeginLoad() As Func(Of Action)
        Dim search = _search.Text.Trim()
        Dim includeInactive = _scope.SelectedIndex = 1
        Dim current = SelectedItem(Of UserListItem)()
        Dim keep = If(_selectId <> 0, _selectId, If(current Is Nothing, 0, current.UserId))
        _selectId = 0
        Return Function()
                   Dim list = _service.GetUsers(search, includeInactive)
                   Return Sub()
                              Card.SetList(list)
                              Dim admins = list.Where(Function(u) u.Role = UserRole.Admin AndAlso u.IsActive).ToList()
                              Dim noPin = admins.Where(Function(u) Not u.HasAdminPin).Count()
                              Card.Subtitle = list.Count & If(list.Count = 1, " user", " users") &
                                              If(includeInactive, "", " (active)") &
                                              " · " & admins.Count & If(admins.Count = 1, " active Admin", " active Admins") &
                                              If(noPin > 0, " · " & noPin & " without an Admin PIN", "")
                              If keep <> 0 Then SelectWhere(Of UserListItem)(Function(u) u.UserId = keep)
                          End Sub
               End Function
    End Function

    Protected Overrides Sub OnSelectionChanged()
        Dim u = SelectedItem(Of UserListItem)()
        Dim has = u IsNot Nothing
        _btnEdit.Enabled = has
        _btnPassword.Enabled = has
        _btnPin.Enabled = has AndAlso u.Role = UserRole.Admin
        _btnPin.Text = If(has AndAlso u.HasAdminPin, "Admin PIN ▾", "Set Admin PIN")
        _btnActive.Text = If(has AndAlso Not u.IsActive, "Activate", "Deactivate")
        _btnActive.Enabled = has AndAlso Not u.IsSelf
    End Sub

    Private Sub EditUser(user As UserListItem)
        Using dlg As New frmUserEdit(_service, user)
            If dlg.ShowDialog(OwnerWindow) <> DialogResult.OK Then Return
            _selectId = dlg.SavedId
        End Using
        If user Is Nothing Then
            ' Show the new user even when it was added as inactive or does not match the search.
            WithoutReload(Sub() _scope.SelectedIndex = 1)
            _search.Text = ""
        End If
        ReloadData(quiet:=True)
    End Sub

    Private Sub PinClicked()
        Dim u = SelectedItem(Of UserListItem)()
        If u Is Nothing Then Return
        If u.HasAdminPin Then
            _pinMenu.Show(_btnPin, New Point(0, _btnPin.Height + 2))
        Else
            SetSecret(True)
        End If
    End Sub

    Private Sub SetSecret(pin As Boolean)
        Dim u = SelectedItem(Of UserListItem)()
        If u Is Nothing Then Return
        Using dlg As New frmSetSecret(_service, u, pin)
            If dlg.ShowDialog(OwnerWindow) <> DialogResult.OK Then Return
        End Using
        UiHelpers.ShowSuccess(If(pin, u.FullName & "'s Admin PIN was saved.",
                                      u.FullName & "'s password was changed. Hand it over in person."))
        _selectId = u.UserId
        ReloadData(quiet:=True)
    End Sub

    Private Async Sub ClearPin()
        Dim u = SelectedItem(Of UserListItem)()
        If u Is Nothing Then Return
        If Not UiHelpers.Confirm("Remove " & u.FullName & "'s Admin PIN? They cannot approve sale voids until a new PIN is set.") Then Return
        _selectId = u.UserId
        Await RunWriteAsync(Sub() _service.ClearAdminPin(u.UserId), "The PIN was not removed.",
                            Function() u.FullName & "'s Admin PIN was removed.")
    End Sub

    Private Async Sub ToggleActive()
        Dim u = SelectedItem(Of UserListItem)()
        If u Is Nothing OrElse u.IsSelf Then Return
        Dim activate = Not u.IsActive
        If Not activate AndAlso
           Not UiHelpers.Confirm("Deactivate " & u.FullName & " (" & u.Username & ")? They will not be able to sign in. " &
                                 "Their sales and other records stay.") Then Return
        _selectId = u.UserId
        If Not activate AndAlso _scope.SelectedIndex = 0 Then _selectId = 0     ' the row leaves the "Active users" list
        Await RunWriteAsync(Sub() _service.SetUserActive(u.UserId, activate),
                            If(activate, "The user was not activated.", "The user was not deactivated."),
                            Function() u.FullName & If(activate, " can sign in again.", " was deactivated."))
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then _pinMenu.Dispose()
        MyBase.Dispose(disposing)
    End Sub

End Class
