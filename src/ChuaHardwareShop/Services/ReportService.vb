Option Strict On
Option Explicit On

Imports System.Globalization
Imports System.IO
Imports System.Text

''' <summary>Pick lists for a report's filter panel (only the ones the report uses are filled).</summary>
Public NotInheritable Class ReportLookups
    Public Property Cashiers As New List(Of LookupItem)
    Public Property Categories As New List(Of LookupItem)
    Public Property Products As New List(Of LookupItem)
    Public Property Suppliers As New List(Of LookupItem)
    Public Property Users As New List(Of LookupItem)
End Class

''' <summary>
''' Runs the reports of Plan.md section 9 (Phase 7): checks access, runs the report's query (<see cref="ReportRepository"/>),
''' adds the computed columns (period labels, shares, average sale), puts enum values into words, computes the totals row
''' and fills the header (store, title, date range, printed by / at). Also writes the CSV export and the audit entries for
''' printing and exporting. Reading a report changes nothing and is not logged.
''' </summary>
Public Class ReportService

    Private Shared ReadOnly Inv As CultureInfo = CultureInfo.InvariantCulture
    Private ReadOnly _repo As New ReportRepository()

#Region "Access"

    ''' <summary>The reports the signed-in user may open: those of <paramref name="m"/>, or of every module they can open.</summary>
    Public Shared Function Available(m As AppModule?) As IReadOnlyList(Of ReportDefinition)
        Return ReportCatalog.All.Where(Function(r) (Not m.HasValue OrElse r.Module = m.Value) AndAlso CanOpen(r)).ToList().AsReadOnly()
    End Function

    Public Shared Function CanOpen(def As ReportDefinition) As Boolean
        Return def IsNot Nothing AndAlso Session.HasAccess(def.Module)
    End Function

    ''' <summary>
    ''' True when the user sees only their own POS numbers: a cashier's POS reports are always filtered to that cashier
    ''' (the same scope as the POS dashboard and End of day).
    ''' </summary>
    Public Shared Function IsCashierScoped(def As ReportDefinition) As Boolean
        Return def IsNot Nothing AndAlso def.Module = AppModule.POS AndAlso Session.IsLoggedIn AndAlso Session.Role = UserRole.Cashier
    End Function

    Private Shared Sub RequireAccess(def As ReportDefinition)
        If def Is Nothing Then Throw New ArgumentNullException(NameOf(def))
        If Not CanOpen(def) Then Throw New UnauthorizedAccessException("Your role cannot open the " & def.Title & " report.")
    End Sub

#End Region

