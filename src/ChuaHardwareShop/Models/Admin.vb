Option Strict On
Option Explicit On

Imports System.Globalization

''' <summary>
''' The period a dashboard date-range chip stands for, and the period it is compared with:
''' Today vs yesterday up to the same time, 7 / 30 days vs the 7 / 30 days before, This month vs last month to the same
''' day and time. All ends are exclusive and never later than now, so a delta is always "like for like".
''' </summary>
Public NotInheritable Class DashboardPeriod

    Public Property Range As DashboardRange
    Public Property FromTime As DateTime
    Public Property ToTime As DateTime
    Public Property PrevFrom As DateTime
    Public Property PrevTo As DateTime

    ''' <summary>True for Today: buckets are hours, else days.</summary>
    Public ReadOnly Property ByHour As Boolean
        Get
            Return Range = DashboardRange.Today
        End Get
    End Property

    ''' <summary>"Today", "Last 7 days", "Last 30 days", "This month".</summary>
    Public ReadOnly Property Label As String
        Get
            Select Case Range
                Case DashboardRange.Today : Return "Today"
                Case DashboardRange.Last7Days : Return "Last 7 days"
                Case DashboardRange.ThisMonth : Return "This month"
                Case Else : Return "Last 30 days"
            End Select
        End Get
    End Property

    ''' <summary>Caption of the delta pill: "vs yesterday", "vs prev. 7 days", "vs last month".</summary>
    Public ReadOnly Property CompareCaption As String
        Get
            Select Case Range
                Case DashboardRange.Today : Return "vs yesterday"
                Case DashboardRange.Last7Days : Return "vs prev. 7 days"
                Case DashboardRange.ThisMonth : Return "vs last month"
                Case Else : Return "vs prev. 30 days"
            End Select
        End Get
    End Property

    ''' <summary>"yesterday", "the previous 7 days", "last month" (chart legend).</summary>
    Public ReadOnly Property PreviousName As String
        Get
            Select Case Range
                Case DashboardRange.Today : Return "Yesterday"
                Case DashboardRange.Last7Days : Return "Previous 7 days"
                Case DashboardRange.ThisMonth : Return "Last month"
                Case Else : Return "Previous 30 days"
            End Select
        End Get
    End Property

    Public Shared Function [For](range As DashboardRange, now As DateTime) As DashboardPeriod
        Dim today = now.Date
        Dim p As New DashboardPeriod With {.Range = range, .ToTime = now}
        Select Case range
            Case DashboardRange.Today
                p.FromTime = today
                p.PrevFrom = today.AddDays(-1)
                p.PrevTo = now.AddDays(-1)
            Case DashboardRange.Last7Days
                p.FromTime = today.AddDays(-6)
                p.PrevFrom = p.FromTime.AddDays(-7)
                p.PrevTo = now.AddDays(-7)
            Case DashboardRange.ThisMonth
                p.FromTime = New DateTime(today.Year, today.Month, 1)
                p.PrevFrom = p.FromTime.AddMonths(-1)
                p.PrevTo = now.AddMonths(-1)
            Case Else
                p.Range = DashboardRange.Last30Days
                p.FromTime = today.AddDays(-29)
                p.PrevFrom = p.FromTime.AddDays(-30)
                p.PrevTo = now.AddDays(-30)
        End Select
        Return p
    End Function

    ''' <summary>The day buckets of the period (first day .. today), for day charts.</summary>
    Public Function Days() As List(Of DateTime)
        Dim list As New List(Of DateTime)
        Dim d = FromTime.Date
        While d <= ToTime.Date
            list.Add(d)
            d = d.AddDays(1)
        End While
        Return list
    End Function

End Class

