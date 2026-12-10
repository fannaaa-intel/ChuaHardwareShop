Option Strict On
Option Explicit On

''' <summary>Which filters a report shows on its filter panel (Plan.md section 9).</summary>
<Flags>
Public Enum ReportFilters
    None = 0
    DateRange = 1
    Cashier = 2
    PaymentMethod = 4
    Grouping = 8
    Category = 16
    Product = 32
    MovementType = 64
    DamageStatus = 128
    Supplier = 256
    PoStatus = 512
    User = 1024
    AuditModule = 2048
End Enum

''' <summary>How the sales report adds up its rows: one row per day, week (Monday to Sunday) or month.</summary>
Public Enum SalesGrouping
    Daily = 0
    Weekly = 1
    Monthly = 2
End Enum

''' <summary>How a report column is formatted in the CSV export (the RDLC layout formats its own copy).</summary>
Public Enum ReportColumnKind
    Text = 0
    [Date] = 1
    DateTime = 2
    [Integer] = 3
    Quantity = 4
    Peso = 5
    Percent = 6
End Enum

''' <summary>One column of a report: the query's column alias, its caption and its format.</summary>
Public NotInheritable Class ReportColumn

    Public Sub New(field As String, caption As String, Optional kind As ReportColumnKind = ReportColumnKind.Text,
                   Optional total As Func(Of DataTable, Object) = Nothing)
        Me.Field = field
        Me.Caption = caption
        Me.Kind = kind
        Me.Total = total
    End Sub

    Public ReadOnly Property Field As String
    Public ReadOnly Property Caption As String
    Public ReadOnly Property Kind As ReportColumnKind

    ''' <summary>The value of the totals row for this column (Nothing = blank).</summary>
    Public ReadOnly Property Total As Func(Of DataTable, Object)

    ''' <summary>A column whose totals row is the sum of its values.</summary>
    Public Shared Function Summed(field As String, caption As String, kind As ReportColumnKind) As ReportColumn
        Return New ReportColumn(field, caption, kind, Function(t) ReportMath.Sum(t, field))
    End Function

End Class

