Option Strict On
Option Explicit On

''' <summary>Add or edit a user: name, username, role and status; a new user also gets a first password.</summary>
Public Class frmUserEdit
    Inherits DialogBase

    Private Shared ReadOnly Roles As UserRole() = {UserRole.Cashier, UserRole.InventoryClerk, UserRole.ProcurementOfficer, UserRole.Admin}
    Private Shared ReadOnly Statuses As String() = {"Active", "Inactive"}

    Private ReadOnly _service As AdminService
    Private ReadOnly _user As UserListItem
    Private ReadOnly _txtName As ModernTextBox = NewTextBox("e.g. Maria Santos", 100)
    Private ReadOnly _txtUsername As ModernTextBox = NewTextBox("e.g. cashier2", 50)
    Private ReadOnly _cboRole As New ModernComboBox()
    Private ReadOnly _cboStatus As New ModernComboBox()
    Private ReadOnly _txtPassword As ModernTextBox = NewTextBox("At least " & AuthService.MinPasswordLength & " characters", 72)
    Private ReadOnly _txtConfirm As ModernTextBox = NewTextBox("Type it again", 72)

    ''' <summary>The saved user's id (valid after DialogResult.OK).</summary>
    Public Property SavedId As Integer

    ''' <param name="user">Nothing = a new user.</param>
    Public Sub New(service As AdminService, user As UserListItem)
        MyBase.New(If(user Is Nothing, "Add user", "Edit user"),
                   If(user Is Nothing, "The role decides which modules the user can open.", user.FullName & " · " & user.Username),
                   New Size(620, If(user Is Nothing, 440, 370)), If(user Is Nothing, "Add user", "Save"))
        _service = service
        _user = user

        _cboRole.SetItems(Roles.Select(Function(r) RoleDisplayName(r)).ToList(), 0)
        _cboStatus.SetItems(Statuses, 0)
        Dim grid = AddFieldGrid(2, If(user Is Nothing, 3, 2))
        AddField(grid, "Full name", _txtName, 0, 0)
        AddField(grid, "Username", _txtUsername, 1, 0)
        AddField(grid, "Role", _cboRole, 0, 1)
        AddField(grid, "Status", _cboStatus, 1, 1)
        If user Is Nothing Then
            _txtPassword.IsPassword = True
            _txtConfirm.IsPassword = True
            AddField(grid, "Password", _txtPassword, 0, 2)
            AddField(grid, "Confirm password", _txtConfirm, 1, 2)
        Else
            _txtName.Text = user.FullName
            _txtUsername.Text = user.Username
            _cboRole.SelectedIndex = Math.Max(0, Array.IndexOf(Roles, user.Role))
            _cboStatus.SelectedIndex = If(user.IsActive, 0, 1)
            If user.IsSelf Then
                _cboRole.Enabled = False
                _cboStatus.Enabled = False
            End If
        End If
        AddNote(If(user IsNot Nothing AndAlso user.IsSelf,
                   "You cannot change your own role or deactivate yourself. Ask another Admin.",
                   "Admins approve requests and voids: after saving, set their Admin PIN on the Users page. " &
                   "A user who stops being an Admin loses the PIN."), 48)
    End Sub

    Protected Overrides Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        _txtName.Focus()
    End Sub

    Protected Overrides Function PrepareSave() As Action
        Dim name = _txtName.Text.Trim()
        Dim username = _txtUsername.Text.Trim()
        If name.Length = 0 Then
            ErrorText = "Enter the full name."
            _txtName.Focus()
            Return Nothing
        End If
        If username.Length = 0 Then
            ErrorText = "Enter the username."
            _txtUsername.Focus()
            Return Nothing
        End If
        Dim role = Roles(Math.Max(0, _cboRole.SelectedIndex))
        Dim active = _cboStatus.SelectedIndex <> 1
        Dim id = If(_user Is Nothing, 0, _user.UserId)
        Dim password As String = Nothing
        If _user Is Nothing Then
            password = _txtPassword.Text
            Dim problem = AdminService.CheckPassword(password)
            If problem IsNot Nothing Then
                ErrorText = problem
                _txtPassword.Focus()
                Return Nothing
            End If
            If password <> _txtConfirm.Text Then
                ErrorText = "The passwords do not match."
                _txtConfirm.Focus()
                Return Nothing
            End If
        ElseIf _user.Role = UserRole.Admin AndAlso role <> UserRole.Admin AndAlso
               Not UiHelpers.Confirm(_user.FullName & " will no longer be an Admin and loses the Admin PIN. Continue?") Then
            Return Nothing
        End If
        Return Sub() SavedId = _service.SaveUser(id, username, name, role, active, password)
    End Function

End Class