''' <summary>One KPI: the value for the period, the value for the comparison period, and a trend line.</summary>
Public NotInheritable Class KpiData
    Public Property Value As Decimal
    Public Property Previous As Decimal
    Public Property Sparkline As List(Of Decimal) = New List(Of Decimal)
    ''' <summary>Extra text for the card label, e.g. "(3 out of stock)".</summary>
    Public Property Note As String = ""
    ''' <summary>
    ''' The figure compared with <see cref="Previous"/> when it is not <see cref="Value"/>. Pending approvals shows how many
    ''' wait now, but its delta compares the requests raised in the period with those raised in the period before.
    ''' </summary>
    Public Property Compared As Decimal?

    ''' <summary>Change in percent vs <see cref="Previous"/>; empty when there is nothing to compare with.</summary>
    Public ReadOnly Property Delta As Decimal?
        Get
            Dim cur = If(Compared, Value)
            If Previous = 0D Then Return If(cur = 0D, 0D, CType(Nothing, Decimal?))
            Return Math.Round((cur - Previous) * 100D / Previous, 1)
        End Get
    End Property
End Class

''' <summary>How many items wait for an Admin decision (the header badge and the Approvals tabs).</summary>
Public NotInheritable Class PendingApprovalCounts
    Public Property PurchaseRequests As Integer
    Public Property PurchaseOrders As Integer
    Public Property Adjustments As Integer

    Public ReadOnly Property Total As Integer
        Get
            Return PurchaseRequests + PurchaseOrders + Adjustments
        End Get
    End Property

    ''' <summary>"2 purchase requests · 1 purchase order · 1 stock adjustment" or "Nothing is waiting for approval".</summary>
    Public ReadOnly Property Summary As String
        Get
            Dim parts As New List(Of String)
            If PurchaseRequests > 0 Then parts.Add(PurchaseRequests & If(PurchaseRequests = 1, " purchase request", " purchase requests"))
            If PurchaseOrders > 0 Then parts.Add(PurchaseOrders & If(PurchaseOrders = 1, " purchase order", " purchase orders"))
            If Adjustments > 0 Then parts.Add(Adjustments & If(Adjustments = 1, " stock adjustment", " stock adjustments"))
            Return If(parts.Count = 0, "Nothing is waiting for approval", String.Join(" · ", parts))
        End Get
    End Property
End Class

''' <summary>What a "Needs attention" row is about (decides the page it opens).</summary>
Public Enum AttentionKind
    PurchaseOrderForApproval = 0
    OutOfStock = 1
    LowStock = 2
    Damaged = 3
End Enum

''' <summary>One row of the Admin dashboard's "Needs attention" card.</summary>
Public NotInheritable Class AttentionItem
    Public Property Kind As AttentionKind
    Public Property Title As String = ""
    Public Property Subtitle As String = ""
    Public Property BadgeText As String = ""
    Public Property Badge As BadgeKind
    ''' <summary>PO id, product id or damage id.</summary>
    Public Property TargetId As Integer
End Class

''' <summary>Everything the Admin dashboard shows (Plan.md 7.1, Admin row) for one date range.</summary>
Public NotInheritable Class AdminDashboardData
    Public Property LoadedAt As DateTime
    Public Property Period As DashboardPeriod

    Public Property Sales As KpiData = New KpiData()
    Public Property Transactions As KpiData = New KpiData()
    Public Property LowStock As KpiData = New KpiData()
    Public Property PendingApprovals As KpiData = New KpiData()
    Public Property Pending As PendingApprovalCounts = New PendingApprovalCounts()

    Public Property TrendLabels As List(Of String) = New List(Of String)
    Public Property TrendValues As List(Of Decimal) = New List(Of Decimal)
    Public Property TrendPrevious As List(Of Decimal) = New List(Of Decimal)

    Public Property CategoryNames As List(Of String) = New List(Of String)
    Public Property CategoryValues As List(Of Decimal) = New List(Of Decimal)

    Public Property RecentActivity As List(Of AuditLogEntry) = New List(Of AuditLogEntry)
    Public Property Attention As List(Of AttentionItem) = New List(Of AttentionItem)
    Public Property PosForApprovalCount As Integer
    Public Property LowStockCount As Integer
    Public Property OutOfStockCount As Integer
    Public Property DamagedCount As Integer
End Class

''' <summary>A row of audit_logs with the user's name.</summary>
Public NotInheritable Class AuditLogEntry
    Public Property LogId As Long
    Public Property UserId As Integer?
    Public Property Username As String
    Public Property FullName As String
    Public Property [Module] As String = ""
    Public Property Action As String = ""
    Public Property Details As String = ""
    Public Property CreatedAt As DateTime

    ''' <summary>The user's full name, or "System" when the row has no user (failed logins of unknown names).</summary>
    Public ReadOnly Property UserText As String
        Get
            Return If(String.IsNullOrEmpty(FullName), If(String.IsNullOrEmpty(Username), "System", Username), FullName)
        End Get
    End Property

    ''' <summary>"MS" for Maria Santos; "" for System rows.</summary>
    Public ReadOnly Property Initials As String
        Get
            If Not UserId.HasValue Then Return ""
            Return New AppUser With {.FullName = If(FullName, ""), .Username = If(Username, "?")}.Initials
        End Get
    End Property

    ''' <summary>One line for grids: details without line breaks.</summary>
    Public ReadOnly Property DetailsLine As String
        Get
            Return If(Details, "").Replace(vbCrLf, " ").Replace(vbLf, " ").Replace(vbCr, " ")
        End Get
    End Property
End Class

''' <summary>Filters of the Audit log page.</summary>
Public NotInheritable Class AuditLogFilter
    Public Property FromDate As DateTime?
    ''' <summary>Inclusive day.</summary>
    Public Property ToDate As DateTime?
    Public Property UserId As Integer?
    ''' <summary>Rows without a user (System) only.</summary>
    Public Property SystemOnly As Boolean
    Public Property [Module] As String
    Public Property Search As String
End Class

