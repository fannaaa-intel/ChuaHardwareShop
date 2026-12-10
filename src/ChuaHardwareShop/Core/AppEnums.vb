Option Strict On
Option Explicit On

''' <summary>The four modules of the system (Plan.md section 4). Each has its own 60-30-10 palette.</summary>
Public Enum AppModule
    Admin = 0
    POS = 1
    Inventory = 2
    Procurement = 3
End Enum

''' <summary>Matches users.role in the database.</summary>
Public Enum UserRole
    Admin = 0
    Cashier = 1
    InventoryClerk = 2
    ProcurementOfficer = 3
End Enum

''' <summary>Matches audit_logs.module in the database.</summary>
Public Enum AuditModule
    Admin = 0
    POS = 1
    Inventory = 2
    Procurement = 3
    System = 4
End Enum

''' <summary>Display names and parsing for the enums above.</summary>
Public Module EnumText

    ''' <summary>"InventoryClerk" -> "Inventory Clerk".</summary>
    Public Function RoleDisplayName(role As UserRole) As String
        Select Case role
            Case UserRole.Admin : Return "Admin"
            Case UserRole.Cashier : Return "Cashier"
            Case UserRole.InventoryClerk : Return "Inventory Clerk"
            Case UserRole.ProcurementOfficer : Return "Procurement Officer"
            Case Else : Return role.ToString()
        End Select
    End Function

    ''' <summary>Parses users.role. Throws <see cref="FormatException"/> for a value the app does not know.</summary>
    Public Function ParseRole(value As String) As UserRole
        Dim role As UserRole
        If Not String.IsNullOrWhiteSpace(value) AndAlso
           [Enum].TryParse(value.Trim(), True, role) AndAlso
           [Enum].IsDefined(GetType(UserRole), role) Then
            Return role
        End If
        Throw New FormatException("Unknown user role """ & value & """.")
    End Function

    Public Function ModuleDisplayName(m As AppModule) As String
        Return m.ToString()
    End Function

    ''' <summary>Parses "Admin", "pos", "Inventory", "procurement" (case-insensitive).</summary>
    Public Function ParseModule(value As String) As AppModule
        Dim m As AppModule
        If Not String.IsNullOrWhiteSpace(value) AndAlso
           [Enum].TryParse(value.Trim(), True, m) AndAlso
           [Enum].IsDefined(GetType(AppModule), m) Then
            Return m
        End If
        Throw New ArgumentException("Unknown module """ & value & """.", NameOf(value))
    End Function

    Public Function ToAuditModule(m As AppModule) As AuditModule
        Return CType(CInt(m), AuditModule)
    End Function

End Module
