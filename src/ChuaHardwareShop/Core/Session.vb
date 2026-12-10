Option Strict On
Option Explicit On

''' <summary>
''' The signed-in user and what that user may open (Plan.md section 4).
''' One user per running app; set by AuthService after a successful login.
''' </summary>
Public NotInheritable Class Session

    ' Modules each role may open. The first entry is the module shown after login.
    Private Shared ReadOnly ModuleAccess As New Dictionary(Of UserRole, AppModule()) From {
        {UserRole.Admin, New AppModule() {AppModule.Admin, AppModule.POS, AppModule.Inventory, AppModule.Procurement}},
        {UserRole.Cashier, New AppModule() {AppModule.POS}},
        {UserRole.InventoryClerk, New AppModule() {AppModule.Inventory}},
        {UserRole.ProcurementOfficer, New AppModule() {AppModule.Procurement, AppModule.Inventory}}
    }

    ' Modules a role may open but not change (Procurement Officer: Inventory is read-only).
    Private Shared ReadOnly ReadOnlyAccess As New Dictionary(Of UserRole, AppModule()) From {
        {UserRole.ProcurementOfficer, New AppModule() {AppModule.Inventory}}
    }

    Private Shared _user As AppUser
    Private Shared _loginTime As DateTime

    Private Sub New()
    End Sub

    ''' <summary>The signed-in user, or <c>Nothing</c> before login / after logout.</summary>
    Public Shared ReadOnly Property CurrentUser As AppUser
        Get
            Return _user
        End Get
    End Property

    Public Shared ReadOnly Property IsLoggedIn As Boolean
        Get
            Return _user IsNot Nothing
        End Get
    End Property

    Public Shared ReadOnly Property UserId As Integer
        Get
            Return RequireUser().UserId
        End Get
    End Property

    Public Shared ReadOnly Property Role As UserRole
        Get
            Return RequireUser().Role
        End Get
    End Property

    ''' <summary>When this session started (local PC time).</summary>
    Public Shared ReadOnly Property LoginTime As DateTime
        Get
            Return _loginTime
        End Get
    End Property

    Public Shared ReadOnly Property IsAdmin As Boolean
        Get
            Return _user IsNot Nothing AndAlso _user.Role = UserRole.Admin
        End Get
    End Property

    ''' <summary>Starts the session. Called by AuthService only.</summary>
    Public Shared Sub Start(user As AppUser)
        If user Is Nothing Then Throw New ArgumentNullException(NameOf(user))
        _user = user
        _loginTime = DateTime.Now
    End Sub

    ''' <summary>Ends the session (logout).</summary>
    Public Shared Sub Clear()
        _user = Nothing
        _loginTime = DateTime.MinValue
    End Sub

    ''' <summary>Modules a role may open, default module first.</summary>
    Public Shared Function ModulesFor(r As UserRole) As IReadOnlyList(Of AppModule)
        Dim modules As AppModule() = Nothing
        If ModuleAccess.TryGetValue(r, modules) Then Return Array.AsReadOnly(modules)
        Return Array.AsReadOnly(New AppModule() {})
    End Function

    ''' <summary>Modules the signed-in user may open (empty when nobody is signed in).</summary>
    Public Shared Function AllowedModules() As IReadOnlyList(Of AppModule)
        If _user Is Nothing Then Return Array.AsReadOnly(New AppModule() {})
        Return ModulesFor(_user.Role)
    End Function

    ''' <summary>True when the signed-in user may open <paramref name="m"/>.</summary>
    Public Shared Function HasAccess(m As AppModule) As Boolean
        Return _user IsNot Nothing AndAlso ModulesFor(_user.Role).Contains(m)
    End Function

    ''' <summary>Same as <see cref="HasAccess(AppModule)"/> with a module name such as "POS".</summary>
    Public Shared Function HasAccess(moduleName As String) As Boolean
        Dim m As AppModule
        If String.IsNullOrWhiteSpace(moduleName) OrElse Not [Enum].TryParse(moduleName.Trim(), True, m) Then Return False
        Return HasAccess(m)
    End Function

    ''' <summary>True when the user may open the module but not change anything in it.</summary>
    Public Shared Function IsReadOnly(m As AppModule) As Boolean
        If _user Is Nothing Then Return True
        Dim modules As AppModule() = Nothing
        Return ReadOnlyAccess.TryGetValue(_user.Role, modules) AndAlso modules.Contains(m)
    End Function

    ''' <summary>True when the user may open and change <paramref name="m"/>.</summary>
    Public Shared Function CanEdit(m As AppModule) As Boolean
        Return HasAccess(m) AndAlso Not IsReadOnly(m)
    End Function

    ''' <summary>The module shown right after login.</summary>
    Public Shared Function DefaultModule() As AppModule
        Dim modules = AllowedModules()
        If modules.Count = 0 Then Throw New InvalidOperationException("Nobody is signed in.")
        Return modules(0)
    End Function

    Private Shared Function RequireUser() As AppUser
        If _user Is Nothing Then Throw New InvalidOperationException("Nobody is signed in.")
        Return _user
    End Function

End Class