''' <summary>One page of audit rows and the total that matches the filter.</summary>
Public NotInheritable Class AuditLogPage
    Public Property Rows As List(Of AuditLogEntry) = New List(Of AuditLogEntry)
    Public Property Total As Integer
    Public Property Offset As Integer
    Public Property PageSize As Integer
End Class

''' <summary>A user for the Users page: the account plus whether an Admin PIN is set.</summary>
Public NotInheritable Class UserListItem
    Inherits AppUser

    Public Property HasAdminPin As Boolean

    Public ReadOnly Property StatusText As String
        Get
            Return If(IsActive, "Active", "Inactive")
        End Get
    End Property

    Public ReadOnly Property PinText As String
        Get
            If Role <> UserRole.Admin Then Return ""
            Return If(HasAdminPin, "Set", "Not set")
        End Get
    End Property

    Public ReadOnly Property LastLoginText As String
        Get
            Return If(LastLogin.HasValue, LastLogin.Value.ToString("MMM d, yyyy h:mm tt", CultureInfo.InvariantCulture), "Never")
        End Get
    End Property

    Public ReadOnly Property IsSelf As Boolean
        Get
            Return Session.IsLoggedIn AndAlso Session.UserId = UserId
        End Get
    End Property
End Class

''' <summary>How the Settings page edits a value.</summary>
Public Enum SettingKind
    Text = 0
    MultiLine = 1
    [Boolean] = 2
    [Decimal] = 3
    Choice = 4
    Folder = 5
End Enum

''' <summary>One key of the settings table as the Settings page shows it. Keys the app does not know are shown as Text.</summary>
Public NotInheritable Class SettingDefinition
    Public Property Key As String = ""
    Public Property Group As String = ""
    Public Property Label As String = ""
    Public Property Help As String = ""
    Public Property Kind As SettingKind = SettingKind.Text
    Public Property MaxLength As Integer = 500
    Public Property Required As Boolean
    Public Property MinValue As Decimal
    Public Property MaxValue As Decimal = 999999D
    ''' <summary>Choice: the values allowed.</summary>
    Public Property Options As String() = {}
    ''' <summary>The value now (from the settings table, or the default when the row is missing).</summary>
    Public Property Value As String = ""
    Public Property DefaultValue As String = ""
End Class

''' <summary>What an Approvals row is: decides the service call and the dialog's lines.</summary>
Public Enum ApprovalKind
    PurchaseRequest = 0
    PurchaseOrder = 1
    StockAdjustment = 2
    ''' <summary>Sale voids: already authorized with an Admin PIN at the counter, listed for review only.</summary>
    SaleVoid = 3
End Enum

''' <summary>One item waiting for an Admin decision, as the Approvals page lists it.</summary>
Public NotInheritable Class ApprovalItem
    Public Property Kind As ApprovalKind
    Public Property Id As Integer
    ''' <summary>"PR-2026-0007", "PO-2026-0012", "ADJ #41".</summary>
    Public Property DocumentNo As String = ""
    ''' <summary>Supplier, product or source: "Low stock · 3 items".</summary>
    Public Property Subject As String = ""
    Public Property RequestedBy As String = ""
    Public Property RequestedAt As DateTime
    ''' <summary>Peso value (PR estimate, PO total, adjustment at cost); Nothing when it does not apply.</summary>
    Public Property Amount As Decimal?
    Public Property Remarks As String = ""
    Public Property StatusText As String = ""

    Public ReadOnly Property AgeText As String
        Get
            Return UiHelpers.TimeAgo(RequestedAt)
        End Get
    End Property
End Class

''' <summary>One line of the approval dialog.</summary>
Public NotInheritable Class ApprovalLine
    Public Property Product As String = ""
    Public Property Qty As String = ""
    Public Property Detail As String = ""
    Public Property Amount As String = ""
End Class

''' <summary>Everything the approval dialog shows about one item.</summary>
Public NotInheritable Class ApprovalDetails
    Public Property Item As ApprovalItem
    ''' <summary>Label/value pairs: "Supplier" → "Cagayan Builders", "Expected" → "Dec 14".</summary>
    Public Property Facts As List(Of KeyValuePair(Of String, String)) = New List(Of KeyValuePair(Of String, String))
    Public Property Lines As List(Of ApprovalLine) = New List(Of ApprovalLine)
    ''' <summary>A warning to show above the buttons ("Approving takes stock below zero"), or "".</summary>
    Public Property Warning As String = ""
End Class

''' <summary>A .sql backup in the backup folder.</summary>
Public NotInheritable Class BackupFile
    Public Property FullPath As String = ""
    Public Property Name As String = ""
    Public Property CreatedAt As DateTime
    Public Property SizeBytes As Long

    Public ReadOnly Property SizeText As String
        Get
            If SizeBytes >= 1048576L Then Return (SizeBytes / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture) & " MB"
            Return Math.Max(1L, SizeBytes \ 1024L).ToString("#,##0", CultureInfo.InvariantCulture) & " KB"
        End Get
    End Property
End Class