#Region "Lookups"

    ''' <summary>The pick lists <paramref name="def"/>'s filters need.</summary>
    Public Function GetLookups(def As ReportDefinition) As ReportLookups
        RequireAccess(def)
        Dim result As New ReportLookups()
        If def.Has(ReportFilters.Cashier) Then result.Cashiers = New SaleRepository().GetCashierLookups()
        If def.Has(ReportFilters.Category) Then result.Categories = _repo.GetCategoryLookups()
        If def.Has(ReportFilters.Product) Then result.Products = _repo.GetProductLookups()
        If def.Has(ReportFilters.Supplier) Then result.Suppliers = _repo.GetSupplierLookups()
        If def.Has(ReportFilters.User) Then
            result.Users = New UserRepository().GetList(Nothing, True).
                OrderBy(Function(u) u.FullName).
                Select(Function(u) New LookupItem(u.UserId, u.FullName & " (" & u.Username & ")")).ToList()
        End If
        Return result
    End Function

#End Region

#Region "Run"

    ''' <summary>Runs <paramref name="def"/> with <paramref name="filter"/> (not changed; a copy is used).</summary>
    Public Function Run(def As ReportDefinition, filter As ReportFilter) As ReportResult
        RequireAccess(def)
        If filter Is Nothing Then Throw New ArgumentNullException(NameOf(filter))
        Dim f = filter.Clone()
        If f.FromDate.Date > f.ToDate.Date Then
            Dim t = f.FromDate
            f.FromDate = f.ToDate
            f.ToDate = t
        End If
        f.FromDate = f.FromDate.Date
        f.ToDate = f.ToDate.Date
        If IsCashierScoped(def) Then f.CashierId = Session.UserId

        Dim data As DataTable
        Select Case def.Key
            Case ReportCatalog.SalesSummary
                data = _repo.GetSalesSummary(f)
                AddSalesPeriods(data, f)
            Case ReportCatalog.SalesByProduct
                data = _repo.GetSalesByProduct(f)
                AddShare(data, "amount")
            Case ReportCatalog.VoidsReturns
                data = _repo.GetVoidsAndReturns(f)
            Case ReportCatalog.InventoryValuation
                data = _repo.GetInventoryValuation(f)
            Case ReportCatalog.StockLedger
                data = _repo.GetStockLedger(f)
                Relabel(data, "movement_type", Function(v) MovementTypeName(ParseMovementType(v)))
            Case ReportCatalog.LowStock
                data = _repo.GetLowStock(f)
            Case ReportCatalog.DamagedStock
                data = _repo.GetDamagedStock(f)
                Relabel(data, "source", AddressOf Words)
                Relabel(data, "status", AddressOf Words)
            Case ReportCatalog.PurchaseOrders
                data = _repo.GetPurchaseOrders(f)
                Relabel(data, "status", AddressOf Words)
            Case ReportCatalog.SupplierSummary
                data = _repo.GetSupplierSummary(f)
                AddShare(data, "received_value")
            Case ReportCatalog.AuditTrail
                data = _repo.GetAuditTrail(f)
            Case Else
                Throw New ArgumentException("Unknown report """ & def.Key & """.", NameOf(def))
        End Select

        Dim now = DateTime.Now
        Dim result As New ReportResult With {
            .Definition = def, .Filter = f, .Data = data,
            .Title = TitleFor(def, f),
            .DateRangeText = If(def.Has(ReportFilters.DateRange), DescribeRange(f.FromDate, f.ToDate),
                                "As of " & now.ToString("MMM d, yyyy h:mm tt", Inv)),
            .StoreName = AppSettings.StoreName,
            .StoreAddress = AppSettings.StoreAddress,
            .StoreTin = AppSettings.Tin,
            .PrintedBy = If(Session.CurrentUser Is Nothing, "", Session.CurrentUser.FullName),
            .PrintedAt = now,
            .AccentHex = ToHex(Theme.Palette(def.Module).Accent)
        }
        For Each c In def.Columns
            If c.Total IsNot Nothing Then result.Totals(c.Field) = c.Total(data)
        Next
        Return result
    End Function

    ''' <summary>"Daily sales report" for the sales summary; the catalog title otherwise.</summary>
    Private Shared Function TitleFor(def As ReportDefinition, f As ReportFilter) As String
        If def.Key <> ReportCatalog.SalesSummary Then Return def.Title
        Select Case f.Grouping
            Case SalesGrouping.Weekly : Return "Weekly sales report"
            Case SalesGrouping.Monthly : Return "Monthly sales report"
            Case Else : Return "Daily sales report"
        End Select
    End Function

    ''' <summary>"Thursday, Dec 10, 2026", "Dec 1 – Dec 10, 2026" or "Dec 28, 2025 – Jan 3, 2026".</summary>
    Public Shared Function DescribeRange(fromDate As DateTime, toDate As DateTime) As String
        If fromDate.Date = toDate.Date Then Return fromDate.ToString("dddd, MMM d, yyyy", Inv)
        If fromDate.Year = toDate.Year Then
            Return fromDate.ToString("MMM d", Inv) & " – " & toDate.ToString("MMM d, yyyy", Inv)
        End If
        Return fromDate.ToString("MMM d, yyyy", Inv) & " – " & toDate.ToString("MMM d, yyyy", Inv)
    End Function

    ''' <summary>
    ''' Adds "period" (the row's label) and "avg_sale" to the sales summary. A week or month cut by the date range shows only
    ''' the days it covers, so the labels never claim days that were not counted.
    ''' </summary>
    Private Shared Sub AddSalesPeriods(data As DataTable, f As ReportFilter)
        data.Columns.Add("period", GetType(String))
        data.Columns.Add("avg_sale", GetType(Decimal))
        For Each row As DataRow In data.Rows
            Dim start = Convert.ToDateTime(row("period_start"), Inv).Date
            Dim label As String
            Select Case f.Grouping
                Case SalesGrouping.Weekly
                    Dim first = If(start < f.FromDate, f.FromDate, start)
                    Dim last = If(start.AddDays(6) > f.ToDate, f.ToDate, start.AddDays(6))
                    label = If(first = last, first.ToString("ddd, MMM d, yyyy", Inv), DescribeRange(first, last))
                Case SalesGrouping.Monthly
                    Dim monthEnd = start.AddMonths(1).AddDays(-1)
                    Dim first = If(start < f.FromDate, f.FromDate, start)
                    Dim last = If(monthEnd > f.ToDate, f.ToDate, monthEnd)
                    label = If(first = start AndAlso last = monthEnd, start.ToString("MMMM yyyy", Inv), DescribeRange(first, last))
                Case Else
                    label = start.ToString("ddd, MMM d, yyyy", Inv)
            End Select
            row("period") = label
            Dim tx = Convert.ToDecimal(row("transactions"), Inv)
            row("avg_sale") = If(tx = 0D, 0D, Math.Round(Convert.ToDecimal(row("net_sales"), Inv) / tx, 2))
        Next
    End Sub

    ''' <summary>Adds "share": each row's part of the column total (0.125 = 12.5 %).</summary>
    Private Shared Sub AddShare(data As DataTable, field As String)
        data.Columns.Add("share", GetType(Decimal))
        Dim total = ReportMath.Sum(data, field)
        For Each row As DataRow In data.Rows
            Dim value = If(row.IsNull(field), 0D, Convert.ToDecimal(row(field), Inv))
            row("share") = If(total = 0D, 0D, value / total)
        Next
    End Sub

    ''' <summary>Replaces the database values of a text column with words for people.</summary>
    Private Shared Sub Relabel(data As DataTable, field As String, toText As Func(Of String, String))
        Dim column = data.Columns(field)
        column.ReadOnly = False
        If column.MaxLength > 0 Then column.MaxLength = -1
        For Each row As DataRow In data.Rows
            If Not row.IsNull(field) Then row(field) = toText(Convert.ToString(row(field), Inv))
        Next
    End Sub

    ''' <summary>"ReturnedToSupplier" -> "Returned to supplier", "ForApproval" -> "For approval".</summary>
    Public Shared Function Words(value As String) As String
        If String.IsNullOrEmpty(value) Then Return ""
        Dim sb As New StringBuilder(value.Length + 4)
        For i = 0 To value.Length - 1
            Dim ch = value(i)
            If i > 0 AndAlso Char.IsUpper(ch) Then
                sb.Append(" "c).Append(Char.ToLowerInvariant(ch))
            Else
                sb.Append(ch)
            End If
        Next
        Return sb.ToString()
    End Function

    Private Shared Function ToHex(c As Color) As String
        Return "#" & c.R.ToString("X2", Inv) & c.G.ToString("X2", Inv) & c.B.ToString("X2", Inv)
    End Function

#End Region

#Region "Export"

    ''' <summary>"Daily sales report 2026-12-01 to 2026-12-10" (no characters Windows forbids in file names).</summary>
    Public Shared Function SuggestedFileName(result As ReportResult) As String
        Dim name = result.Title
        If result.Definition.Has(ReportFilters.DateRange) Then
            name &= " " & result.Filter.FromDate.ToString("yyyy-MM-dd", Inv)
            If result.Filter.ToDate <> result.Filter.FromDate Then name &= " to " & result.Filter.ToDate.ToString("yyyy-MM-dd", Inv)
        Else
            name &= " " & result.PrintedAt.ToString("yyyy-MM-dd", Inv)
        End If
        For Each bad In Path.GetInvalidFileNameChars()
            name = name.Replace(bad, "-"c)
        Next
        Return name
    End Function

    ''' <summary>
    ''' The report as CSV: a header row, one line per row and a totals row. Numbers are plain (1234.50) so Excel can add them
    ''' up; peso columns say "(₱)" in the header. Dates are yyyy-MM-dd [HH:mm].
    ''' </summary>
    Public Shared Function ToCsv(result As ReportResult) As String
        Dim cols = result.Definition.Columns
        Dim sb As New StringBuilder()
        sb.AppendLine(String.Join(",", cols.Select(Function(c) CsvField(CaptionFor(c)))))
        For Each row As DataRow In result.Data.Rows
            sb.AppendLine(String.Join(",", cols.Select(Function(c) CsvField(FormatCsv(If(row.Table.Columns.Contains(c.Field), row(c.Field), Nothing), c)))))
        Next
        Dim totals As New List(Of String)
        For i = 0 To cols.Count - 1
            Dim c = cols(i)
            Dim value As Object = Nothing
            If i = 0 Then
                totals.Add(CsvField("Total (" & result.RowCount.ToString("#,##0", Inv) & If(result.RowCount = 1, " row)", " rows)")))
            ElseIf result.Totals.TryGetValue(c.Field, value) Then
                totals.Add(CsvField(FormatCsv(value, c)))
            Else
                totals.Add("")
            End If
        Next
        sb.AppendLine(String.Join(",", totals))
        Return sb.ToString()
    End Function

    ''' <summary>Writes <see cref="ToCsv"/> as UTF-8 with a byte order mark, so Excel shows ₱ and ñ correctly.</summary>
    Public Sub ExportCsv(result As ReportResult, path As String)
        File.WriteAllText(path, ToCsv(result), New UTF8Encoding(encoderShouldEmitUTF8Identifier:=True))
        LogOutput(result, "Export Report", "to CSV: " & IO.Path.GetFileName(path))
    End Sub

    ''' <summary>Saves an already rendered PDF and logs it.</summary>
    Public Sub SavePdf(result As ReportResult, pdf As Byte(), path As String)
        File.WriteAllBytes(path, pdf)
        LogOutput(result, "Export Report", "to PDF: " & IO.Path.GetFileName(path))
    End Sub

    ''' <summary>Logs that the report was sent to a printer.</summary>
    Public Sub LogPrinted(result As ReportResult)
        LogOutput(result, "Print Report", "printed")
    End Sub

    Private Shared Sub LogOutput(result As ReportResult, action As String, what As String)
        Dim details = result.Title & " (" & result.DateRangeText & If(String.IsNullOrEmpty(result.Filter.Summary), "", "; " & result.Filter.Summary) &
                      ") " & what & ", " & result.RowCount.ToString("#,##0", Inv) & If(result.RowCount = 1, " row", " rows")
        AuditLogger.Log(result.Definition.Module, action, details)
    End Sub

    Private Shared Function CaptionFor(c As ReportColumn) As String
        Select Case c.Kind
            Case ReportColumnKind.Peso : Return c.Caption & " (" & UiHelpers.PesoSign & ")"
            Case Else : Return c.Caption
        End Select
    End Function

    Private Shared Function FormatCsv(value As Object, c As ReportColumn) As String
        If value Is Nothing OrElse TypeOf value Is DBNull Then Return ""
        Select Case c.Kind
            Case ReportColumnKind.Date : Return Convert.ToDateTime(value, Inv).ToString("yyyy-MM-dd", Inv)
            Case ReportColumnKind.DateTime : Return Convert.ToDateTime(value, Inv).ToString("yyyy-MM-dd HH:mm", Inv)
            Case ReportColumnKind.Integer : Return Convert.ToDecimal(value, Inv).ToString("0", Inv)
            Case ReportColumnKind.Quantity : Return Convert.ToDecimal(value, Inv).ToString("0.###", Inv)
            Case ReportColumnKind.Peso : Return Math.Round(Convert.ToDecimal(value, Inv), 2, MidpointRounding.AwayFromZero).ToString("0.00", Inv)
            Case ReportColumnKind.Percent : Return (Convert.ToDecimal(value, Inv) * 100D).ToString("0.0", Inv) & "%"
            Case Else
                Dim text = Convert.ToString(value, Inv)
                ' A cell that starts like a formula would run in Excel: make it plain text.
                If text.Length > 0 AndAlso "=+-@".IndexOf(text(0)) >= 0 Then text = "'" & text
                Return text
        End Select
    End Function

    Private Shared Function CsvField(text As String) As String
        If text Is Nothing Then Return ""
        If text.IndexOfAny({","c, """"c, ControlChars.Cr, ControlChars.Lf}) >= 0 OrElse text <> text.Trim() Then
            Return """" & text.Replace("""", """""") & """"
        End If
        Return text
    End Function

#End Region

End Class
