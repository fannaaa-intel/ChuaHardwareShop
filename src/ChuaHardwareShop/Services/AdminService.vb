Option Strict On
Option Explicit On

Imports System.Globalization
Imports System.IO
Imports System.Text.RegularExpressions
Imports MySqlConnector

''' <summary>
''' Admin module rules (Plan.md 8.1): user management, settings, the audit log viewer and the approvals inbox.
''' Approvals go through the module services that own the documents (<see cref="ProcurementService"/>,
''' <see cref="InventoryService"/>), so the rules and audit rows stay in one place. Every write here runs in one
''' transaction with its audit_logs row.
''' </summary>
Public Class AdminService

    Public Const MinPinLength As Integer = 4
    Public Const MaxPinLength As Integer = 6
    Private Const MaxRemarks As Integer = 255

    Private Shared ReadOnly UsernamePattern As New Regex("^[A-Za-z0-9._-]{3,50}$", RegexOptions.Compiled)
    Private Shared ReadOnly PinPattern As New Regex("^[0-9]{" & MinPinLength & "," & MaxPinLength & "}$", RegexOptions.Compiled)

    Private ReadOnly _users As New UserRepository()
    Private ReadOnly _settings As New SettingsRepository()
    Private ReadOnly _audit As New AuditLogRepository()
    Private ReadOnly _procurement As New ProcurementService()
    Private ReadOnly _inventory As New InventoryService()
    Private ReadOnly _sales As New SaleRepository()

    ''' <summary>How far back the Approvals page lists sale voids for review.</summary>
    Public Const VoidReviewDays As Integer = 30

    Private Shared Sub RequireAdmin()
        If Not Session.IsAdmin Then Throw New UnauthorizedAccessException("Only an Admin can do this.")
    End Sub

    Private Shared Sub Audit(action As String, details As String, tx As MySqlTransaction)
        AuditLogger.Log(AppModule.Admin, action, details, tx)
    End Sub

#Region "Users"

    Public Function GetUsers(search As String, includeInactive As Boolean) As List(Of UserListItem)
        RequireAdmin()
        Return _users.GetList(search, includeInactive)
    End Function

    ''' <summary>Everybody who appears in the audit log filter (inactive users included), by name.</summary>
    Public Function GetUserLookups() As List(Of LookupItem)
        Return _users.GetList(Nothing, True).
            OrderBy(Function(u) u.FullName).
            Select(Function(u) New LookupItem(u.UserId, u.FullName & " (" & u.Username & ")")).ToList()
    End Function

    ''' <summary>
    ''' Adds (<paramref name="userId"/> = 0, <paramref name="password"/> required) or edits a user. Returns the user id.
    ''' An Admin cannot take away their own Admin role or deactivate themselves, and the shop always keeps one active Admin.
    ''' </summary>
    Public Function SaveUser(userId As Integer, username As String, fullName As String, role As UserRole, isActive As Boolean,
                             Optional password As String = Nothing) As Integer
        RequireAdmin()
        Dim cleanUser = If(username, "").Trim()
        Dim cleanName = Regex.Replace(If(fullName, "").Trim(), "\s+", " ")
        If Not UsernamePattern.IsMatch(cleanUser) Then
            Throw New BusinessRuleException("The username must be 3–50 characters: letters, digits, dot, dash or underscore (no spaces).")
        End If
        If cleanName.Length = 0 Then Throw New BusinessRuleException("Enter the full name.")
        If cleanName.Length > 100 Then Throw New BusinessRuleException("The full name can be at most 100 characters.")
        If Not [Enum].IsDefined(GetType(UserRole), role) Then Throw New BusinessRuleException("Choose a role.")

        Dim isNew = userId = 0
        Dim hash As String = Nothing
        If isNew Then
            Dim problem = CheckPassword(password)
            If problem IsNot Nothing Then Throw New BusinessRuleException(problem)
            hash = PasswordHasher.Hash(password)               ' slow on purpose: outside the transaction
        End If

        Return Db.RunInTransaction(
            Function(cn, tx)
                If _users.UsernameExists(cn, tx, cleanUser, userId) Then
                    Throw New BusinessRuleException("The username """ & cleanUser & """ is already taken.")
                End If
                If isNew Then
                    Dim newId = _users.Insert(cn, tx, cleanUser, hash, cleanName, role, isActive)
                    Audit("Add User", "User #" & newId & ": " & cleanUser & " (" & cleanName & "), " & RoleDisplayName(role) &
                          If(isActive, "", ", inactive"), tx)
                    Return newId
                End If

                Dim before = RequireUser(cn, tx, userId)
                Dim self = userId = Session.UserId
                If self AndAlso role <> UserRole.Admin Then Throw New BusinessRuleException("You cannot remove your own Admin role. Ask another Admin.")
                If self AndAlso Not isActive Then Throw New BusinessRuleException("You cannot deactivate your own account.")
                Dim losesAdmin = before.Role = UserRole.Admin AndAlso before.IsActive AndAlso (role <> UserRole.Admin OrElse Not isActive)
                If losesAdmin Then RequireAnotherAdmin(cn, tx, userId, before.Username)

                _users.Update(cn, tx, userId, cleanUser, cleanName, role, isActive)
                Dim changes As New List(Of String)
                If before.Username <> cleanUser Then changes.Add("username " & before.Username & " -> " & cleanUser)
                If before.FullName <> cleanName Then changes.Add("name """ & before.FullName & """ -> """ & cleanName & """")
                If before.Role <> role Then changes.Add("role " & RoleDisplayName(before.Role) & " -> " & RoleDisplayName(role) &
                                                        If(before.Role = UserRole.Admin, " (Admin PIN cleared)", ""))
                If before.IsActive <> isActive Then changes.Add(If(isActive, "activated", "deactivated"))
                Audit("Edit User", "User #" & userId & ": " & cleanUser & If(changes.Count = 0, " (no changes)", "; " & String.Join("; ", changes)), tx)
                Return userId
            End Function)
    End Function

    ''' <summary>Activates or deactivates a user. Deactivated users cannot sign in; their history stays.</summary>
    Public Sub SetUserActive(userId As Integer, active As Boolean)
        RequireAdmin()
        If Not active AndAlso userId = Session.UserId Then Throw New BusinessRuleException("You cannot deactivate your own account.")
        Db.RunInTransaction(
            Sub(cn, tx)
                Dim u = RequireUser(cn, tx, userId)
                If u.IsActive = active Then Return
                If Not active AndAlso u.Role = UserRole.Admin Then RequireAnotherAdmin(cn, tx, userId, u.Username)
                _users.SetActive(cn, tx, userId, active)
                Audit(If(active, "Activate User", "Deactivate User"), "User #" & userId & ": " & u.Username & " (" & u.RoleName & ")", tx)
            End Sub)
    End Sub

    ''' <summary>Sets a new password for another user (or yourself). The user should change it after signing in.</summary>
    Public Sub ResetPassword(userId As Integer, newPassword As String, confirmPassword As String)
        RequireAdmin()
        Dim problem = CheckPassword(newPassword)
        If problem IsNot Nothing Then Throw New BusinessRuleException(problem)
        If newPassword <> confirmPassword Then Throw New BusinessRuleException("The passwords do not match.")
        Dim hash = PasswordHasher.Hash(newPassword)
        Db.RunInTransaction(
            Sub(cn, tx)
                Dim u = RequireUser(cn, tx, userId)
                _users.UpdatePasswordHash(userId, hash, cn, tx)
                Audit("Reset Password", "User #" & userId & ": " & u.Username & "'s password was reset", tx)
            End Sub)
    End Sub

    ''' <summary>
    ''' Sets the Admin PIN (4–6 digits) used to approve sale voids at the counter. Admins only, and no two Admins may share
    ''' a PIN (a void must say who approved it).
    ''' </summary>
    Public Sub SetAdminPin(userId As Integer, pin As String, confirmPin As String)
        RequireAdmin()
        Dim clean = If(pin, "").Trim()
        If Not PinPattern.IsMatch(clean) Then Throw New BusinessRuleException("The PIN must be " & MinPinLength & "–" & MaxPinLength & " digits.")
        If clean <> If(confirmPin, "").Trim() Then Throw New BusinessRuleException("The PINs do not match.")
        If clean.Distinct().Count() = 1 Then Throw New BusinessRuleException("Choose a PIN that is not one digit repeated.")
        Dim hash = PasswordHasher.Hash(clean)
        Db.RunInTransaction(
            Sub(cn, tx)
                Dim u = RequireUser(cn, tx, userId)
                If u.Role <> UserRole.Admin Then Throw New BusinessRuleException("Only Admin accounts have an Admin PIN.")
                For Each other In _users.GetAdminPinHashes(cn, tx)
                    If other.Key <> userId AndAlso PasswordHasher.Verify(clean, other.Value) Then
                        Throw New BusinessRuleException("Another Admin already uses this PIN. Choose a different one.")
                    End If
                Next
                _users.SetPinHash(cn, tx, userId, hash)
                Audit("Set Admin PIN", "User #" & userId & ": " & u.Username & "'s Admin PIN was set", tx)
            End Sub)
    End Sub

    Public Sub ClearAdminPin(userId As Integer)
        RequireAdmin()
        Db.RunInTransaction(
            Sub(cn, tx)
                Dim u = RequireUser(cn, tx, userId)
                _users.SetPinHash(cn, tx, userId, Nothing)
                Audit("Clear Admin PIN", "User #" & userId & ": " & u.Username & "'s Admin PIN was removed", tx)
            End Sub)
    End Sub

    ''' <summary>Nothing when the password is acceptable, else the reason.</summary>
    Public Shared Function CheckPassword(password As String) As String
        If String.IsNullOrEmpty(password) Then Return "Enter a password."
        If password.Length < AuthService.MinPasswordLength Then Return "The password needs at least " & AuthService.MinPasswordLength & " characters."
        If password.Trim().Length <> password.Length Then Return "The password cannot start or end with a space."
        If password.Length > 72 Then Return "The password can be at most 72 characters."
        Return Nothing
    End Function

    Private Function RequireUser(cn As MySqlConnection, tx As MySqlTransaction, userId As Integer) As AppUser
        Dim c = _users.LockById(cn, tx, userId)
        If c Is Nothing Then Throw New BusinessRuleException("This user no longer exists.")
        Return c.User
    End Function

    Private Sub RequireAnotherAdmin(cn As MySqlConnection, tx As MySqlTransaction, userId As Integer, username As String)
        If _users.CountOtherActiveAdmins(cn, tx, userId) = 0 Then
            Throw New BusinessRuleException(username & " is the only active Admin. Make another user an Admin first.")
        End If
    End Sub

#End Region

#Region "Settings"

    ''' <summary>The settings the app knows, in page order. Keys found in the table but not listed here are added as "Other".</summary>
    Private Shared Function KnownSettings() As List(Of SettingDefinition)
        Return New List(Of SettingDefinition) From {
            New SettingDefinition With {.Key = "store_name", .Group = "Store", .Label = "Store name", .Required = True, .MaxLength = 150,
                                        .DefaultValue = "Chua Hardware Shop", .Help = "Printed on receipts and purchase orders."},
            New SettingDefinition With {.Key = "store_address", .Group = "Store", .Label = "Address", .MaxLength = 255},
            New SettingDefinition With {.Key = "tin", .Group = "Store", .Label = "TIN", .MaxLength = 20,
                                        .Help = "BIR format 000-000-000-00000 (branch code optional)."},
            New SettingDefinition With {.Key = "vat_registered", .Group = "Sales and VAT", .Label = "VAT registered", .Kind = SettingKind.Boolean,
                                        .DefaultValue = "1", .Help = "Off = a non-VAT store: no VAT is charged and sales are reported as VAT-exempt."},
            New SettingDefinition With {.Key = "vat_rate", .Group = "Sales and VAT", .Label = "VAT rate (%)", .Kind = SettingKind.Decimal,
                                        .MinValue = 0D, .MaxValue = 50D, .DefaultValue = "12", .Required = True},
            New SettingDefinition With {.Key = "receipt_footer", .Group = "Sales and VAT", .Label = "Receipt footer", .Kind = SettingKind.MultiLine,
                                        .MaxLength = 500},
            New SettingDefinition With {.Key = "receipt_paper_mm", .Group = "Sales and VAT", .Label = "Receipt paper (mm)", .Kind = SettingKind.Choice,
                                        .Options = {"58", "80"}, .DefaultValue = "80", .Required = True},
            New SettingDefinition With {.Key = "allow_negative_stock", .Group = "Inventory", .Label = "Allow negative stock", .Kind = SettingKind.Boolean,
                                        .DefaultValue = "0", .Help = "On = sales and adjustments may take stock below zero."},
            New SettingDefinition With {.Key = "default_reorder_level", .Group = "Inventory", .Label = "Default reorder level", .Kind = SettingKind.Decimal,
                                        .MinValue = 0D, .MaxValue = 999999D, .DefaultValue = "10", .Required = True,
                                        .Help = "Pre-filled on new products."},
            New SettingDefinition With {.Key = "mysql_bin_path", .Group = "Backup", .Label = "MySQL bin folder", .Kind = SettingKind.Folder,
                                        .DefaultValue = BackupService.DefaultMySqlBinPath, .Required = True, .MaxLength = 255,
                                        .Help = "Holds mysqldump.exe and mysql.exe (XAMPP: C:\xampp\mysql\bin)."},
            New SettingDefinition With {.Key = "backup_folder", .Group = "Backup", .Label = "Backup folder", .Kind = SettingKind.Folder,
                                        .MaxLength = 255, .Help = "Empty = the database\backups folder of the app."}
        }
    End Function

    ''' <summary>Every setting with its current value: the known ones first (grouped), then any other key in the table.</summary>
    Public Function GetSettings() As List(Of SettingDefinition)
        RequireAdmin()
        Dim stored = _settings.GetAll()
        Dim list = KnownSettings()
        For Each d In list
            Dim v As String = Nothing
            d.Value = If(stored.TryGetValue(d.Key, v), If(v, ""), d.DefaultValue)
        Next
        Dim known = New HashSet(Of String)(list.Select(Function(d) d.Key), StringComparer.OrdinalIgnoreCase)
        For Each kv In stored.Where(Function(x) Not known.Contains(x.Key)).OrderBy(Function(x) x.Key)
            list.Add(New SettingDefinition With {.Key = kv.Key, .Group = "Other", .Label = kv.Key, .Value = If(kv.Value, "")})
        Next
        Return list
    End Function

    ''' <summary>
    ''' Validates and saves the changed values (key → value), audits each change as old -> new, then reloads
    ''' <see cref="AppSettings"/> so every screen uses the new values. Returns how many settings changed.
    ''' </summary>
    Public Function SaveSettings(values As IDictionary(Of String, String)) As Integer
        RequireAdmin()
        If values Is Nothing Then Throw New ArgumentNullException(NameOf(values))
        Dim defs = KnownSettings().ToDictionary(Function(d) d.Key, StringComparer.OrdinalIgnoreCase)
        Dim clean As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        For Each kv In values
            Dim def As SettingDefinition = Nothing
            If Not defs.TryGetValue(kv.Key, def) Then def = New SettingDefinition With {.Key = kv.Key, .Label = kv.Key}
            clean(kv.Key) = NormalizeSetting(def, kv.Value)
        Next

        Dim changed = Db.RunInTransaction(
            Function(cn, tx)
                Dim before = _settings.LockAll(cn, tx)
                Dim parts As New List(Of String)
                For Each kv In clean
                    Dim old As String = Nothing
                    Dim had = before.TryGetValue(kv.Key, old)
                    If had AndAlso String.Equals(If(old, ""), kv.Value, StringComparison.Ordinal) Then Continue For
                    If kv.Key.Equals("mysql_bin_path", StringComparison.OrdinalIgnoreCase) Then BackupService.CheckBinFolder(kv.Value)
                    _settings.Upsert(cn, tx, kv.Key, kv.Value)
                    parts.Add(kv.Key & ": " & Describe(If(had, old, Nothing)) & " -> " & Describe(kv.Value))
                Next
                If parts.Count > 0 Then Audit("Edit Settings", String.Join("; ", parts), tx)
                Return parts.Count
            End Function)
        If changed > 0 Then AppSettings.Reload()
        Return changed
    End Function

    Private Shared Function Describe(value As String) As String
        If value Is Nothing Then Return "(none)"
        Dim oneLine = value.Replace(vbCrLf, " ").Replace(vbLf, " ")
        Return """" & If(oneLine.Length > 80, oneLine.Substring(0, 77) & "...", oneLine) & """"
    End Function

    ''' <summary>Trims and checks one value; throws <see cref="BusinessRuleException"/> naming the setting.</summary>
    Private Shared Function NormalizeSetting(d As SettingDefinition, raw As String) As String
        Dim v = If(raw, "")
        If d.Kind <> SettingKind.MultiLine Then v = v.Trim() Else v = v.Replace(vbCrLf, vbLf).Trim().Replace(vbLf, vbCrLf)
        If d.Required AndAlso v.Length = 0 Then Throw New BusinessRuleException("Enter the " & d.Label.ToLowerInvariant() & ".")
        If v.Length > Math.Min(d.MaxLength, 500) Then Throw New BusinessRuleException(d.Label & " can be at most " & Math.Min(d.MaxLength, 500) & " characters.")
        Select Case d.Kind
            Case SettingKind.Boolean
                Select Case v.ToLowerInvariant()
                    Case "1", "true", "yes", "on" : v = "1"
                    Case "0", "false", "no", "off", "" : v = "0"
                    Case Else : Throw New BusinessRuleException(d.Label & " must be on or off.")
                End Select
            Case SettingKind.Decimal
                Dim n As Decimal
                If Not UiHelpers.TryParseDecimal(v, n) Then Throw New BusinessRuleException(d.Label & " must be a number.")
                If n < d.MinValue OrElse n > d.MaxValue Then
                    Throw New BusinessRuleException(d.Label & " must be from " & UiHelpers.FormatQty(d.MinValue) & " to " & UiHelpers.FormatQty(d.MaxValue) & ".")
                End If
                v = n.ToString("0.###", CultureInfo.InvariantCulture)
            Case SettingKind.Choice
                If Not d.Options.Contains(v) Then Throw New BusinessRuleException(d.Label & " must be one of: " & String.Join(", ", d.Options) & ".")
            Case SettingKind.Folder
                If v.Length > 0 AndAlso (v.IndexOfAny(Path.GetInvalidPathChars()) >= 0 OrElse Not Path.IsPathRooted(v)) Then
                    Throw New BusinessRuleException(d.Label & " must be a full folder path, such as C:\xampp\mysql\bin.")
                End If
                v = v.TrimEnd("\"c, "/"c)
                If v.Length = 2 AndAlso v(1) = ":"c Then v &= "\"
        End Select
        If d.Key = "tin" AndAlso v.Length > 0 AndAlso Not SalesService.IsValidTin(v) Then
            Throw New BusinessRuleException("The TIN must look like 000-000-000 or 000-000-000-00000.")
        End If
        Return v
    End Function

#End Region

#Region "Audit log"

    Public Function GetAuditLog(filter As AuditLogFilter, offset As Integer, pageSize As Integer) As AuditLogPage
        RequireAdmin()
        Return _audit.GetPage(If(filter, New AuditLogFilter()), Math.Max(0, offset), Math.Max(1, Math.Min(500, pageSize)))
    End Function

#End Region

#Region "Approvals"

    ''' <summary>Items of one kind waiting for an Admin, oldest first.</summary>
    Public Function GetPendingApprovals(kind As ApprovalKind) As List(Of ApprovalItem)
        RequireAdmin()
        Select Case kind
            Case ApprovalKind.PurchaseRequest
                Return _procurement.GetPurchaseRequests({ProcurementStatus.PrPending}, Nothing).
                    OrderBy(Function(p) p.CreatedAt).Select(AddressOf ToItem).ToList()
            Case ApprovalKind.PurchaseOrder
                Return _procurement.GetPurchaseOrders({ProcurementStatus.PoForApproval}, Nothing, Nothing).
                    OrderBy(Function(p) p.OrderDate).Select(AddressOf ToItem).ToList()
            Case ApprovalKind.SaleVoid
                ' Voids are authorized with an Admin PIN at the counter (Plan.md section 5, link 2); here they are reviewed.
                Dim f As New SaleFilter With {.Status = SaleStatus.Voided, .FromDate = DateTime.Today.AddDays(-VoidReviewDays)}
                Return _sales.GetList(f, 500).Select(AddressOf ToItem).ToList()
            Case Else
                Return _inventory.GetAdjustments(StockAdjustment.StatusPending).
                    OrderBy(Function(a) a.CreatedAt).Select(AddressOf ToItem).ToList()
        End Select
    End Function

    ''' <summary>The item with its lines for the decision dialog, or a BusinessRuleException when it is no longer waiting.</summary>
    Public Function GetApprovalDetails(kind As ApprovalKind, id As Integer) As ApprovalDetails
        RequireAdmin()
        Dim d As New ApprovalDetails()
        Select Case kind
            Case ApprovalKind.PurchaseRequest
                Dim pr = _procurement.GetPurchaseRequest(id)
                If pr Is Nothing Then Throw New BusinessRuleException("This purchase request no longer exists.")
                If Not pr.IsPending Then Throw New BusinessRuleException(pr.PrNo & " is already " & pr.StatusText.ToLowerInvariant() & ".")
                d.Item = ToItem(pr)
                AddFact(d, "Source", pr.SourceText)
                AddFact(d, "Requested by", pr.RequestedByName & " · " & pr.CreatedAt.ToString("MMM d, yyyy h:mm tt", CultureInfo.InvariantCulture))
                AddFact(d, "Estimated total", UiHelpers.FormatPeso(pr.EstimatedTotal))
                AddFact(d, "Remarks", If(pr.Remarks, ""))
                For Each l In pr.Items
                    d.Lines.Add(New ApprovalLine With {
                        .Product = l.ProductName & " (" & l.Sku & ")",
                        .Qty = UiHelpers.FormatQty(l.QtyRequested) & " " & l.Unit,
                        .Detail = "Stock " & UiHelpers.FormatQty(l.StockNow) & " · " & l.SupplierText,
                        .Amount = UiHelpers.FormatPeso(l.EstimatedValue)
                    })
                Next
            Case ApprovalKind.PurchaseOrder
                Dim po = _procurement.GetPurchaseOrder(id)
                If po Is Nothing Then Throw New BusinessRuleException("This purchase order no longer exists.")
                If Not po.IsForApproval Then Throw New BusinessRuleException(po.PoNo & " is " & po.StatusText.ToLowerInvariant() & ", not waiting for approval.")
                d.Item = ToItem(po)
                AddFact(d, "Supplier", po.SupplierName & If(String.IsNullOrEmpty(po.SupplierTerms), "", " · " & po.SupplierTerms))
                AddFact(d, "Created by", po.CreatedByName & " · " & po.OrderDate.ToString("MMM d, yyyy", CultureInfo.InvariantCulture))
                AddFact(d, "Expected", If(po.ExpectedDate.HasValue, po.ExpectedDate.Value.ToString("ddd, MMM d", CultureInfo.InvariantCulture), "Not set"))
                AddFact(d, "From PR", If(po.PrNo, ""))
                AddFact(d, "Total", UiHelpers.FormatPeso(po.TotalAmount))
                AddFact(d, "Remarks", If(po.Remarks, ""))
                For Each l In po.Items
                    d.Lines.Add(New ApprovalLine With {
                        .Product = l.ProductName & " (" & l.Sku & ")",
                        .Qty = UiHelpers.FormatQty(l.QtyOrdered) & " " & l.Unit,
                        .Detail = "@ " & UiHelpers.FormatPeso(l.UnitCost),
                        .Amount = UiHelpers.FormatPeso(l.LineTotal)
                    })
                Next
            Case Else
                Dim a = _inventory.GetAdjustments(Nothing).FirstOrDefault(Function(x) x.AdjustmentId = id)
                If a Is Nothing Then Throw New BusinessRuleException("This stock adjustment no longer exists.")
                If Not a.IsPending Then Throw New BusinessRuleException("Adjustment #" & id & " is already " & a.Status.ToLowerInvariant() & ".")
                d.Item = ToItem(a)
                AddFact(d, "Product", a.ProductName & " (" & a.Sku & ")")
                AddFact(d, "Change", a.QtyText & " " & a.Unit)
                AddFact(d, "Stock now", UiHelpers.FormatQty(a.CurrentStock) & " " & a.Unit)
                AddFact(d, "Stock after", UiHelpers.FormatQty(a.StockAfter) & " " & a.Unit)
                AddFact(d, "Reason", a.Reason)
                AddFact(d, "Requested by", a.RequestedByName & " · " & a.CreatedAt.ToString("MMM d, yyyy h:mm tt", CultureInfo.InvariantCulture))
                If a.StockAfter < 0D AndAlso Not AppSettings.AllowNegativeStock Then
                    d.Warning = "Stock is now " & UiHelpers.FormatQty(a.CurrentStock) & " " & a.Unit &
                                ": approving would take it below zero, so it can only be rejected."
                End If
        End Select
        Return d
    End Function

    ''' <summary>Approves one item; <paramref name="remarks"/> is optional and saved with the decision.</summary>
    Public Sub Approve(kind As ApprovalKind, id As Integer, remarks As String)
        RequireAdmin()
        RequireDecidable(kind)
        Dim note = CheckRemarks(remarks, False)
        Select Case kind
            Case ApprovalKind.PurchaseRequest : _procurement.ApprovePurchaseRequest(id, note)
            Case ApprovalKind.PurchaseOrder : _procurement.ApprovePurchaseOrder(id, note)
            Case Else : _inventory.ApproveAdjustment(id, note)
        End Select
    End Sub

    ''' <summary>
    ''' Rejects one item; the reason is required. A rejected PO goes back to Draft (Procurement fixes and resubmits it);
    ''' a rejected PR or adjustment is closed.
    ''' </summary>
    Public Sub Reject(kind As ApprovalKind, id As Integer, reason As String)
        RequireAdmin()
        RequireDecidable(kind)
        Dim why = CheckRemarks(reason, True)
        Select Case kind
            Case ApprovalKind.PurchaseRequest : _procurement.RejectPurchaseRequest(id, why)
            Case ApprovalKind.PurchaseOrder : _procurement.RejectPurchaseOrder(id, why)
            Case Else : _inventory.RejectAdjustment(id, why)
        End Select
    End Sub

    Private Shared Sub RequireDecidable(kind As ApprovalKind)
        If kind = ApprovalKind.SaleVoid Then
            Throw New BusinessRuleException("Sale voids were already authorized with an Admin PIN. They are listed for review only.")
        End If
    End Sub

    Private Shared Function CheckRemarks(text As String, required As Boolean) As String
        Dim r = NullIfBlank(text)
        If required AndAlso r Is Nothing Then Throw New BusinessRuleException("Enter the reason for rejecting.")
        If r IsNot Nothing AndAlso r.Length > 200 Then Throw New BusinessRuleException("The remarks can be at most 200 characters.")
        Return r
    End Function

    Private Shared Sub AddFact(d As ApprovalDetails, label As String, value As String)
        If Not String.IsNullOrWhiteSpace(value) Then d.Facts.Add(New KeyValuePair(Of String, String)(label, value))
    End Sub

    Private Shared Function ToItem(pr As PurchaseRequest) As ApprovalItem
        Return New ApprovalItem With {
            .Kind = ApprovalKind.PurchaseRequest, .Id = pr.PrId, .DocumentNo = pr.PrNo,
            .Subject = pr.SourceText & " · " & pr.ItemCount & If(pr.ItemCount = 1, " item", " items"),
            .RequestedBy = pr.RequestedByName, .RequestedAt = pr.CreatedAt, .Amount = pr.EstimatedTotal,
            .Remarks = If(pr.Remarks, ""), .StatusText = pr.StatusText
        }
    End Function

    Private Shared Function ToItem(po As PurchaseOrder) As ApprovalItem
        Return New ApprovalItem With {
            .Kind = ApprovalKind.PurchaseOrder, .Id = po.PoId, .DocumentNo = po.PoNo,
            .Subject = po.SupplierName & " · " & po.ItemCount & If(po.ItemCount = 1, " item", " items"),
            .RequestedBy = po.CreatedByName, .RequestedAt = po.OrderDate, .Amount = po.TotalAmount,
            .Remarks = If(po.Remarks, ""), .StatusText = po.StatusText
        }
    End Function

    Private Shared Function ToItem(s As Sale) As ApprovalItem
        Return New ApprovalItem With {
            .Kind = ApprovalKind.SaleVoid, .Id = s.SaleId, .DocumentNo = s.InvoiceNo,
            .Subject = "Cashier " & s.CashierName & " · voided by " & If(s.VoidedByName, "Admin"),
            .RequestedBy = s.CashierName, .RequestedAt = s.SaleDate, .Amount = s.Total,
            .Remarks = If(s.VoidReason, ""), .StatusText = "Voided"
        }
    End Function

    Private Shared Function ToItem(a As StockAdjustment) As ApprovalItem
        Return New ApprovalItem With {
            .Kind = ApprovalKind.StockAdjustment, .Id = a.AdjustmentId, .DocumentNo = "ADJ #" & a.AdjustmentId,
            .Subject = a.ProductName & " · " & a.QtyText & " " & a.Unit,
            .RequestedBy = a.RequestedByName, .RequestedAt = a.CreatedAt, .Amount = Nothing,
            .Remarks = a.Reason, .StatusText = a.Status
        }
    End Function

#End Region

End Class