''' <summary>A report: where it belongs, what it looks like in the catalog, its filters, RDLC layout and columns.</summary>
Public NotInheritable Class ReportDefinition

    ''' <summary>"pos.sales", "inventory.valuation" ...</summary>
    Public Property Key As String = ""
    Public Property [Module] As AppModule
    Public Property Title As String = ""
    Public Property Description As String = ""
    Public Property Icon As String = ""

    ''' <summary>Name of the layout in Reports\ without ".rdlc", e.g. "SalesSummary".</summary>
    Public Property Layout As String = ""

    Public Property Filters As ReportFilters

    ''' <summary>The columns of the CSV export, in order (same fields as the RDLC layout).</summary>
    Public Property Columns As New List(Of ReportColumn)

    ''' <summary>The column the dashboards compare with (its total is shown after Preview), e.g. "net_sales".</summary>
    Public Property KeyTotalField As String

    Public Function Has(filter As ReportFilters) As Boolean
        Return (Filters And filter) = filter
    End Function

End Class

''' <summary>The filter values of one report run. Unused filters are left at Nothing.</summary>
Public NotInheritable Class ReportFilter

    ''' <summary>First day of the range (the time part is ignored).</summary>
    Public Property FromDate As DateTime = DateTime.Today

    ''' <summary>Last day of the range, inclusive: the whole day counts.</summary>
    Public Property ToDate As DateTime = DateTime.Today

    Public Property CashierId As Integer?
    ''' <summary>"Cash", "GCash", "Maya", "Card" or Nothing for all.</summary>
    Public Property PaymentMethod As String
    Public Property Grouping As SalesGrouping
    Public Property CategoryId As Integer?
    Public Property ProductId As Integer?
    ''' <summary>stock_movements.movement_type ("SALE", "RECEIVE" ...) or Nothing for all.</summary>
    Public Property MovementType As String
    ''' <summary>damaged_stock.status ("Reported" ...) or Nothing for all.</summary>
    Public Property DamageStatus As String
    Public Property SupplierId As Integer?
    ''' <summary>purchase_orders.status ("ForApproval" ...) or Nothing for all.</summary>
    Public Property PoStatus As String
    Public Property UserId As Integer?
    ''' <summary>Audit trail: only entries with no user (system events, failed logins).</summary>
    Public Property SystemOnly As Boolean
    ''' <summary>audit_logs.module or Nothing for all.</summary>
    Public Property AuditModule As String

    ''' <summary>The filters in words for the report header: "Cashier: Maria Santos · Payment: All methods".</summary>
    Public Property Summary As String = ""

    ''' <summary>Start of the first day (inclusive).</summary>
    Public ReadOnly Property FromTime As DateTime
        Get
            Return FromDate.Date
        End Get
    End Property

    ''' <summary>Start of the day after the last day (exclusive), so the last day counts in full.</summary>
    Public ReadOnly Property ToTimeExclusive As DateTime
        Get
            Return ToDate.Date.AddDays(1)
        End Get
    End Property

    Public Function Clone() As ReportFilter
        Return DirectCast(MemberwiseClone(), ReportFilter)
    End Function

End Class

''' <summary>A report that has run: its rows plus everything its header and footer print.</summary>
Public NotInheritable Class ReportResult

    Public Property Definition As ReportDefinition
    Public Property Filter As ReportFilter
    Public Property Data As DataTable

    ''' <summary>"Daily sales report" (may differ from the catalog title).</summary>
    Public Property Title As String = ""
    ''' <summary>"Dec 1 – Dec 10, 2026", or "As of Dec 10, 2026 3:15 PM" for a snapshot report.</summary>
    Public Property DateRangeText As String = ""
    Public Property StoreName As String = ""
    Public Property StoreAddress As String = ""
    Public Property StoreTin As String = ""
    Public Property PrintedBy As String = ""
    Public Property PrintedAt As DateTime
    ''' <summary>The module accent ("#059669") for the header line.</summary>
    Public Property AccentHex As String = ""

    ''' <summary>The totals row (by field), as computed by the columns' Total functions.</summary>
    Public Property Totals As New Dictionary(Of String, Object)(StringComparer.OrdinalIgnoreCase)

    Public ReadOnly Property RowCount As Integer
        Get
            Return If(Data Is Nothing, 0, Data.Rows.Count)
        End Get
    End Property

    ''' <summary>The total of <see cref="ReportDefinition.KeyTotalField"/>, or Nothing when the report has none.</summary>
    Public ReadOnly Property KeyTotal As Decimal?
        Get
            Dim field = Definition.KeyTotalField
            Dim value As Object = Nothing
            If String.IsNullOrEmpty(field) OrElse Not Totals.TryGetValue(field, value) OrElse value Is Nothing Then Return Nothing
            Return Convert.ToDecimal(value, Globalization.CultureInfo.InvariantCulture)
        End Get
    End Property

End Class

''' <summary>Totals over report tables (NULLs count as zero).</summary>
Public Module ReportMath

    Public Function Sum(table As DataTable, field As String) As Decimal
        If table Is Nothing OrElse Not table.Columns.Contains(field) Then Return 0D
        Dim total = 0D
        For Each row As DataRow In table.Rows
            If Not row.IsNull(field) Then total += Convert.ToDecimal(row(field), Globalization.CultureInfo.InvariantCulture)
        Next
        Return total
    End Function

    Public Function CountWhere(table As DataTable, field As String, value As String) As Integer
        If table Is Nothing OrElse Not table.Columns.Contains(field) Then Return 0
        Return table.Rows.Cast(Of DataRow)().Count(
            Function(r) String.Equals(Convert.ToString(r(field), Globalization.CultureInfo.InvariantCulture), value, StringComparison.Ordinal))
    End Function

End Module
