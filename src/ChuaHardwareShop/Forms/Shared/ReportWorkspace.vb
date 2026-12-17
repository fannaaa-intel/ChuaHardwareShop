Option Strict On
Option Explicit On

Imports System.Globalization
Imports System.IO
Imports Microsoft.Reporting.WinForms

''' <summary>
''' One report, opened from a Reports page (Plan.md section 9, Phase 7): a filter panel, then Preview (ReportViewer, print
''' layout), Print, Export PDF and Export CSV. Print and the exports always use the filters on screen: when they changed
''' since the last preview, the report runs again first, so what is printed or saved is what the filters say.
'''
''' Keys: F5 = Preview, Ctrl+P = Print, Esc = back to the report list.
''' </summary>
Public Class ReportWorkspace
    Inherits UserControl
    Implements IThemeable

    Private Shared ReadOnly Inv As CultureInfo = CultureInfo.InvariantCulture
    Private Const FieldHeight As Integer = 72
    Private Const CaptionHeight As Integer = 20

    ''' <summary>The user clicked "All reports" or pressed Esc.</summary>
    Public Event BackRequested As EventHandler

    Private ReadOnly _def As ReportDefinition
    Private ReadOnly _service As New ReportService()

    Private ReadOnly _root As New TableLayoutPanel With {.Dock = DockStyle.Fill, .ColumnCount = 1, .RowCount = 3, .BackColor = Color.Transparent,
                                                         .Padding = New Padding(20, 10, 20, 14)}
    Private ReadOnly _back As New LinkLabel With {.Text = "‹  All reports", .AutoSize = True, .Font = Theme.FontLabelSemibold,
                                                  .LinkBehavior = LinkBehavior.HoverUnderline, .Margin = New Padding(0, 0, 0, 2), .TabIndex = 0}
    Private ReadOnly _title As New Label With {.AutoSize = True, .Font = Theme.FontPageTitle, .ForeColor = Theme.Ink, .UseMnemonic = False,
                                               .Margin = New Padding(0)}
    Private ReadOnly _description As New Label With {.AutoSize = True, .Font = Theme.FontLabel, .ForeColor = Theme.Muted, .UseMnemonic = False,
                                                     .Margin = New Padding(1, 2, 0, 0)}

    Private ReadOnly _filterCard As New ShadowPanel With {.Dock = DockStyle.Fill, .HoverEnabled = False, .Padding = New Padding(16, 8, 16, 10)}
    Private ReadOnly _filterLayout As New TableLayoutPanel With {.Dock = DockStyle.Fill, .ColumnCount = 2, .RowCount = 1, .BackColor = Theme.Card,
                                                                 .Margin = Padding.Empty, .Padding = Padding.Empty}
    Private ReadOnly _fields As New FlowLayoutPanel With {.Dock = DockStyle.Fill, .WrapContents = True, .BackColor = Theme.Card,
                                                          .Margin = Padding.Empty, .Padding = Padding.Empty}
    Private ReadOnly _buttons As New FlowLayoutPanel With {.AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .WrapContents = False,
                                                           .BackColor = Theme.Card, .Margin = Padding.Empty, .Padding = Padding.Empty,
                                                           .Anchor = AnchorStyles.Top Or AnchorStyles.Right}
    Private ReadOnly _btnPreview As Button
    Private ReadOnly _btnPrint As Button
    Private ReadOnly _btnPdf As Button
    Private ReadOnly _btnCsv As Button

    Private ReadOnly _viewerCard As New ShadowPanel With {.Dock = DockStyle.Fill, .HoverEnabled = False, .Padding = New Padding(16, 12, 16, 14)}
    Private ReadOnly _header As New CardHeader With {.Dock = DockStyle.Top}
    Private ReadOnly _viewerHost As New Panel With {.Dock = DockStyle.Fill, .BackColor = Theme.Card}
    Private ReadOnly _viewer As New ReportViewer With {.Dock = DockStyle.Fill, .Visible = False, .ProcessingMode = ProcessingMode.Local}
    Private ReadOnly _empty As New EmptyState With {.Dock = DockStyle.Fill, .Icon = Icons.Reports,
                                                    .Title = "Set the filters, then click Preview",
                                                    .Message = "The report opens here exactly as it prints. Print, PDF and CSV use the same filters."}

    ' Filter controls (Nothing when the report does not use the filter).
    Private _period As ModernComboBox
    Private _from As DateTimePicker
    Private _to As DateTimePicker
    Private _grouping As ModernComboBox
    Private _cashier As ModernComboBox
    Private _payment As ModernComboBox
    Private _category As ModernComboBox
    Private _product As ModernComboBox
    Private _movement As ModernComboBox
    Private _damage As ModernComboBox
    Private _supplier As ModernComboBox
    Private _poStatus As ModernComboBox
    Private _user As ModernComboBox
    Private _module As ModernComboBox

    Private _result As ReportResult
    Private _resultKey As String
    Private _busy As Boolean
    Private _rendered As Boolean
    Private _printWhenRendered As Boolean
    Private _lookupsReady As Boolean
    Private _settingPeriod As Boolean

    Public Sub New(report As ReportDefinition)
        If report Is Nothing Then Throw New ArgumentNullException(NameOf(report))
        _def = report
        SetStyle(ControlStyles.OptimizedDoubleBuffer Or ControlStyles.AllPaintingInWmPaint, True)
        BackColor = Theme.Current.Background
        Font = Theme.FontBody
        ForeColor = Theme.Ink
        AutoScaleMode = AutoScaleMode.None

        SuspendLayout()
        _title.Text = report.Title
        _description.Text = report.Description
        AddHandler _back.LinkClicked, Sub(s, e) RaiseEvent BackRequested(Me, EventArgs.Empty)

        Dim top As New FlowLayoutPanel With {.Dock = DockStyle.Fill, .FlowDirection = FlowDirection.TopDown, .WrapContents = False,
                                             .BackColor = Color.Transparent, .Margin = New Padding(4, 0, 4, 6)}
        top.Controls.Add(_back)
        top.Controls.Add(_title)
        top.Controls.Add(_description)

        _btnPreview = AddAction("Preview", True, AddressOf PreviewClicked)
        _btnPrint = AddAction("Print", False, AddressOf PrintClicked)
        _btnPdf = AddAction("Export PDF", False, AddressOf PdfClicked)
        _btnCsv = AddAction("Export CSV", False, AddressOf CsvClicked)
        BuildFilters()

        _filterLayout.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        _filterLayout.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        _filterLayout.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        _filterLayout.Controls.Add(_fields, 0, 0)
        _filterLayout.Controls.Add(_buttons, 1, 0)
        _filterCard.Controls.Add(_filterLayout)
        AddHandler _filterCard.SizeChanged, Sub(s, e) FitFilterCard()

        _header.Title = report.Title
        _header.Subtitle = "Not run yet"
        _viewer.ShowBackButton = False
        _viewer.ShowExportButton = False
        _viewer.ShowPrintButton = False
        _viewer.ShowRefreshButton = False
        _viewer.ShowStopButton = False
        _viewer.ShowParameterPrompts = False
        _viewer.ShowCredentialPrompts = False
        _viewer.ShowDocumentMapButton = False
        _viewer.BorderStyle = BorderStyle.None
        AddHandler _viewer.RenderingComplete, AddressOf Viewer_RenderingComplete
        _viewerHost.Controls.Add(_viewer)
        _viewerHost.Controls.Add(_empty)
        _viewerCard.Controls.Add(_viewerHost)
        _viewerCard.Controls.Add(_header)

        _root.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        ' Back link + title + description (its last line was cut off at 78).
        _root.RowStyles.Add(New RowStyle(SizeType.Absolute, 88))
        _root.RowStyles.Add(New RowStyle(SizeType.Absolute, FieldHeight + 40))
        _root.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        _root.Controls.Add(top, 0, 0)
        _root.Controls.Add(_filterCard, 0, 1)
        _root.Controls.Add(_viewerCard, 0, 2)
        UiHelpers.EnableDoubleBuffer(_root)
        Controls.Add(_root)
        AutoScroll = True
        ModernScroll.Attach(Me)
        AutoScrollMinSize = New Size(900, 560)
        ResumeLayout(False)
        UpdateButtons()
    End Sub

    Public ReadOnly Property Report As ReportDefinition
        Get
            Return _def
        End Get
    End Property

#Region "Building the filter panel"

    Private Function AddAction(text As String, accent As Boolean, onClick As Action) As Button
        Dim btn As New Button With {.Text = text, .Height = 40, .Margin = New Padding(8, CaptionHeight + 5, 0, 0)}
        btn.Width = Math.Max(92, TextRenderer.MeasureText(text, Theme.FontBodySemibold).Width + 32)
        If accent Then UiHelpers.StyleAccentButton(btn) Else UiHelpers.StyleSecondaryButton(btn)
        AddHandler btn.Click, Sub(s, e) onClick()
        _buttons.Controls.Add(btn)
        Return btn
    End Function

    ''' <summary>A captioned field: the caption above, the control below.</summary>
    Private Sub AddField(caption As String, ctrl As Control, Optional width As Integer = 0)
        Dim w = If(width > 0, width, ctrl.Width)
        Dim panel As New Panel With {.Size = New Size(w, FieldHeight), .Margin = New Padding(0, 0, 12, 0), .BackColor = Theme.Card}
        panel.Controls.Add(New Label With {.Text = caption, .AutoSize = False, .Bounds = New Rectangle(1, 2, w, CaptionHeight - 2),
                                           .Font = Theme.FontLabelSemibold, .ForeColor = Theme.TextSecondary, .UseMnemonic = False})
        ctrl.Width = w
        If TypeOf ctrl Is DateTimePicker Then
            ctrl.Location = New Point(0, CaptionHeight + (50 - ctrl.Height) \ 2)
        Else
            ctrl.Location = New Point(0, CaptionHeight)
        End If
        panel.Controls.Add(ctrl)
        _fields.Controls.Add(panel)
    End Sub

    Private Function AddCombo(caption As String, width As Integer, items As IEnumerable, Optional searchable As Boolean = False) As ModernComboBox
        Dim combo As New ModernComboBox With {.Width = width, .Searchable = searchable}
        combo.SetItems(items)
        AddHandler combo.SelectedIndexChanged, Sub(s, e) FiltersChanged()
        AddField(caption, combo)
        Return combo
    End Function

    Private Function AddDate(caption As String) As DateTimePicker
        Dim dtp As New DateTimePicker With {.Format = DateTimePickerFormat.Custom, .CustomFormat = "MMM d, yyyy", .Width = 136,
                                            .Font = Theme.FontInput, .MaxDate = DateTime.Today.AddYears(1), .MinDate = New DateTime(2000, 1, 1)}
        AddHandler dtp.ValueChanged,
            Sub(s, e)
                If Not _settingPeriod AndAlso _period IsNot Nothing Then
                    _settingPeriod = True
                    _period.SelectWhere(Function(o) DirectCast(o, Choice).Value = "custom")
                    _settingPeriod = False
                End If
                FiltersChanged()
            End Sub
        AddField(caption, dtp)
        Return dtp
    End Function

    Private Sub BuildFilters()
        Dim d = _def
        If d.Has(ReportFilters.DateRange) Then
            _period = AddCombo("Period", 150, PeriodChoices())
            _from = AddDate("From")
            _to = AddDate("To")
            AddHandler _period.SelectedIndexChanged, Sub(s, e) ApplyPeriod()
            Dim defaultPeriod = If(d.Key = ReportCatalog.StockLedger OrElse d.Key = ReportCatalog.AuditTrail, "last7", "month")
            _period.SelectWhere(Function(o) DirectCast(o, Choice).Value = defaultPeriod)
            ApplyPeriod()
        End If
        If d.Has(ReportFilters.Grouping) Then
            _grouping = AddCombo("Show", 130, {New Choice("Per day", "0"), New Choice("Per week", "1"), New Choice("Per month", "2")})
        End If
        If d.Has(ReportFilters.Cashier) Then _cashier = AddCombo("Cashier", 190, {New LookupItem(0, "All cashiers")})
        If d.Has(ReportFilters.PaymentMethod) Then
            _payment = AddCombo("Payment", 140, {New Choice("All methods", Nothing), New Choice("Cash", "Cash"), New Choice("GCash", "GCash"),
                                                 New Choice("Maya", "Maya"), New Choice("Card", "Card")})
        End If
        If d.Has(ReportFilters.Category) Then _category = AddCombo("Category", 220, {New LookupItem(0, "All categories")})
        If d.Has(ReportFilters.Product) Then
            _product = AddCombo("Product", 300, {New LookupItem(0, "All products")}, searchable:=True)
        End If
        If d.Has(ReportFilters.MovementType) Then
            Dim types As New List(Of Choice) From {New Choice("All types", Nothing)}
            For Each t As StockMovementType In [Enum].GetValues(GetType(StockMovementType))
                types.Add(New Choice(MovementTypeName(t), MovementDbValue(t)))
            Next
            _movement = AddCombo("Movement type", 170, types)
        End If
        If d.Has(ReportFilters.DamageStatus) Then
            _damage = AddCombo("Status", 190, {New Choice("All statuses", Nothing), New Choice("Reported", "Reported"),
                                               New Choice("Returned to supplier", "ReturnedToSupplier"), New Choice("Written off", "WrittenOff")})
        End If
        If d.Has(ReportFilters.Supplier) Then _supplier = AddCombo("Supplier", 240, {New LookupItem(0, "All suppliers")})
        If d.Has(ReportFilters.PoStatus) Then
            _poStatus = AddCombo("Status", 180, {New Choice("All statuses", Nothing), New Choice("Draft", "Draft"),
                                                 New Choice("For approval", "ForApproval"), New Choice("Approved", "Approved"),
                                                 New Choice("Partially received", "PartiallyReceived"), New Choice("Received", "Received"),
                                                 New Choice("Cancelled", "Cancelled")})
        End If
        If d.Has(ReportFilters.User) Then _user = AddCombo("User", 230, {New LookupItem(0, "All users"), New LookupItem(-1, "System (no user)")})
        If d.Has(ReportFilters.AuditModule) Then
            _module = AddCombo("Module", 150, {New Choice("All modules", Nothing), New Choice("Admin", "Admin"), New Choice("POS", "POS"),
                                               New Choice("Inventory", "Inventory"), New Choice("Procurement", "Procurement"),
                                               New Choice("System", "System")})
        End If
        _lookupsReady = Not (d.Has(ReportFilters.Cashier) OrElse d.Has(ReportFilters.Category) OrElse d.Has(ReportFilters.Product) OrElse
                             d.Has(ReportFilters.Supplier) OrElse d.Has(ReportFilters.User))
    End Sub

    Private Shared Function PeriodChoices() As List(Of Choice)
        Return New List(Of Choice) From {
            New Choice("Today", "today"), New Choice("Yesterday", "yesterday"), New Choice("This week", "week"),
            New Choice("Last 7 days", "last7"), New Choice("This month", "month"), New Choice("Last month", "lastmonth"),
            New Choice("Last 30 days", "last30"), New Choice("This year", "year"), New Choice("Custom", "custom")
        }
    End Function

    ''' <summary>Sets From / To from the Period choice ("Custom" keeps the dates).</summary>
    Private Sub ApplyPeriod()
        If _settingPeriod OrElse _period Is Nothing Then Return
        Dim choice = TryCast(_period.SelectedItem, Choice)
        If choice Is Nothing OrElse choice.Value = "custom" Then Return
        Dim t = DateTime.Today
        Dim fromDate = t
        Dim toDate = t
        Select Case choice.Value
            Case "yesterday" : fromDate = t.AddDays(-1) : toDate = fromDate
            Case "week" : fromDate = t.AddDays(-((CInt(t.DayOfWeek) + 6) Mod 7))
            Case "last7" : fromDate = t.AddDays(-6)
            Case "month" : fromDate = New DateTime(t.Year, t.Month, 1)
            Case "lastmonth"
                fromDate = New DateTime(t.Year, t.Month, 1).AddMonths(-1)
                toDate = New DateTime(t.Year, t.Month, 1).AddDays(-1)
            Case "last30" : fromDate = t.AddDays(-29)
            Case "year" : fromDate = New DateTime(t.Year, 1, 1)
        End Select
        _settingPeriod = True
        Try
            _from.Value = fromDate
            _to.Value = toDate
        Finally
            _settingPeriod = False
        End Try
        FiltersChanged()
    End Sub

    ''' <summary>Fits the filter card to its fields (they wrap onto more lines on a narrow window).</summary>
    Private Sub FitFilterCard()
        If _root.RowStyles.Count < 2 Then Return
        Dim inner = _filterCard.DisplayRectangle.Width - _filterCard.Padding.Horizontal
        Dim fieldsWidth = Math.Max(200, inner - _buttons.PreferredSize.Width - 8)
        Dim fieldsHeight = _fields.GetPreferredSize(New Size(fieldsWidth, 0)).Height
        Dim needed = Math.Max(fieldsHeight, FieldHeight) + _filterCard.Padding.Vertical + ShadowPanel.ShadowInset.Vertical + 2
        If CInt(_root.RowStyles(1).Height) <> needed Then _root.RowStyles(1).Height = needed
    End Sub

#End Region

#Region "Lookups"

    Protected Overrides Async Sub OnLoad(e As EventArgs)
        MyBase.OnLoad(e)
        If DesignMode OrElse _lookupsReady Then Return
        UpdateButtons()
        Try
            Dim lookups = Await Task.Run(Function() _service.GetLookups(_def))
            If IsDisposed Then Return
            FillLookups(lookups)
        Catch ex As Exception
            If IsDisposed Then Return
            UiHelpers.ShowFailure("The filter lists could not be loaded.", ex)
        End Try
        _lookupsReady = True
        UpdateButtons()
    End Sub

    Private Sub FillLookups(l As ReportLookups)
        If _cashier IsNot Nothing Then
            If ReportService.IsCashierScoped(_def) Then
                ' A cashier sees only their own POS numbers.
                _cashier.SetItems({New LookupItem(Session.UserId, Session.CurrentUser.FullName)})
                _cashier.Enabled = False
            Else
                Dim items As New List(Of Object) From {New LookupItem(0, "All cashiers")}
                items.AddRange(l.Cashiers)
                _cashier.SetItems(items)
            End If
        End If
        If _category IsNot Nothing Then _category.SetItems(Prepend(New LookupItem(0, "All categories"), l.Categories))
        If _product IsNot Nothing Then _product.SetItems(Prepend(New LookupItem(0, "All products"), l.Products))
        If _supplier IsNot Nothing Then _supplier.SetItems(Prepend(New LookupItem(0, "All suppliers"), l.Suppliers))
        If _user IsNot Nothing Then
            Dim items As New List(Of Object) From {New LookupItem(0, "All users"), New LookupItem(-1, "System (no user)")}
            items.AddRange(l.Users)
            _user.SetItems(items)
        End If
    End Sub

    Private Shared Function Prepend(first As LookupItem, rest As IEnumerable(Of LookupItem)) As List(Of Object)
        Dim items As New List(Of Object) From {first}
        items.AddRange(rest)
        Return items
    End Function

#End Region

#Region "Reading the filters"

    ''' <summary>The filters on screen, with the words for the report header.</summary>
    Private Function ReadFilter() As ReportFilter
        Dim f As New ReportFilter()
        Dim words As New List(Of String)
        If _from IsNot Nothing Then
            f.FromDate = _from.Value.Date
            f.ToDate = _to.Value.Date
        End If
        If _grouping IsNot Nothing Then f.Grouping = CType(CInt(ChoiceValue(_grouping, "0")), SalesGrouping)
        If _cashier IsNot Nothing Then
            f.CashierId = LookupId(_cashier)
            words.Add("Cashier: " & ItemText(_cashier, "All cashiers"))
        End If
        If _payment IsNot Nothing Then
            f.PaymentMethod = ChoiceValue(_payment, Nothing)
            words.Add("Payment: " & ItemText(_payment, "All methods"))
        End If
        If _category IsNot Nothing Then
            f.CategoryId = LookupId(_category)
            words.Add("Category: " & ItemText(_category, "All categories"))
        End If
        If _product IsNot Nothing Then
            f.ProductId = LookupId(_product)
            words.Add("Product: " & ItemText(_product, "All products"))
        End If
        If _movement IsNot Nothing Then
            f.MovementType = ChoiceValue(_movement, Nothing)
            words.Add("Type: " & ItemText(_movement, "All types"))
        End If
        If _damage IsNot Nothing Then
            f.DamageStatus = ChoiceValue(_damage, Nothing)
            words.Add("Status: " & ItemText(_damage, "All statuses"))
        End If
        If _supplier IsNot Nothing Then
            f.SupplierId = LookupId(_supplier)
            words.Add("Supplier: " & ItemText(_supplier, "All suppliers"))
        End If
        If _poStatus IsNot Nothing Then
            f.PoStatus = ChoiceValue(_poStatus, Nothing)
            words.Add("Status: " & ItemText(_poStatus, "All statuses"))
        End If
        If _user IsNot Nothing Then
            Dim id = LookupId(_user)
            f.SystemOnly = id.HasValue AndAlso id.Value = -1
            f.UserId = If(id.HasValue AndAlso id.Value > 0, id, Nothing)
            words.Add("User: " & ItemText(_user, "All users"))
        End If
        If _module IsNot Nothing Then
            f.AuditModule = ChoiceValue(_module, Nothing)
            words.Add("Module: " & ItemText(_module, "All modules"))
        End If
        f.Summary = String.Join("  ·  ", words)
        Return f
    End Function

    ''' <summary>Identifies a set of filters, to tell whether the preview still matches the screen.</summary>
    Private Shared Function KeyOf(f As ReportFilter) As String
        Return String.Join("|", f.FromDate.ToString("yyyyMMdd", Inv), f.ToDate.ToString("yyyyMMdd", Inv), CInt(f.Grouping),
                           f.CashierId, f.PaymentMethod, f.CategoryId, f.ProductId, f.MovementType, f.DamageStatus, f.SupplierId,
                           f.PoStatus, f.UserId, f.SystemOnly, f.AuditModule)
    End Function

    Private Shared Function LookupId(combo As ModernComboBox) As Integer?
        Dim item = TryCast(combo.SelectedItem, LookupItem)
        If item Is Nothing OrElse item.Id = 0 Then Return Nothing
        Return item.Id
    End Function

    Private Shared Function ChoiceValue(combo As ModernComboBox, fallback As String) As String
        Dim item = TryCast(combo.SelectedItem, Choice)
        Return If(item Is Nothing, fallback, item.Value)
    End Function

    Private Shared Function ItemText(combo As ModernComboBox, fallback As String) As String
        Return If(combo.SelectedItem Is Nothing, fallback, combo.SelectedItem.ToString())
    End Function

    Private Sub FiltersChanged()
        If _result Is Nothing OrElse _busy Then Return
        Dim stale = KeyOf(ReadFilter()) <> _resultKey
        _header.Subtitle = If(stale, "Filters changed – click Preview to update (Print and Export run the new filters)", Describe(_result))
    End Sub

#End Region

#Region "Preview"

    Private Async Sub PreviewClicked()
        Await PreviewAsync()
    End Sub

    ''' <summary>Runs the report with the filters on screen and shows it. False when it failed or could not start.</summary>
    Private Async Function PreviewAsync() As Task(Of Boolean)
        If _busy OrElse Not _lookupsReady Then Return False
        Dim f = ReadFilter()
        Dim key = KeyOf(f)
        SetBusy(True)
        _header.Subtitle = "Running the report…"
        Dim result As ReportResult = Nothing
        Dim failure As Exception = Nothing
        Try
            result = Await Task.Run(Function() _service.Run(_def, f))
        Catch ex As Exception
            failure = ex
        End Try
        If IsDisposed Then Return False
        If failure IsNot Nothing Then
            SetBusy(False)
            _header.Subtitle = If(_result Is Nothing, "Not run yet", Describe(_result))
            UiHelpers.ShowFailure("The report could not be run.", failure)
            Return False
        End If

        Try
            _rendered = False
            _viewer.Reset()
            _viewer.ProcessingMode = ProcessingMode.Local
            ' Layout and zoom before the data: set after it, each starts a render that RefreshReport then cancels.
            _viewer.SetDisplayMode(DisplayMode.PrintLayout)
            _viewer.ZoomMode = ZoomMode.PageWidth
            ReportRenderer.Bind(_viewer.LocalReport, result)
            _empty.Visible = False
            _viewer.Visible = True
            _viewer.RefreshReport()
        Catch ex As Exception
            SetBusy(False)
            UiHelpers.ShowFailure("The report could not be shown.", ex)
            Return False
        End Try
        _result = result
        _resultKey = key
        _header.Title = result.Title
        _header.Subtitle = Describe(result)
        SetBusy(False)
        Return True
    End Function

    ''' <summary>"Dec 1 – Dec 10, 2026 · 10 periods · Net sales ₱77,920.00".</summary>
    Private Function Describe(r As ReportResult) As String
        Dim parts As New List(Of String) From {r.DateRangeText, r.RowCount.ToString("#,##0", Inv) & If(r.RowCount = 1, " row", " rows")}
        Dim total = r.KeyTotal
        If total.HasValue Then
            Dim col = _def.Columns.First(Function(c) c.Field = _def.KeyTotalField)
            parts.Add(col.Caption & " " & UiHelpers.FormatPeso(total.Value))
        End If
        If _def.Key = ReportCatalog.LowStock Then parts.Add(ReportMath.CountWhere(r.Data, "stock_status", "Out of stock") & " out of stock")
        Return String.Join("  ·  ", parts)
    End Function

    Private Sub Viewer_RenderingComplete(sender As Object, e As RenderingCompleteEventArgs)
        If e.Exception IsNot Nothing Then
            ' A newer render (Preview again, a zoom change, leaving the page) replaced this one: not a failure.
            If TypeOf e.Exception Is OperationCanceledException OrElse IsDisposed Then Return
            _printWhenRendered = False
            UiHelpers.ShowFailure("The report could not be shown.", e.Exception)
            Return
        End If
        _rendered = True
        UpdateButtons()
        If _printWhenRendered Then
            _printWhenRendered = False
            BeginInvoke(New Action(AddressOf ShowPrintDialog))
        End If
    End Sub

    ''' <summary>Makes sure the preview matches the filters on screen (runs the report again when they changed).</summary>
    Private Async Function EnsureCurrentAsync() As Task(Of Boolean)
        If _result IsNot Nothing AndAlso KeyOf(ReadFilter()) = _resultKey Then Return True
        Return Await PreviewAsync()
    End Function

#End Region

#Region "Print and export"

    Private Async Sub PrintClicked()
        If _busy Then Return
        If Not Await EnsureCurrentAsync() Then Return
        If _rendered Then
            ShowPrintDialog()
        Else
            _printWhenRendered = True       ' the preview is still drawing; print as soon as it is ready
        End If
    End Sub

    Private Sub ShowPrintDialog()
        If IsDisposed OrElse _result Is Nothing Then Return
        Dim printed As DialogResult
        Try
            printed = _viewer.PrintDialog()
        Catch ex As Exception
            UiHelpers.ShowFailure("The report could not be printed.", ex)
            Return
        End Try
        If printed = DialogResult.OK Then
            Dim result = _result
            Task.Run(Sub() _service.LogPrinted(result))
        End If
    End Sub

    Private Async Sub PdfClicked()
        If _busy Then Return
        If Not Await EnsureCurrentAsync() Then Return
        Dim result = _result
        Dim path = AskSavePath(result, "PDF document (*.pdf)|*.pdf", ".pdf")
        If path Is Nothing Then Return
        Await SaveAsync(Sub()
                            Dim pdf = ReportRenderer.RenderPdf(result)
                            _service.SavePdf(result, pdf, path)
                        End Sub, "The PDF could not be saved.", path)
    End Sub

    Private Async Sub CsvClicked()
        If _busy Then Return
        If Not Await EnsureCurrentAsync() Then Return
        Dim result = _result
        Dim path = AskSavePath(result, "CSV for Excel (*.csv)|*.csv", ".csv")
        If path Is Nothing Then Return
        Await SaveAsync(Sub() _service.ExportCsv(result, path), "The CSV file could not be saved.", path)
    End Sub

    Private Function AskSavePath(result As ReportResult, filter As String, extension As String) As String
        Using dlg As New SaveFileDialog With {
            .Filter = filter, .DefaultExt = extension, .AddExtension = True, .OverwritePrompt = True,
            .FileName = ReportService.SuggestedFileName(result) & extension,
            .InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            .Title = "Save " & result.Title
        }
            If dlg.ShowDialog(FindForm()) <> DialogResult.OK Then Return Nothing
            Return dlg.FileName
        End Using
    End Function

    Private Async Function SaveAsync(work As Action, failureText As String, path As String) As Task
        SetBusy(True)
        Dim failure As Exception = Nothing
        Try
            Await Task.Run(work)
        Catch ex As Exception
            failure = ex
        End Try
        If IsDisposed Then Return
        SetBusy(False)
        If failure IsNot Nothing Then
            If TypeOf failure Is IOException OrElse TypeOf failure Is UnauthorizedAccessException Then
                UiHelpers.ShowWarning(failureText & Environment.NewLine & Environment.NewLine & failure.Message &
                                      Environment.NewLine & "If the file is open in another program, close it and try again.")
            Else
                UiHelpers.ShowFailure(failureText, failure)
            End If
            Return
        End If
        If UiHelpers.Confirm("Saved " & IO.Path.GetFileName(path) & "." & Environment.NewLine & Environment.NewLine & "Open it now?", "Report saved") Then
            Try
                Process.Start(New ProcessStartInfo(path) With {.UseShellExecute = True})
            Catch ex As ComponentModel.Win32Exception
                UiHelpers.ShowWarning("The file was saved, but Windows has no program to open it." & Environment.NewLine & path)
            End Try
        End If
    End Function

#End Region

#Region "State, keys and theme"

    Private Sub SetBusy(value As Boolean)
        _busy = value
        UseWaitCursor = value
        UpdateButtons()
    End Sub

    Private Sub UpdateButtons()
        Dim ready = _lookupsReady AndAlso Not _busy
        _btnPreview.Enabled = ready
        _btnPrint.Enabled = ready
        _btnPdf.Enabled = ready
        _btnCsv.Enabled = ready
    End Sub

    Protected Overrides Function ProcessCmdKey(ByRef msg As Message, keyData As Keys) As Boolean
        Select Case keyData
            Case Keys.F5
                PreviewClicked()
                Return True
            Case Keys.Control Or Keys.P
                PrintClicked()
                Return True
            Case Keys.Escape
                If Not AnyComboOpen() Then
                    RaiseEvent BackRequested(Me, EventArgs.Empty)
                    Return True
                End If
        End Select
        Return MyBase.ProcessCmdKey(msg, keyData)
    End Function

    Private Function AnyComboOpen() As Boolean
        Return _fields.Controls.Cast(Of Control)().
            SelectMany(Function(p) p.Controls.OfType(Of ModernComboBox)()).
            Any(Function(c) c.IsDroppedDown)
    End Function

    Public Sub ApplyTheme(p As ModulePalette) Implements IThemeable.ApplyTheme
        BackColor = p.Background
        _back.LinkColor = p.Accent
        _back.ActiveLinkColor = p.AccentPressed
        _back.VisitedLinkColor = p.Accent
    End Sub

#End Region

    ''' <summary>A pick-list entry with a database value (Nothing = all).</summary>
    Private NotInheritable Class Choice
        Public Sub New(text As String, value As String)
            Me.Text = text
            Me.Value = value
        End Sub
        Public ReadOnly Property Text As String
        Public ReadOnly Property Value As String
        Public Overrides Function ToString() As String
            Return Text
        End Function
    End Class

End Class
