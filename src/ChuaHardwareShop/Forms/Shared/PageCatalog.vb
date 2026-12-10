Option Strict On
Option Explicit On

''' <summary>One page of the shell: its key ("inventory.products"), title, module, icon and who may open it.</summary>
Public NotInheritable Class PageInfo

    Public Sub New(key As String, title As String, m As AppModule, icon As String, factory As Func(Of PageBase),
                   Optional roles As UserRole() = Nothing, Optional isDashboard As Boolean = False)
        Me.Key = key
        Me.Title = title
        [Module] = m
        Me.Icon = icon
        Me.Factory = factory
        Me.Roles = If(roles, New UserRole() {})
        Me.IsDashboard = isDashboard
    End Sub

    Public ReadOnly Property Key As String
    Public ReadOnly Property Title As String
    Public ReadOnly Property [Module] As AppModule
    Public ReadOnly Property Icon As String
    Public ReadOnly Property Factory As Func(Of PageBase)

    ''' <summary>Roles that may open the page. Empty = every role that may open the module.</summary>
    Public ReadOnly Property Roles As UserRole()

    Public ReadOnly Property IsDashboard As Boolean

    ''' <summary>True when <paramref name="role"/> may open the module and this page.</summary>
    Public Function IsAllowedFor(role As UserRole) As Boolean
        If Not Session.ModulesFor(role).Contains([Module]) Then Return False
        Return Roles.Length = 0 OrElse Roles.Contains(role)
    End Function

    Public Function ToSidebarItem() As SidebarItem
        Return New SidebarItem(Key, Title, Icon)
    End Function

End Class

''' <summary>
''' Every page of the app, by module (Plan.md section 3), and who may open each one (section 4).
''' The shell builds the sidebar from <see cref="PagesFor"/> and opens pages with <see cref="Find"/>.
''' </summary>
Public NotInheritable Class PageCatalog

    Private Shared ReadOnly AllPages As List(Of PageInfo) = BuildPages()

    Private Sub New()
    End Sub

    Private Shared Function BuildPages() As List(Of PageInfo)
        Dim adminAndClerk = {UserRole.Admin, UserRole.InventoryClerk}
        Dim pages As New List(Of PageInfo) From {
            New PageInfo("admin.dashboard", "Dashboard", AppModule.Admin, Icons.Dashboard, Function() New ucAdminDashboard(), isDashboard:=True),
            New PageInfo("admin.approvals", "Approvals", AppModule.Admin, Icons.Approvals, Function() New ucApprovals()),
            New PageInfo("admin.users", "Users", AppModule.Admin, Icons.People, Function() New ucUsers()),
            New PageInfo("admin.settings", "Settings", AppModule.Admin, Icons.Settings, Function() New ucSettings()),
            New PageInfo("admin.audit", "Audit log", AppModule.Admin, Icons.AuditLog, Function() New ucAuditLog()),
            New PageInfo("admin.backup", "Backup", AppModule.Admin, Icons.Backup, Function() New ucBackup()),
            New PageInfo("admin.reports", "Reports", AppModule.Admin, Icons.Reports, Function() New ucReports()),
            New PageInfo("pos.dashboard", "Dashboard", AppModule.POS, Icons.Dashboard, Function() New ucPosDashboard(), isDashboard:=True),
            New PageInfo("pos.newsale", "New sale", AppModule.POS, Icons.Cart, Function() New ucNewSale()),
            New PageInfo("pos.history", "Sales history", AppModule.POS, Icons.History, Function() New ucSalesHistory()),
            New PageInfo("pos.returns", "Returns", AppModule.POS, Icons.Undo, Function() New ucReturns()),
            New PageInfo("pos.reports", "Reports", AppModule.POS, Icons.Reports, Function() New ucReportCenter(AppModule.POS)),
            New PageInfo("inventory.dashboard", "Dashboard", AppModule.Inventory, Icons.Dashboard, Function() New ucInvDashboard(), isDashboard:=True),
            New PageInfo("inventory.products", "Products", AppModule.Inventory, Icons.Package, Function() New ucProducts()),
            New PageInfo("inventory.categories", "Categories", AppModule.Inventory, Icons.Tag, Function() New ucCategories(), adminAndClerk),
            New PageInfo("inventory.adjust", "Stock adjustment", AppModule.Inventory, Icons.Adjust, Function() New ucStockAdjust(), adminAndClerk),
            New PageInfo("inventory.damaged", "Damaged stock", AppModule.Inventory, Icons.Damaged, Function() New ucDamaged(), adminAndClerk),
            New PageInfo("inventory.ledger", "Stock ledger", AppModule.Inventory, Icons.Ledger, Function() New ucStockLedger()),
            New PageInfo("inventory.lowstock", "Low stock", AppModule.Inventory, Icons.LowStock, Function() New ucLowStock()),
            New PageInfo("inventory.reports", "Reports", AppModule.Inventory, Icons.Reports, Function() New ucReportCenter(AppModule.Inventory)),
            New PageInfo("procurement.dashboard", "Dashboard", AppModule.Procurement, Icons.Dashboard, Function() New ucProcDashboard(), isDashboard:=True),
            New PageInfo("procurement.suppliers", "Suppliers", AppModule.Procurement, Icons.Supplier, Function() New ucSuppliers()),
            New PageInfo("procurement.requests", "Purchase requests", AppModule.Procurement, Icons.Request, Function() New ucPurchaseRequests()),
            New PageInfo("procurement.orders", "Purchase orders", AppModule.Procurement, Icons.Order, Function() New ucPurchaseOrders()),
            New PageInfo("procurement.receiving", "Receiving", AppModule.Procurement, Icons.Receive, Function() New ucReceiving()),
            New PageInfo("procurement.returns", "Supplier returns", AppModule.Procurement, Icons.Undo, Function() New ucSupplierReturns()),
            New PageInfo("procurement.prices", "Price history", AppModule.Procurement, Icons.Tag, Function() New ucPriceHistory()),
            New PageInfo("procurement.reports", "Reports", AppModule.Procurement, Icons.Reports, Function() New ucReportCenter(AppModule.Procurement))
        }
#If DEBUG Then
        ' Debug builds only: the dashboard control kit with sample data, in every module's colors.
        For Each m In {AppModule.Admin, AppModule.POS, AppModule.Inventory, AppModule.Procurement}
            pages.Add(New PageInfo(m.ToString().ToLowerInvariant() & ".demo", "UI kit preview", m, Icons.Palette,
                                   Function() New ucDashboardDemo()))
        Next
#End If
        Return pages
    End Function

    ''' <summary>Every page, in sidebar order.</summary>
    Public Shared ReadOnly Property All As IReadOnlyList(Of PageInfo)
        Get
            Return AllPages.AsReadOnly()
        End Get
    End Property

    ''' <summary>Pages of module <paramref name="m"/> that <paramref name="role"/> may open, in sidebar order.</summary>
    Public Shared Function PagesFor(m As AppModule, role As UserRole) As IReadOnlyList(Of PageInfo)
        Return AllPages.Where(Function(p) p.Module = m AndAlso p.IsAllowedFor(role)).ToList().AsReadOnly()
    End Function

    ''' <summary>The page with <paramref name="key"/> (case-insensitive), or Nothing.</summary>
    Public Shared Function Find(key As String) As PageInfo
        If String.IsNullOrWhiteSpace(key) Then Return Nothing
        Return AllPages.FirstOrDefault(Function(p) String.Equals(p.Key, key.Trim(), StringComparison.OrdinalIgnoreCase))
    End Function

    ''' <summary>The dashboard key of a module: "inventory.dashboard".</summary>
    Public Shared Function DashboardKey(m As AppModule) As String
        Return m.ToString().ToLowerInvariant() & ".dashboard"
    End Function

End Class
