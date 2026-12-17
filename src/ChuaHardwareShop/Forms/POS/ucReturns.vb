Option Strict On
Option Explicit On

Imports System.ComponentModel
Imports System.Globalization

''' <summary>
''' Customer returns (Plan.md 8.2 and section 5, link 3): find the invoice, enter the quantity per line (at most
''' sold − already returned), tick "Restock" for items going back on the shelf or untick it for defective ones
''' (recorded as damaged stock), give a reason, and process. The refund is the price the customer paid.
''' </summary>
Public Class ucReturns
    Inherits PageBase

    ''' <summary>Set by Sales history / sale details before navigating here: the invoice to open.</summary>
    Public Shared Property RequestedInvoice As String

    ''' <summary>One line of the return grid.</summary>
    Public NotInheritable Class ReturnRow
        Implements INotifyPropertyChanged

        Private _returnQty As Decimal
        Private _restock As Boolean = True

        Public Event PropertyChanged As PropertyChangedEventHandler Implements INotifyPropertyChanged.PropertyChanged

        Public Sub New(item As SaleItem)
            Me.Item = item
        End Sub

        Public ReadOnly Property Item As SaleItem
        Public ReadOnly Property ProductName As String
            Get
                Return Item.ProductName
            End Get
        End Property
        Public ReadOnly Property Unit As String
            Get
                Return Item.Unit
            End Get
        End Property
        Public ReadOnly Property Sold As Decimal
            Get
                Return Item.Qty
            End Get
        End Property
        ''' <summary>"2 bag", "1.5 kg".</summary>
        Public ReadOnly Property SoldText As String
            Get
                Return UiHelpers.FormatQty(Item.Qty) & " " & Item.Unit
            End Get
        End Property
        Public ReadOnly Property Returned As Decimal
            Get
                Return Item.QtyReturned
            End Get
        End Property
        Public ReadOnly Property Returnable As Decimal
            Get
                Return Item.QtyReturnable
            End Get
        End Property
        ''' <summary>Price paid per unit after the line discount.</summary>
        Public ReadOnly Property PaidPerUnit As Decimal
            Get
                Return If(Item.Qty = 0D, 0D, Math.Round(Item.LineTotal / Item.Qty, 2))
            End Get
        End Property

        Public Property ReturnQty As Decimal
            Get
                Return _returnQty
            End Get
            Set(value As Decimal)
                _returnQty = value
                RaiseEvent PropertyChanged(Me, New PropertyChangedEventArgs(Nothing))
            End Set
        End Property

        Public Property Restock As Boolean
            Get
                Return _restock
            End Get
            Set(value As Boolean)
                _restock = value
                RaiseEvent PropertyChanged(Me, New PropertyChangedEventArgs(Nothing))
            End Set
        End Property

        Public ReadOnly Property Refund As Decimal
            Get
                Return Item.RefundFor(Math.Min(_returnQty, Item.QtyReturnable))
            End Get
        End Property
    End Class

    Private ReadOnly _service As New SalesService()
    Private ReadOnly _rows As New BindingList(Of ReturnRow)
    Private _sale As Sale

    Private ReadOnly _txtInvoice As New ModernTextBox With {.Icon = Icons.Search, .Dock = DockStyle.Fill, .MaxLength = 30,
                                                            .PlaceholderText = "Invoice no., e.g. INV-20261209-0001  (Enter)"}
    Private ReadOnly _btnFind As New Button With {.Text = "Find", .Width = 96, .Height = 40, .Anchor = AnchorStyles.Left, .Margin = New Padding(8, 0, 0, 0)}
    Private ReadOnly _saleInfo As New Label With {.Dock = DockStyle.Fill, .Font = Theme.FontBody, .ForeColor = Theme.TextSecondary, .UseMnemonic = False,
                                                  .TextAlign = ContentAlignment.MiddleLeft, .AutoEllipsis = True,
                                                  .Text = "Find the invoice the customer is returning items from."}
    Private ReadOnly _itemsCard As New TableCard With {.Dock = DockStyle.Fill, .Title = "Items on the invoice"}
    Private ReadOnly _grid As DataGridView
    Private ReadOnly _txtReason As New ModernTextBox With {.Dock = DockStyle.Top, .MaxLength = 200, .PlaceholderText = "e.g. Wrong size, defective on installation"}
    Private ReadOnly _lblRefund As New Label With {.Dock = DockStyle.Fill, .Font = New Font(Theme.SemiboldFamilyName, 24.0F), .UseMnemonic = False,
                                                   .TextAlign = ContentAlignment.MiddleRight, .Text = UiHelpers.FormatPeso(0D)}
    Private ReadOnly _lblRefundNote As New Label With {.Dock = DockStyle.Fill, .Font = Theme.FontLabel, .ForeColor = Theme.Muted, .UseMnemonic = False,
                                                       .TextAlign = ContentAlignment.MiddleRight, .AutoEllipsis = True}
    Private ReadOnly _btnProcess As New Button With {.Text = "Process return", .Dock = DockStyle.Fill}
    Private ReadOnly _recent As New TableCard With {.Dock = DockStyle.Fill, .Title = "Recent returns", .Subtitle = "Last 30 days"}

    Public Sub New()
        SuspendLayout()
        _grid = _itemsCard.Grid
        BuildLayout()
        ConfigureGrids()
        ResumeLayout(True)
        AddHandler _btnFind.Click, Sub(s, e) FindInvoice()
        AddHandler _txtInvoice.KeyDown, Sub(s, e)
                                            If e.KeyCode = Keys.Enter Then
                                                e.SuppressKeyPress = True
                                                FindInvoice()
                                            End If
                                        End Sub
        AddHandler _btnProcess.Click, Sub(s, e) ProcessReturn()
        AddHandler _rows.ListChanged, Sub(s, e) UpdateRefund()
        UpdateRefund()
    End Sub

#Region "Layout"

    Private Shared Function Grid(cols As Integer, rows As Integer) As TableLayoutPanel
        Dim t As New TableLayoutPanel With {.Dock = DockStyle.Fill, .ColumnCount = cols, .RowCount = rows, .BackColor = Color.Transparent,
                                            .Margin = Padding.Empty, .Padding = Padding.Empty}
        UiHelpers.EnableDoubleBuffer(t)
        Return t
    End Function

    Private Sub BuildLayout()
        Dim root = Grid(2, 1)
        root.Padding = New Padding(16, 14, 16, 12)
        root.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 69))
        root.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 31))
        root.RowStyles.Add(New RowStyle(SizeType.Percent, 100))

        Dim left = Grid(1, 3)
        left.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        left.RowStyles.Add(New RowStyle(SizeType.Absolute, 120))
        left.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        left.RowStyles.Add(New RowStyle(SizeType.Absolute, 150))

        ' Invoice search + sale summary.
        Dim findCard As New ShadowPanel With {.Dock = DockStyle.Fill, .HoverEnabled = False, .Padding = New Padding(14, 10, 14, 6)}
        Dim findGrid = Grid(2, 2)
        findGrid.BackColor = Theme.Card
        findGrid.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        findGrid.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        findGrid.RowStyles.Add(New RowStyle(SizeType.Absolute, 56))
        findGrid.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        _txtInvoice.TextBox.Font = New Font(Theme.FontFamilyName, 12.0F)
        UiHelpers.StyleSecondaryButton(_btnFind)
        findGrid.Controls.Add(_txtInvoice, 0, 0)
        findGrid.Controls.Add(_btnFind, 1, 0)
        findGrid.Controls.Add(_saleInfo, 0, 1)
        findGrid.SetColumnSpan(_saleInfo, 2)
        findCard.Controls.Add(findGrid)

        ' Reason, refund and the accent button.
        Dim footCard As New ShadowPanel With {.Dock = DockStyle.Fill, .HoverEnabled = False, .Padding = New Padding(16, 12, 16, 12)}
        Dim foot = Grid(3, 1)
        foot.BackColor = Theme.Card
        foot.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 46))
        foot.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 30))
        foot.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 24))
        foot.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        Dim reasonHost As New Panel With {.Dock = DockStyle.Fill, .BackColor = Theme.Card, .Margin = New Padding(0, 8, 12, 0)}
        reasonHost.Controls.Add(_txtReason)
        reasonHost.Controls.Add(New Label With {.Text = "Reason for the return", .Dock = DockStyle.Top, .Height = 20, .Font = Theme.FontLabelSemibold,
                                                .ForeColor = Theme.TextSecondary, .UseMnemonic = False})
        foot.Controls.Add(reasonHost, 0, 0)
        ' Refund block: caption, amount, note (stacked, right-aligned).
        Dim refundHost As New Panel With {.Dock = DockStyle.Fill, .BackColor = Theme.Card, .Margin = New Padding(0, 4, 12, 0)}
        _lblRefundNote.Dock = DockStyle.Bottom
        _lblRefundNote.Height = 20
        refundHost.Controls.Add(_lblRefund)
        refundHost.Controls.Add(_lblRefundNote)
        refundHost.Controls.Add(New Label With {.Text = "REFUND TO CUSTOMER", .Dock = DockStyle.Top, .Height = 20, .Font = Theme.FontLabelSemibold,
                                                .ForeColor = Theme.Muted, .TextAlign = ContentAlignment.MiddleRight, .UseMnemonic = False})
        foot.Controls.Add(refundHost, 1, 0)
        Dim btnHost As New Panel With {.Dock = DockStyle.Fill, .BackColor = Theme.Card, .Padding = New Padding(0, 34, 0, 34), .Margin = Padding.Empty}
        btnHost.Controls.Add(_btnProcess)
        foot.Controls.Add(btnHost, 2, 0)
        UiHelpers.StyleAccentButton(_btnProcess)
        footCard.Controls.Add(foot)

        left.Controls.Add(findCard, 0, 0)
        left.Controls.Add(_itemsCard, 0, 1)
        left.Controls.Add(footCard, 0, 2)
        root.Controls.Add(left, 0, 0)
        root.Controls.Add(_recent, 1, 0)
        Controls.Add(root)
        AutoScroll = True
        ModernScroll.Attach(Me)
        AutoScrollMinSize = New Size(1000, 560)
    End Sub

    Private Sub ConfigureGrids()
        _grid.AutoGenerateColumns = False
        _grid.ReadOnly = False
        _grid.TabStop = True
        _grid.EditMode = DataGridViewEditMode.EditOnEnter
        _itemsCard.PreviewOnDoubleClick = False   ' quantities are typed in place
        UiHelpers.AddColumn(_grid, "ProductName", "Product", 175)
        UiHelpers.AddColumn(_grid, "SoldText", "Sold", 60, alignRight:=True)
        UiHelpers.AddColumn(_grid, "Returned", "Ret'd", 58, "qty", alignRight:=True)
        UiHelpers.AddColumn(_grid, "Returnable", "Left", 52, "qty", alignRight:=True)
        UiHelpers.AddColumn(_grid, "PaidPerUnit", "Paid each", 75, "peso", alignRight:=True)
        Dim qty = UiHelpers.AddColumn(_grid, "ReturnQty", "Return qty", 75, "#,##0.###", alignRight:=True)
        qty.ReadOnly = False
        qty.DefaultCellStyle.BackColor = Theme.FromHex("#F6FBF9")
        qty.DefaultCellStyle.Font = Theme.FontBodySemibold
        Dim restock As New DataGridViewCheckBoxColumn With {
            .DataPropertyName = "Restock", .HeaderText = "Restock", .Name = "Restock", .FillWeight = 78,
            .ToolTipText = "Ticked: back on the shelf. Unticked: defective, recorded as damaged stock.",
            .SortMode = DataGridViewColumnSortMode.NotSortable
        }
        _grid.Columns.Add(restock)
        UiHelpers.AddColumn(_grid, "Refund", "Refund", 80, "peso", alignRight:=True)
        _itemsCard.EmptyMessage = "Find an invoice to see its items."

        AddHandler _grid.CellParsing,
            Sub(s, e)
                If _grid.Columns(e.ColumnIndex).Name <> "ReturnQty" Then Return
                Dim v As Decimal
                Dim text = Convert.ToString(e.Value, CultureInfo.InvariantCulture)
                If String.IsNullOrWhiteSpace(text) Then
                    e.Value = 0D
                    e.ParsingApplied = True
                ElseIf UiHelpers.TryParseDecimal(text, v) Then
                    e.Value = v
                    e.ParsingApplied = True
                End If
            End Sub
        AddHandler _grid.CellValidating, AddressOf Grid_CellValidating
        AddHandler _grid.DataError, Sub(s, e) e.ThrowException = False
        AddHandler _grid.CurrentCellDirtyStateChanged,
            Sub(s, e)
                ' Commit checkbox clicks at once so the refund note updates.
                If TypeOf _grid.CurrentCell Is DataGridViewCheckBoxCell AndAlso _grid.IsCurrentCellDirty Then _grid.CommitEdit(DataGridViewDataErrorContexts.Commit)
            End Sub
        AddHandler _grid.CellFormatting,
            Sub(s, e)
                If e.RowIndex < 0 OrElse e.RowIndex >= _rows.Count Then Return
                Dim row = _rows(e.RowIndex)
                If row.Returnable <= 0D Then
                    e.CellStyle.ForeColor = Theme.Muted
                    e.CellStyle.SelectionForeColor = Theme.Muted
                End If
                If _grid.Columns(e.ColumnIndex).Name = "ReturnQty" AndAlso row.ReturnQty = 0D Then
                    e.Value = ""
                    e.FormattingApplied = True
                End If
            End Sub

        Dim r = _recent.Grid
        r.AutoGenerateColumns = False
        ' Narrow card: tighter cells (set per cell, because StyleGrid resets the defaults on every theme change).
        AddHandler r.CellFormatting, Sub(s, e)
                                         e.CellStyle.Padding = New Padding(5, 0, 5, 0)
                                         e.CellStyle.Font = Theme.FontLabel
                                     End Sub
        UiHelpers.AddColumn(r, "ReturnNo", "Return", 100)
        UiHelpers.AddColumn(r, "InvoiceNo", "Invoice", 125)
        UiHelpers.AddColumn(r, "RefundAmount", "Refund", 75, "peso", alignRight:=True)
        _recent.EmptyMessage = "No returns in the last 30 days."
        AddHandler r.CellToolTipTextNeeded,
            Sub(s, e)
                If e.RowIndex < 0 Then Return
                Dim row = TryCast(r.Rows(e.RowIndex).DataBoundItem, SaleReturnRow)
                If row IsNot Nothing Then e.ToolTipText = row.CreatedAt.ToString("MMM d, yyyy h:mm tt", CultureInfo.InvariantCulture) & " · " & row.ItemsText & " (double-click for details)"
            End Sub
        _recent.Preview.Title = "Sale returns"
        _recent.Preview.Icon = Icons.Undo
        _recent.Preview.ExtraFields =
            Function(o)
                Dim row = DirectCast(o, SaleReturnRow)
                Return {New PreviewField("When", row.CreatedAt.ToString("MMM d, yyyy h:mm tt", CultureInfo.InvariantCulture)),
                        New PreviewField("Processed by", row.ProcessedByName),
                        New PreviewField("Items", row.ItemsText, wide:=True),
                        New PreviewField("Reason", row.Reason, wide:=True)}
            End Function
    End Sub

    Public Overrides Sub ApplyTheme(p As ModulePalette)
        MyBase.ApplyTheme(p)
        _lblRefund.ForeColor = p.Accent
    End Sub

#End Region

#Region "Loading"

    Protected Overrides Sub OnLoad(e As EventArgs)
        MyBase.OnLoad(e)
        If DesignMode Then Return
        LoadRecent()
        Dim requested = RequestedInvoice
        RequestedInvoice = Nothing
        If Not String.IsNullOrEmpty(requested) Then
            _txtInvoice.Text = requested
            FindInvoice()
        Else
            BeginInvoke(New Action(Sub() _txtInvoice.Focus()))
        End If
    End Sub

    Private Sub LoadRecent()
        Dim unused = LoadRecentAsync(quiet:=False)
    End Sub

    Public Overrides ReadOnly Property SupportsLiveRefresh As Boolean
        Get
            Return True
        End Get
    End Property

    ''' <summary>Auto-refresh: only the recent-returns list; the invoice being returned is left alone.</summary>
    Public Overrides Function RefreshLiveAsync() As Task
        Return LoadRecentAsync(quiet:=True)
    End Function

    Private Async Function LoadRecentAsync(quiet As Boolean) As Task
        If Not quiet Then _recent.IsLoading = True
        Dim list As List(Of SaleReturnRow)
        Try
            list = Await Task.Run(Function() _service.GetReturns(DateTime.Today.AddDays(-29)))
        Catch ex As Exception
            If IsDisposed Then Return
            If quiet Then Throw
            _recent.IsLoading = False
            _recent.SetList(Nothing)
            Return
        End Try
        If IsDisposed Then Return
        _recent.IsLoading = False
        _recent.SetList(list)
        _recent.Subtitle = "Last 30 days · " & list.Count & " return(s) · " & UiHelpers.FormatPeso(list.Sum(Function(x) x.RefundAmount)) & " refunded"
    End Function

    Private Async Sub FindInvoice()
        Dim inv = _txtInvoice.Text.Trim()
        If inv.Length = 0 Then
            _txtInvoice.Focus()
            Return
        End If
        _itemsCard.IsLoading = True
        Dim sale As Sale
        Try
            sale = Await Task.Run(Function() _service.FindSaleByInvoice(inv))
        Catch ex As Exception
            If IsDisposed Then Return
            _itemsCard.IsLoading = False
            UiHelpers.ShowFailure("The invoice could not be loaded.", ex)
            Return
        End Try
        If IsDisposed Then Return
        _itemsCard.IsLoading = False
        ShowSale(sale, inv)
    End Sub

    Private Sub ShowSale(sale As Sale, typed As String)
        _sale = sale
        _rows.Clear()
        If sale Is Nothing Then
            _saleInfo.ForeColor = Theme.Danger
            _saleInfo.Text = "No sale has invoice number """ & typed & """. Check the number on the receipt."
            _itemsCard.SetList(Nothing)
            _itemsCard.Subtitle = ""
            UpdateRefund()
            _txtInvoice.Focus()
            _txtInvoice.TextBox.SelectAll()
            Return
        End If

        Dim age = (DateTime.Today - sale.SaleDate.Date).Days
        _saleInfo.ForeColor = If(sale.IsVoided, Theme.Danger, Theme.TextSecondary)
        _saleInfo.Text = sale.InvoiceNo & "  ·  " & sale.SaleDate.ToString("MMM d, yyyy h:mm tt", CultureInfo.InvariantCulture) &
                         If(age > 0, " (" & age & If(age = 1, " day", " days") & " ago)", " (today)") &
                         "  ·  " & sale.CashierName & "  ·  " & sale.PaymentText & " " & UiHelpers.FormatPeso(sale.Total) &
                         If(sale.RefundTotal > 0D, "  ·  already refunded " & UiHelpers.FormatPeso(sale.RefundTotal), "") &
                         If(sale.IsVoided, "  ·  VOIDED: nothing can be returned", "")
        For Each i In sale.Items
            _rows.Add(New ReturnRow(i))
        Next
        _itemsCard.SetList(_rows)
        _itemsCard.Subtitle = If(sale.IsVoided, "This sale was voided.",
                                 "Type the quantity to return  ·  untick Restock for defective items (they go to Damaged stock)")
        _grid.ReadOnly = sale.IsVoided
        If Not sale.IsVoided Then
            _grid.Columns("ReturnQty").ReadOnly = False
            _grid.Columns("Restock").ReadOnly = False
            Dim first = _rows.FirstOrDefault(Function(r) r.Returnable > 0D)
            If first IsNot Nothing Then
                _grid.Focus()
                _grid.CurrentCell = _grid.Rows(_rows.IndexOf(first)).Cells("ReturnQty")
            End If
        End If
        UpdateRefund()
    End Sub

#End Region

#Region "Editing and processing"

    Private Sub Grid_CellValidating(sender As Object, e As DataGridViewCellValidatingEventArgs)
        If e.RowIndex < 0 OrElse e.RowIndex >= _rows.Count OrElse _grid.Columns(e.ColumnIndex).Name <> "ReturnQty" Then Return
        If Not _grid.IsCurrentCellInEditMode Then Return
        Dim row = _rows(e.RowIndex)
        Dim text = Convert.ToString(e.FormattedValue, CultureInfo.InvariantCulture).Trim()
        Dim v As Decimal
        If text.Length = 0 Then Return
        If Not UiHelpers.TryParseDecimal(text, v) OrElse v < 0D Then
            e.Cancel = True
            _lblRefundNote.ForeColor = Theme.Danger
            _lblRefundNote.Text = "Enter a quantity of 0 or more."
            Return
        End If
        If Not AllowsDecimalQty(row.Unit) AndAlso v <> Math.Truncate(v) Then
            e.Cancel = True
            _lblRefundNote.ForeColor = Theme.Danger
            _lblRefundNote.Text = row.ProductName & " is sold per " & row.Unit & ": use a whole number."
            Return
        End If
        If v > row.Returnable Then
            e.Cancel = True
            _lblRefundNote.ForeColor = Theme.Danger
            _lblRefundNote.Text = "Only " & UiHelpers.FormatQty(row.Returnable) & " " & row.Unit & " can still be returned."
        End If
    End Sub

    Private Sub UpdateRefund()
        Dim lines = _rows.Where(Function(r) r.ReturnQty > 0D).ToList()
        Dim refund = lines.Sum(Function(r) r.Refund)
        _lblRefund.Text = UiHelpers.FormatPeso(refund)
        _lblRefund.ForeColor = Theme.Current.Accent
        Dim damaged = lines.Where(Function(r) Not r.Restock).Count()
        _lblRefundNote.ForeColor = Theme.Muted
        _lblRefundNote.Text = If(lines.Count = 0, "Nothing selected",
                                 lines.Count & If(lines.Count = 1, " line", " lines") & If(damaged > 0, " · " & damaged & " to damaged stock", " · all restocked"))
        _btnProcess.Enabled = _sale IsNot Nothing AndAlso Not _sale.IsVoided AndAlso lines.Count > 0
    End Sub

    Private Async Sub ProcessReturn()
        If _sale Is Nothing Then Return
        If _grid.IsCurrentCellInEditMode AndAlso Not _grid.EndEdit() Then Return
        Dim lines = _rows.Where(Function(r) r.ReturnQty > 0D).ToList()
        If lines.Count = 0 Then Return
        Dim reason = _txtReason.Text.Trim()
        If reason.Length = 0 Then
            UiHelpers.ShowWarning("Enter the reason for the return.")
            _txtReason.Focus()
            Return
        End If
        Dim refund = lines.Sum(Function(r) r.Refund)
        Dim summary = String.Join(Environment.NewLine, lines.Select(Function(r) "• " & UiHelpers.FormatQty(r.ReturnQty) & " " & r.Unit & "  " & r.ProductName &
                                                                               If(r.Restock, "  (back to stock)", "  (damaged)")))
        If Not UiHelpers.Confirm("Process this return on " & _sale.InvoiceNo & "?" & Environment.NewLine & Environment.NewLine & summary &
                                 Environment.NewLine & Environment.NewLine & "Refund to the customer: " & UiHelpers.FormatPeso(refund)) Then Return

        Dim saleId = _sale.SaleId
        Dim requests = lines.Select(Function(r) New ReturnLineRequest With {.SaleItemId = r.Item.SaleItemId, .Qty = r.ReturnQty, .Restock = r.Restock}).ToList()
        _btnProcess.Enabled = False
        UseWaitCursor = True
        Dim result As ReturnResult = Nothing
        Dim failure As Exception = Nothing
        Try
            result = Await Task.Run(Function() _service.ProcessReturn(saleId, requests, reason))
        Catch ex As Exception
            failure = ex
        End Try
        If IsDisposed Then Return
        UseWaitCursor = False
        If failure IsNot Nothing Then
            UpdateRefund()
            UiHelpers.ShowFailure("The return was not saved.", failure)
            Return
        End If

        UiHelpers.ShowInfo(result.ReturnNo & " was processed on " & result.InvoiceNo & "." & Environment.NewLine & Environment.NewLine &
                           "Refund " & UiHelpers.FormatPeso(result.RefundAmount) & " to the customer." &
                           If(result.RestockedLines > 0, Environment.NewLine & result.RestockedLines & " line(s) went back to stock.", "") &
                           If(result.DamagedLines > 0, Environment.NewLine & result.DamagedLines & " line(s) were recorded as damaged stock.", ""))
        _txtReason.Text = ""
        LoadRecent()
        FindInvoice()
    End Sub

#End Region

End Class
