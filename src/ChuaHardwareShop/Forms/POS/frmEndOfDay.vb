Option Strict On
Option Explicit On

Imports System.Globalization

''' <summary>
''' End-of-day (X/Z-style) summary per cashier (Plan.md 8.2): sales, discounts, returns, voids, VAT, the payment split
''' and the cash expected in the drawer. A Cashier sees only their own day; an Admin sees every cashier.
''' "Print summary" prints it on the receipt printer and writes an audit row.
''' </summary>
Public Class frmEndOfDay
    Inherits DialogBase

    Private Shared ReadOnly AllCashiers As New LookupItem(0, "All cashiers")

    Private ReadOnly _service As SalesService
    Private ReadOnly _day As New DateTimePicker With {.Format = DateTimePickerFormat.Custom, .CustomFormat = "ddd, MMM d, yyyy", .Width = 190,
                                                      .Font = Theme.FontInput, .Margin = New Padding(0, 12, 12, 0)}
    Private ReadOnly _cashier As New ModernComboBox With {.Width = 220, .Margin = New Padding(0, 4, 0, 0)}
    Private ReadOnly _stats As New TableLayoutPanel With {.Dock = DockStyle.Top, .Height = 84, .ColumnCount = 4, .RowCount = 1, .BackColor = Theme.Card}
    Private ReadOnly _grid As New DataGridView With {.Dock = DockStyle.Fill, .ReadOnly = True}
    Private _summary As EndOfDaySummary
    Private _loadVersion As Integer
    Private _ready As Boolean

    Public Sub New(service As SalesService)
        MyBase.New("End of day", "Sales, returns, voids and the cash expected in each drawer.", New Size(1120, 640), "Print summary")
        _service = service
        CloseButton.Text = "Close"
        _day.MaxDate = DateTime.Today
        _day.Value = DateTime.Today

        Dim top As New FlowLayoutPanel With {.Dock = DockStyle.Top, .Height = 60, .BackColor = Theme.Card, .WrapContents = False, .Padding = New Padding(4, 0, 0, 0)}
        top.Controls.Add(New Label With {.Text = "Day", .AutoSize = True, .Font = Theme.FontLabelSemibold, .ForeColor = Theme.TextSecondary,
                                         .Margin = New Padding(0, 16, 8, 0), .UseMnemonic = False})
        top.Controls.Add(_day)
        top.Controls.Add(New Label With {.Text = "Cashier", .AutoSize = True, .Font = Theme.FontLabelSemibold, .ForeColor = Theme.TextSecondary,
                                         .Margin = New Padding(8, 16, 8, 0), .UseMnemonic = False})
        top.Controls.Add(_cashier)
        Body.Controls.Add(top)
        top.BringToFront()

        For i = 1 To 4
            _stats.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 25))
        Next
        Body.Controls.Add(_stats)
        _stats.BringToFront()

        UiHelpers.StyleGrid(_grid, AppModule.POS)
        _grid.AutoGenerateColumns = False
        _grid.ScrollBars = ScrollBars.Both
        _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
        _grid.DefaultCellStyle.Font = Theme.FontLabel
        _grid.DefaultCellStyle.Padding = New Padding(4, 0, 4, 0)
        _grid.ColumnHeadersDefaultCellStyle.Padding = New Padding(4, 0, 4, 0)
        UiHelpers.AddColumn(_grid, "CashierName", "Cashier", 150)
        UiHelpers.AddColumn(_grid, "Transactions", "Sales", 55, alignRight:=True)
        UiHelpers.AddColumn(_grid, "GrossSales", "Gross", 85, "peso", alignRight:=True)
        UiHelpers.AddColumn(_grid, "Discounts", "Discounts", 75, "peso", alignRight:=True)
        UiHelpers.AddColumn(_grid, "RefundAmount", "Returns", 75, "peso", alignRight:=True)
        UiHelpers.AddColumn(_grid, "NetSales", "Net sales", 90, "peso", alignRight:=True)
        UiHelpers.AddColumn(_grid, "VoidCount", "Voids", 50, alignRight:=True)
        UiHelpers.AddColumn(_grid, "CashSales", "Cash", 85, "peso", alignRight:=True)
        UiHelpers.AddColumn(_grid, "GCashSales", "GCash", 75, "peso", alignRight:=True)
        UiHelpers.AddColumn(_grid, "MayaSales", "Maya", 70, "peso", alignRight:=True)
        UiHelpers.AddColumn(_grid, "CardSales", "Card", 70, "peso", alignRight:=True)
        UiHelpers.AddColumn(_grid, "ExpectedCash", "Cash in drawer", 100, "peso", alignRight:=True)
        Dim host As New Panel With {.Dock = DockStyle.Fill, .Padding = New Padding(4, 8, 4, 0), .BackColor = Theme.Card}
        host.Controls.Add(_grid)
        Body.Controls.Add(host)
        host.BringToFront()

        AddHandler _grid.CellFormatting,
            Sub(s, e)
                If e.RowIndex < 0 OrElse _summary Is Nothing Then Return
                If e.RowIndex = _grid.Rows.Count - 1 AndAlso _summary.Cashiers.Count > 1 Then
                    e.CellStyle.Font = Theme.FontBodySemibold
                    e.CellStyle.BackColor = Theme.Current.AccentTint
                    e.CellStyle.SelectionBackColor = Theme.Current.AccentTint
                End If
            End Sub
        AddHandler _day.ValueChanged, Sub(s, e) LoadSummary()
        AddHandler _cashier.SelectedIndexChanged, Sub(s, e) LoadSummary()
    End Sub

    Protected Overrides Async Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        If Session.IsAdmin Then
            Dim list As List(Of LookupItem)
            Try
                list = Await Task.Run(Function() _service.GetCashierLookups())
            Catch ex As Exception
                UiHelpers.ShowFailure("The cashier list could not be loaded.", ex)
                list = New List(Of LookupItem)()
            End Try
            If IsDisposed Then Return
            Dim items As New List(Of Object) From {AllCashiers}
            items.AddRange(list)
            _cashier.SetItems(items)
        Else
            _cashier.SetItems(New Object() {New LookupItem(Session.UserId, Session.CurrentUser.FullName)})
            _cashier.Enabled = False
        End If
        _ready = True
        LoadSummary()
    End Sub

    Private Async Sub LoadSummary()
        If Not _ready Then Return
        _loadVersion += 1
        Dim version = _loadVersion
        Dim day = _day.Value.Date
        Dim pick = TryCast(_cashier.SelectedItem, LookupItem)
        Dim cashierId = If(pick Is Nothing OrElse pick.Id = 0, CType(Nothing, Integer?), pick.Id)
        UseWaitCursor = True
        Dim summary As EndOfDaySummary
        Try
            summary = Await Task.Run(Function() _service.GetEndOfDay(day, cashierId))
        Catch ex As Exception
            If IsDisposed OrElse version <> _loadVersion Then Return
            UseWaitCursor = False
            UiHelpers.ShowFailure("The summary could not be loaded.", ex)
            Return
        End Try
        If IsDisposed OrElse version <> _loadVersion Then Return
        UseWaitCursor = False
        _summary = summary

        Dim rows As New List(Of CashierDaySummary)(summary.Cashiers)
        If summary.Cashiers.Count > 1 Then rows.Add(summary.Total)
        _grid.DataSource = rows
        _grid.ClearSelection()
        FillStats(summary.Total)
        SaveButton.Enabled = summary.Cashiers.Count > 0
        ErrorText = If(summary.Cashiers.Count = 0, "No sales or returns on this day.", "")
    End Sub

    Private Sub FillStats(t As CashierDaySummary)
        _stats.SuspendLayout()
        _stats.Controls.Clear()
        _stats.Controls.Add(Stat("Net sales", UiHelpers.FormatPeso(t.NetSales),
                                 t.Transactions & " sale(s) · VAT " & UiHelpers.FormatPeso(t.VatAmount) &
                                 If(t.VatExemptSales > 0D, " · exempt " & UiHelpers.FormatPeso(t.VatExemptSales), "") &
                                 If(t.ZeroRatedSales > 0D, " · zero-rated " & UiHelpers.FormatPeso(t.ZeroRatedSales), ""), True), 0, 0)
        _stats.Controls.Add(Stat("Returns", UiHelpers.FormatPeso(t.RefundAmount), t.ReturnCount & " return(s) refunded", False), 1, 0)
        _stats.Controls.Add(Stat("Voided", UiHelpers.FormatPeso(t.VoidAmount), t.VoidCount & " sale(s), not counted", False), 2, 0)
        _stats.Controls.Add(Stat("Cash in drawer", UiHelpers.FormatPeso(t.ExpectedCash), "cash sales − refunds", True), 3, 0)
        _stats.ResumeLayout(True)
    End Sub

    Private Shared Function Stat(caption As String, value As String, note As String, accent As Boolean) As Control
        Dim p As New Panel With {.Dock = DockStyle.Fill, .BackColor = Theme.Card, .Margin = New Padding(4, 4, 4, 4)}
        p.Controls.Add(New Label With {.Text = note, .Dock = DockStyle.Top, .Height = 18, .Font = Theme.FontCaption, .ForeColor = Theme.Muted, .UseMnemonic = False})
        p.Controls.Add(New Label With {.Text = value, .Dock = DockStyle.Top, .Height = 34, .Font = Theme.FontKpi, .UseMnemonic = False,
                                       .ForeColor = If(accent, Theme.Current.Accent, Theme.Ink)})
        p.Controls.Add(New Label With {.Text = caption, .Dock = DockStyle.Top, .Height = 20, .Font = Theme.FontLabel, .ForeColor = Theme.Muted, .UseMnemonic = False})
        Return p
    End Function

    ''' <summary>"Print summary": prints and stays open.</summary>
    Protected Overrides Function PrepareSave() As Action
        If _summary Is Nothing OrElse _summary.Cashiers.Count = 0 Then Return Nothing
        Try
            _service.LogEndOfDayPrinted(_summary)
            If ReceiptPrinter.Print(ReceiptPrinter.BuildEndOfDayLines(_summary), ReceiptPrinter.DefaultPaperMm,
                                    "End of day " & _summary.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), Me) Then
                ErrorText = ""
                Subtitle = "Summary sent to the printer."
            End If
        Catch ex As Exception
            UiHelpers.ShowFailure("The summary could not be printed.", ex)
        End Try
        Return Nothing
    End Function

End Class
