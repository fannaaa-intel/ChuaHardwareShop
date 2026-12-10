Option Strict On
Option Explicit On

''' <summary>
''' POS dashboard (Plan.md 7.1, POS row): My sales today, My transactions, Average sale, Returns today;
''' Sales per hour today (column); Payment methods (doughnut); Last 10 sales and Top products today.
''' The header's accent button "New sale (F1)" is the one primary action. Everything is "today", so the
''' date-range chips are not shown. Data comes from <see cref="DashboardService"/> on a worker thread.
''' </summary>
Public Class ucPosDashboard
    Inherits PageBase

    Private ReadOnly _service As New DashboardService()
    Private ReadOnly _layout As DashboardLayout
    Private ReadOnly _kpiSales As New KpiCard With {.Label = "My sales today", .Icon = Icons.PosModule, .ValueFormat = KpiValueFormat.Peso}
    Private ReadOnly _kpiTx As New KpiCard With {.Label = "My transactions", .Icon = Icons.Cart}
    Private ReadOnly _kpiAvg As New KpiCard With {.Label = "Average sale", .Icon = Icons.Chart, .ValueFormat = KpiValueFormat.Peso}
    Private ReadOnly _kpiReturns As New KpiCard With {.Label = "Returns today", .Icon = Icons.Undo, .HigherIsBetter = False}
    Private ReadOnly _hourly As New ChartCard With {.Title = "Sales per hour", .Subtitle = "Today · your completed sales"}
    Private ReadOnly _payments As New ChartCard With {.Title = "Payment methods", .Subtitle = "Today · your sales"}
    Private ReadOnly _lastSales As New TableCard With {.Title = "Last 10 sales", .Subtitle = "Your most recent invoices"}
    Private ReadOnly _topProducts As New ListCard With {.Title = "Top products today", .Subtitle = "All cashiers, net of returns"}
    Private ReadOnly _btnNewSale As New Button With {.Text = "New sale  (F1)", .Height = 38, .Width = 150, .Margin = New Padding(0, 0, 8, 0)}
    Private ReadOnly _autoRefresh As New Timer With {.Interval = 60000}
    Private _loadVersion As Integer
    Private _loadedOnce As Boolean

    Public Sub New()
        SuspendLayout()
        _layout = DashboardLayout.Build(Me)
        _layout.SetKpis(_kpiSales, _kpiTx, _kpiAvg, _kpiReturns)
        _layout.SetMainRow(_hourly, _payments)
        _layout.SetBottomRow(_lastSales, _topProducts)

        ' POS figures are always "today": the accent button takes the place of the range chips.
        _layout.RangeChips.Visible = False
        UiHelpers.StyleAccentButton(_btnNewSale)
        _btnNewSale.Height = 38
        _layout.HeaderActions.Controls.Add(_btnNewSale)
        _layout.HeaderActions.Controls.SetChildIndex(_btnNewSale, 0)

        Dim g = _lastSales.Grid
        g.AutoGenerateColumns = False
        UiHelpers.AddColumn(g, "SaleDate", "When", 105, "MMM d, h:mm tt")
        UiHelpers.AddColumn(g, "InvoiceNo", "Invoice", 135)
        UiHelpers.AddColumn(g, "PaymentText", "Paid by", 55)
        UiHelpers.AddColumn(g, "Total", "Total", 75, "peso", alignRight:=True)
        UiHelpers.AddColumn(g, "StatusText", "Status", 95)
        _lastSales.BadgeColumn = "StatusText"
        _lastSales.EmptyMessage = "No sales yet. Press F1 to start one."
        _topProducts.EmptyMessage = "Nothing sold yet today."
        ResumeLayout(True)

        AddHandler _btnNewSale.Click, Sub(s, e) TryNavigate("pos.newsale")
        AddHandler _layout.RefreshButton.Click, Sub(s, e) StartLoad(quiet:=False)
        AddHandler _autoRefresh.Tick, Sub(s, e) StartLoad(quiet:=True)
        AddHandler _kpiSales.Click, Sub(s, e) TryNavigate("pos.history")
        AddHandler _kpiTx.Click, Sub(s, e) TryNavigate("pos.history")
        AddHandler _kpiAvg.Click, Sub(s, e) TryNavigate("pos.history")
        AddHandler _kpiReturns.Click, Sub(s, e) TryNavigate("pos.returns")
        AddHandler _lastSales.Grid.CellDoubleClick, Sub(s, e) OpenSale(e.RowIndex)
        AddHandler _topProducts.ViewAllClicked, Sub(s, e) TryNavigate("pos.history")
    End Sub

    Protected Overrides Sub OnLoad(e As EventArgs)
        MyBase.OnLoad(e)
        If DesignMode Then Return
        _layout.SetGreeting(If(Session.CurrentUser IsNot Nothing, Session.CurrentUser.FirstName, ""), DateTime.Now)
        StartLoad(quiet:=False)
    End Sub

    Protected Overrides Sub OnVisibleChanged(e As EventArgs)
        MyBase.OnVisibleChanged(e)
        _autoRefresh.Enabled = Visible
    End Sub

    ''' <summary>F1 starts a new sale from the dashboard.</summary>
    Protected Overrides Function ProcessCmdKey(ByRef msg As Message, keyData As Keys) As Boolean
        If keyData = Keys.F1 Then
            TryNavigate("pos.newsale")
            Return True
        End If
        Return MyBase.ProcessCmdKey(msg, keyData)
    End Function

    Private Sub OpenSale(rowIndex As Integer)
        If rowIndex < 0 Then Return
        Dim sale = TryCast(_lastSales.Grid.Rows(rowIndex).DataBoundItem, Sale)
        If sale Is Nothing Then Return
        frmSaleDetails.ShowFor(FindForm(), sale.SaleId)
        StartLoad(quiet:=True)
    End Sub

#Region "Loading"

    Private Async Sub StartLoad(quiet As Boolean)
        If Not Session.IsLoggedIn Then Return
        _loadVersion += 1
        Dim version = _loadVersion
        Dim userId = Session.UserId
        Dim showSkeletons = Not quiet OrElse Not _loadedOnce
        If showSkeletons Then SetLoading(True)

        Dim data As PosDashboardData
        Try
            data = Await Task.Run(Function() _service.GetPosDashboardAsync(userId))
        Catch ex As Exception
            If IsDisposed OrElse version <> _loadVersion Then Return
            If showSkeletons Then SetLoading(False)
            If quiet Then ErrorLog.Write("Dashboard auto-refresh", ex) Else UiHelpers.ShowFailure("The dashboard could not be loaded.", ex)
            Return
        End Try
        If IsDisposed OrElse version <> _loadVersion Then Return

        Fill(data, animate:=Not _loadedOnce)
        _loadedOnce = True
        If showSkeletons Then SetLoading(False)
    End Sub

    Private Sub SetLoading(loading As Boolean)
        For Each k In {_kpiSales, _kpiTx, _kpiAvg, _kpiReturns}
            k.IsLoading = loading
        Next
        _hourly.IsLoading = loading
        _payments.IsLoading = loading
        _lastSales.IsLoading = loading
        _topProducts.IsLoading = loading
    End Sub

    ''' <summary>Percent change, or Nothing when there is nothing to compare with.</summary>
    Private Shared Function Delta(today As Decimal, yesterday As Decimal) As Decimal?
        If yesterday = 0D Then Return Nothing
        Return Math.Round((today - yesterday) / yesterday * 100D, 1)
    End Function

    Private Sub Fill(d As PosDashboardData, animate As Boolean)
        _layout.SetGreeting(If(Session.CurrentUser IsNot Nothing, Session.CurrentUser.FirstName, ""), DateTime.Now)
        _kpiSales.SetValue(d.MySalesToday, animate)
        _kpiSales.Delta = Delta(d.MySalesToday, d.MySalesYesterday)
        _kpiSales.DeltaCaption = "vs this time yesterday"
        _kpiSales.Sparkline = d.SalesLast7Days
        _kpiTx.SetValue(d.MyTransactionsToday, animate)
        _kpiTx.Delta = Delta(d.MyTransactionsToday, d.MyTransactionsYesterday)
        _kpiAvg.SetValue(d.AverageSaleToday, animate)
        _kpiAvg.Delta = Delta(d.AverageSaleToday, d.AverageSaleYesterday)
        _kpiReturns.SetValue(d.ReturnsToday, animate)
        _kpiReturns.Delta = Delta(d.ReturnsToday, d.ReturnsYesterday)
        _kpiReturns.DeltaCaption = If(d.RefundsToday > 0D, UiHelpers.FormatPeso(d.RefundsToday, 0) & " refunded", "vs yesterday")

        _hourly.HideEmpty()
        _hourly.ConfigureColumn(d.HourLabels, d.HourValues, "Sales", True)
        If d.HourValues.All(Function(v) v = 0D) Then _hourly.ShowEmpty("No sales yet today. Press F1 to start one.", "No sales yet")

        _payments.HideEmpty()
        _payments.ConfigureDoughnut(d.PaymentNames, d.PaymentValues, "today", True)
        If d.PaymentValues.Sum() <= 0D Then _payments.ShowEmpty("Payment methods show here after your first sale today.", "No payments")

        _lastSales.SetList(d.LastSales)
        _topProducts.SetRows(d.TopProducts.Select(
            Function(p, i) New ListCardRow With {
                .Icon = Icons.Package,
                .Title = (i + 1).ToString(Globalization.CultureInfo.InvariantCulture) & ". " & p.Name,
                .Subtitle = UiHelpers.FormatQty(p.Qty) & " " & p.Unit & " sold",
                .Value = UiHelpers.FormatPeso(p.Amount),
                .Tag = p.ProductId
            }))
    End Sub

#End Region

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then
            _autoRefresh.Stop()
            _autoRefresh.Dispose()
        End If
        MyBase.Dispose(disposing)
    End Sub

End Class
