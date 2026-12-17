Option Strict On
Option Explicit On

Imports System.ComponentModel
Imports System.Globalization

''' <summary>
''' Receiving (Plan.md 8.4 and section 5, link 6): pick an approved PO, enter per line the good and damaged quantities
''' that arrived (at most what is still to receive) and the cost on the supplier's invoice, then post. Good units go into
''' stock, damaged ones to Damaged stock (source Delivery), the product cost becomes the latest cost, and the PO becomes
''' Partially received or Received. Partial deliveries are posted as they come.
''' </summary>
Public Class ucReceiving
    Inherits PageBase

    ''' <summary>Set before opening the page (dashboard) to preselect a PO; consumed on load.</summary>
    Public Shared Property RequestedPoId As Integer?

    ''' <summary>One line of the delivery grid.</summary>
    Public NotInheritable Class ReceiveRow
        Implements INotifyPropertyChanged

        Private _good As Decimal
        Private _damaged As Decimal
        Private _cost As Decimal

        Public Event PropertyChanged As PropertyChangedEventHandler Implements INotifyPropertyChanged.PropertyChanged

        Public Sub New(item As PurchaseOrderItem)
            Me.Item = item
            _cost = item.UnitCost
        End Sub

        Public ReadOnly Property Item As PurchaseOrderItem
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
        Public ReadOnly Property Ordered As Decimal
            Get
                Return Item.QtyOrdered
            End Get
        End Property
        Public ReadOnly Property Received As Decimal
            Get
                Return Item.QtyReceived
            End Get
        End Property
        Public ReadOnly Property Remaining As Decimal
            Get
                Return Item.Remaining
            End Get
        End Property
        Public ReadOnly Property PoCost As Decimal
            Get
                Return Item.UnitCost
            End Get
        End Property

        Public Property GoodQty As Decimal
            Get
                Return _good
            End Get
            Set(value As Decimal)
                _good = value
                RaiseEvent PropertyChanged(Me, New PropertyChangedEventArgs(Nothing))
            End Set
        End Property

        Public Property DamagedQty As Decimal
            Get
                Return _damaged
            End Get
            Set(value As Decimal)
                _damaged = value
                RaiseEvent PropertyChanged(Me, New PropertyChangedEventArgs(Nothing))
            End Set
        End Property

        Public Property UnitCost As Decimal
            Get
                Return _cost
            End Get
            Set(value As Decimal)
                _cost = value
                RaiseEvent PropertyChanged(Me, New PropertyChangedEventArgs(Nothing))
            End Set
        End Property

        ''' <summary>Value of the good units at the entered cost.</summary>
        Public ReadOnly Property GoodValue As Decimal
            Get
                Return Math.Round(_good * _cost, 2)
            End Get
        End Property

        ''' <summary>What will still be owed after this delivery (damaged units are still owed).</summary>
        Public ReadOnly Property LeftAfter As Decimal
            Get
                Return Math.Max(0D, Item.Remaining - _good)
            End Get
        End Property
    End Class

    Private ReadOnly _service As New ProcurementService()
    Private ReadOnly _rows As New BindingList(Of ReceiveRow)
    Private _po As PurchaseOrder
    Private _orders As List(Of PurchaseOrder) = New List(Of PurchaseOrder)

    Private ReadOnly _cboPo As New ModernComboBox With {.Dock = DockStyle.Fill, .Margin = New Padding(0, 0, 8, 0)}
    Private ReadOnly _txtDr As New ModernTextBox With {.Dock = DockStyle.Fill, .MaxLength = 50, .PlaceholderText = "Supplier DR no.", .Margin = New Padding(0, 0, 8, 0)}
    Private ReadOnly _btnReload As New Button With {.Text = "Reload", .Dock = DockStyle.Fill, .Margin = New Padding(0, 3, 0, 3)}
    Private ReadOnly _poInfo As New Label With {.Dock = DockStyle.Fill, .Font = Theme.FontBody, .ForeColor = Theme.TextSecondary, .UseMnemonic = False,
                                               .TextAlign = ContentAlignment.MiddleLeft, .AutoEllipsis = True,
                                               .Text = "Pick the purchase order the delivery is for."}
    Private ReadOnly _itemsCard As New TableCard With {.Dock = DockStyle.Fill, .Title = "Delivered items"}
    Private ReadOnly _grid As DataGridView
    Private ReadOnly _txtRemarks As New ModernTextBox With {.Dock = DockStyle.Top, .MaxLength = 255, .PlaceholderText = "Remarks, e.g. Rest to follow on Friday"}
    Private ReadOnly _txtDamage As New ModernTextBox With {.Dock = DockStyle.Top, .MaxLength = 200, .PlaceholderText = "What was damaged, e.g. Torn bags"}
    Private ReadOnly _lblTotal As New Label With {.Dock = DockStyle.Fill, .Font = New Font(Theme.SemiboldFamilyName, 20.0F), .UseMnemonic = False,
                                                 .TextAlign = ContentAlignment.MiddleRight, .Text = UiHelpers.FormatPeso(0D)}
    Private ReadOnly _lblNote As New Label With {.Dock = DockStyle.Bottom, .Height = 20, .Font = Theme.FontLabel, .ForeColor = Theme.Muted, .UseMnemonic = False,
                                                .TextAlign = ContentAlignment.MiddleRight, .AutoEllipsis = True}
    Private ReadOnly _btnFill As New Button With {.Text = "Fill remaining", .Dock = DockStyle.Top, .Height = 36}
    Private ReadOnly _btnPost As New Button With {.Text = "Post receipt", .Dock = DockStyle.Bottom, .Height = 44}
    Private ReadOnly _recent As New TableCard With {.Dock = DockStyle.Fill, .Title = "Recent receipts", .Subtitle = "Last 30 days"}

    Public Sub New()
        SuspendLayout()
        _grid = _itemsCard.Grid
        BuildLayout()
        ConfigureGrids()
        ResumeLayout(True)
        AddHandler _cboPo.SelectedIndexChanged, Sub(s, e) PoChanged()
        AddHandler _btnReload.Click, Sub(s, e) LoadOrders(If(_po Is Nothing, CType(Nothing, Integer?), _po.PoId))
        AddHandler _btnFill.Click, Sub(s, e) FillRemaining()
        AddHandler _btnPost.Click, Sub(s, e) PostReceipt()
        AddHandler _rows.ListChanged, Sub(s, e) UpdateTotals()
        UpdateTotals()
    End Sub

#Region "Layout"

    Private Shared Function Grid(cols As Integer, rows As Integer) As TableLayoutPanel
        Dim t As New TableLayoutPanel With {.Dock = DockStyle.Fill, .ColumnCount = cols, .RowCount = rows, .BackColor = Color.Transparent,
                                            .Margin = Padding.Empty, .Padding = Padding.Empty}
        UiHelpers.EnableDoubleBuffer(t)
        Return t
    End Function

    Private Shared Function Captioned(caption As String, input As Control, margin As Padding) As Panel
        Dim host As New Panel With {.Dock = DockStyle.Fill, .BackColor = Theme.Card, .Margin = margin}
        input.Dock = DockStyle.Top
        host.Controls.Add(input)
        host.Controls.Add(New Label With {.Text = caption, .Dock = DockStyle.Top, .Height = 20, .Font = Theme.FontLabelSemibold,
                                          .ForeColor = Theme.TextSecondary, .UseMnemonic = False})
        Return host
    End Function

    Private Sub BuildLayout()
        Dim root = Grid(2, 1)
        root.Padding = New Padding(16, 14, 16, 12)
        root.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 70))
        root.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 30))
        root.RowStyles.Add(New RowStyle(SizeType.Percent, 100))

        Dim left = Grid(1, 3)
        left.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        left.RowStyles.Add(New RowStyle(SizeType.Absolute, 124))
        left.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        left.RowStyles.Add(New RowStyle(SizeType.Absolute, 178))

        ' PO picker, DR no. and the PO summary.
        Dim pickCard As New ShadowPanel With {.Dock = DockStyle.Fill, .HoverEnabled = False, .Padding = New Padding(14, 10, 14, 6)}
        Dim pick = Grid(3, 2)
        pick.BackColor = Theme.Card
        pick.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 68))
        pick.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 32))
        pick.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 96))
        pick.RowStyles.Add(New RowStyle(SizeType.Absolute, 72))
        pick.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        pick.Controls.Add(Captioned("Purchase order (approved, not fully received)", _cboPo, New Padding(0, 0, 8, 0)), 0, 0)
        pick.Controls.Add(Captioned("Supplier delivery receipt no.", _txtDr, New Padding(0, 0, 8, 0)), 1, 0)
        Dim reloadHost As New Panel With {.Dock = DockStyle.Fill, .BackColor = Theme.Card, .Padding = New Padding(0, 22, 0, 6)}
        reloadHost.Controls.Add(_btnReload)
        UiHelpers.StyleSecondaryButton(_btnReload)
        pick.Controls.Add(reloadHost, 2, 0)
        pick.Controls.Add(_poInfo, 0, 1)
        pick.SetColumnSpan(_poInfo, 3)
        pickCard.Controls.Add(pick)

        ' Remarks / damage note, the total and the buttons.
        Dim footCard As New ShadowPanel With {.Dock = DockStyle.Fill, .HoverEnabled = False, .Padding = New Padding(16, 10, 16, 10)}
        Dim foot = Grid(3, 1)
        foot.BackColor = Theme.Card
        foot.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 46))
        foot.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 32))
        foot.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 22))
        foot.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        Dim notes As New Panel With {.Dock = DockStyle.Fill, .BackColor = Theme.Card, .Margin = New Padding(0, 0, 12, 0)}
        notes.Controls.Add(_txtDamage)
        notes.Controls.Add(New Label With {.Text = "Damage note (for damaged lines)", .Dock = DockStyle.Top, .Height = 20, .Font = Theme.FontLabelSemibold,
                                           .ForeColor = Theme.TextSecondary, .UseMnemonic = False})
        notes.Controls.Add(_txtRemarks)
        notes.Controls.Add(New Label With {.Text = "Remarks", .Dock = DockStyle.Top, .Height = 20, .Font = Theme.FontLabelSemibold,
                                           .ForeColor = Theme.TextSecondary, .UseMnemonic = False})
        foot.Controls.Add(notes, 0, 0)
        Dim totalHost As New Panel With {.Dock = DockStyle.Fill, .BackColor = Theme.Card, .Margin = New Padding(0, 0, 12, 0)}
        totalHost.Controls.Add(_lblTotal)
        totalHost.Controls.Add(_lblNote)
        totalHost.Controls.Add(New Label With {.Text = "GOOD UNITS INTO STOCK (AT COST)", .Dock = DockStyle.Top, .Height = 20, .Font = Theme.FontLabelSemibold,
                                               .ForeColor = Theme.Muted, .TextAlign = ContentAlignment.MiddleRight, .UseMnemonic = False})
        foot.Controls.Add(totalHost, 1, 0)
        Dim btnHost As New Panel With {.Dock = DockStyle.Fill, .BackColor = Theme.Card, .Padding = New Padding(0, 14, 0, 14), .Margin = Padding.Empty}
        btnHost.Controls.Add(_btnFill)
        btnHost.Controls.Add(_btnPost)
        UiHelpers.StyleSecondaryButton(_btnFill)
        UiHelpers.StyleAccentButton(_btnPost)
        foot.Controls.Add(btnHost, 2, 0)
        footCard.Controls.Add(foot)

        left.Controls.Add(pickCard, 0, 0)
        left.Controls.Add(_itemsCard, 0, 1)
        left.Controls.Add(footCard, 0, 2)
        root.Controls.Add(left, 0, 0)
        root.Controls.Add(_recent, 1, 0)
        Controls.Add(root)
        AutoScroll = True
        ModernScroll.Attach(Me)
        AutoScrollMinSize = New Size(1000, 580)
    End Sub

    Private Sub ConfigureGrids()
        _grid.AutoGenerateColumns = False
        _grid.ReadOnly = False
        _grid.TabStop = True
        _grid.EditMode = DataGridViewEditMode.EditOnEnter
        _itemsCard.PreviewOnDoubleClick = False   ' quantities are typed in place
        UiHelpers.CompactGrid(_grid, 4)
        UiHelpers.AddColumn(_grid, "ProductName", "Product", 185)
        UiHelpers.AddColumn(_grid, "Unit", "Unit", 40)
        UiHelpers.AddColumn(_grid, "Ordered", "Ordered", 62, "qty", alignRight:=True)
        UiHelpers.AddColumn(_grid, "Received", "Rec'd", 50, "qty", alignRight:=True)
        UiHelpers.AddColumn(_grid, "Remaining", "To receive", 72, "qty", alignRight:=True)
        For Each spec In {Tuple.Create("GoodQty", "Good", "#,##0.###"), Tuple.Create("DamagedQty", "Damaged", "#,##0.###"),
                          Tuple.Create("UnitCost", "Unit cost", "#,##0.00")}
            Dim col = UiHelpers.AddColumn(_grid, spec.Item1, spec.Item2, If(spec.Item1 = "UnitCost", 75, 66), spec.Item3, alignRight:=True)
            col.ReadOnly = False
            col.DefaultCellStyle.BackColor = Theme.FromHex("#FFF8F1")
            col.DefaultCellStyle.Font = Theme.FontBodySemibold
        Next
        UiHelpers.AddColumn(_grid, "GoodValue", "Value", 88, "peso", alignRight:=True)
        _itemsCard.EmptyMessage = "Pick a purchase order to see what is still to receive."

        AddHandler _grid.CellParsing,
            Sub(s, e)
                Dim name = _grid.Columns(e.ColumnIndex).Name
                If name <> "GoodQty" AndAlso name <> "DamagedQty" AndAlso name <> "UnitCost" Then Return
                Dim text = Convert.ToString(e.Value, CultureInfo.InvariantCulture)
                Dim v As Decimal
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
        AddHandler _grid.CellFormatting,
            Sub(s, e)
                If e.RowIndex < 0 OrElse e.RowIndex >= _rows.Count Then Return
                Dim row = _rows(e.RowIndex)
                Dim name = _grid.Columns(e.ColumnIndex).Name
                If row.Remaining <= 0D Then
                    e.CellStyle.ForeColor = Theme.Muted
                    e.CellStyle.SelectionForeColor = Theme.Muted
                End If
                If (name = "GoodQty" AndAlso row.GoodQty = 0D) OrElse (name = "DamagedQty" AndAlso row.DamagedQty = 0D) Then
                    e.Value = ""
                    e.FormattingApplied = True
                End If
                If name = "DamagedQty" AndAlso row.DamagedQty > 0D Then
                    e.CellStyle.ForeColor = Theme.FromHex("#B91C1C")
                    e.CellStyle.SelectionForeColor = Theme.FromHex("#B91C1C")
                End If
                If name = "UnitCost" AndAlso row.UnitCost <> row.PoCost Then
                    e.CellStyle.ForeColor = Theme.FromHex("#9A3412")
                    e.CellStyle.SelectionForeColor = Theme.FromHex("#9A3412")
                End If
            End Sub
        AddHandler _grid.CellToolTipTextNeeded,
            Sub(s, e)
                If e.RowIndex < 0 OrElse e.RowIndex >= _rows.Count OrElse _grid.Columns(e.ColumnIndex).Name <> "UnitCost" Then Return
                e.ToolTipText = "PO cost " & UiHelpers.FormatPeso(_rows(e.RowIndex).PoCost) & ". The product cost becomes the cost entered here."
            End Sub

        Dim r = _recent.Grid
        r.AutoGenerateColumns = False
        UiHelpers.CompactGrid(r, 4)
        AddHandler r.CellFormatting,
            Sub(s, e)
                e.CellStyle.Font = Theme.FontLabel
                ' Receipts with damaged-on-arrival units in red (details in the tooltip).
                Dim gr = If(e.RowIndex >= 0, TryCast(r.Rows(e.RowIndex).DataBoundItem, GoodsReceipt), Nothing)
                If gr IsNot Nothing AndAlso gr.DamagedQty > 0D Then
                    e.CellStyle.ForeColor = Theme.FromHex("#B91C1C")
                    e.CellStyle.SelectionForeColor = Theme.FromHex("#B91C1C")
                End If
            End Sub
        UiHelpers.AddColumn(r, "GrNo", "Receipt", 100)
        UiHelpers.AddColumn(r, "PoNo", "PO", 100)
        UiHelpers.AddColumn(r, "GoodValue", "Value", 85, "peso", alignRight:=True)
        _recent.EmptyMessage = "No deliveries in the last 30 days."
        AddHandler r.CellToolTipTextNeeded,
            Sub(s, e)
                If e.RowIndex < 0 Then Return
                Dim gr = TryCast(r.Rows(e.RowIndex).DataBoundItem, GoodsReceipt)
                If gr IsNot Nothing Then e.ToolTipText = gr.ReceivedAt.ToString("MMM d, yyyy h:mm tt", CultureInfo.InvariantCulture) & " · " & gr.SupplierName &
                                                         If(gr.DamagedQty > 0D, " · " & UiHelpers.FormatQty(gr.DamagedQty) & " damaged on arrival", "") &
                                                         " (double-click for details)"
            End Sub
        _recent.Preview.Title = "Goods receipts"
        _recent.Preview.Icon = Icons.Receive
        _recent.Preview.ExtraFields =
            Function(o)
                Dim gr = DirectCast(o, GoodsReceipt)
                Return {New PreviewField("Supplier", gr.SupplierName),
                        New PreviewField("Supplier DR no.", gr.SupplierDrNo),
                        New PreviewField("Received", gr.ReceivedAt.ToString("MMM d, yyyy h:mm tt", CultureInfo.InvariantCulture) & " by " & gr.ReceivedByName),
                        New PreviewField("Lines", gr.LineCount.ToString(CultureInfo.InvariantCulture)),
                        New PreviewField("Good qty", UiHelpers.FormatQty(gr.GoodQty)),
                        New PreviewField("Damaged on arrival", If(gr.DamagedQty > 0D, UiHelpers.FormatQty(gr.DamagedQty), "None")),
                        New PreviewField("Remarks", gr.Remarks, wide:=True)}
            End Function
    End Sub

    Public Overrides Sub ApplyTheme(p As ModulePalette)
        MyBase.ApplyTheme(p)
        _lblTotal.ForeColor = p.Accent
    End Sub

#End Region

#Region "Loading"

    Protected Overrides Sub OnLoad(e As EventArgs)
        MyBase.OnLoad(e)
        If DesignMode Then Return
        If ReadOnlyMode Then
            _btnPost.Visible = False
            _btnFill.Visible = False
            _grid.ReadOnly = True
        End If
        Dim requested = RequestedPoId
        RequestedPoId = Nothing
        LoadOrders(requested)
        LoadRecent()
    End Sub

    Private Async Sub LoadOrders(selectPoId As Integer?, Optional quiet As Boolean = False)
        Dim list As List(Of PurchaseOrder)
        Try
            list = Await Task.Run(Function() _service.GetReceivablePurchaseOrders())
        Catch ex As Exception
            If IsDisposed OrElse quiet Then Return
            UiHelpers.ShowFailure("The purchase orders could not be loaded.", ex)
            Return
        End Try
        If IsDisposed Then Return
        _orders = list
        _cboPo.SetItems(list, -1)
        If list.Count = 0 Then
            _poInfo.ForeColor = Theme.Muted
            _poInfo.Text = "No approved purchase orders are waiting for a delivery."
            ShowPo(Nothing)
            Return
        End If
        If selectPoId.HasValue AndAlso _cboPo.SelectWhere(Function(o) DirectCast(o, PurchaseOrder).PoId = selectPoId.Value) Then Return
        ShowPo(Nothing)
        _poInfo.ForeColor = Theme.TextSecondary
        _poInfo.Text = list.Count & " purchase order(s) waiting for deliveries" &
                       If(list.Any(Function(p) p.IsOverdue), " · " & list.Where(Function(p) p.IsOverdue).Count() & " overdue", "") & ". Pick one above."
    End Sub

    Private Sub LoadRecent()
        Dim unused = LoadRecentAsync(quiet:=False)
    End Sub

    Public Overrides ReadOnly Property SupportsLiveRefresh As Boolean
        Get
            Return True
        End Get
    End Property

    ''' <summary>
    ''' Auto-refresh: the recent receipts, and the waiting purchase orders while none is picked
    ''' (a delivery being typed in is never touched).
    ''' </summary>
    Public Overrides Async Function RefreshLiveAsync() As Task
        If _cboPo.SelectedItem Is Nothing Then LoadOrders(Nothing, quiet:=True)
        Await LoadRecentAsync(quiet:=True)
    End Function

    Private Async Function LoadRecentAsync(quiet As Boolean) As Task
        If Not quiet Then _recent.IsLoading = True
        Dim list As List(Of GoodsReceipt)
        Try
            list = Await Task.Run(Function() _service.GetReceipts(DateTime.Today.AddDays(-29)))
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
        _recent.Subtitle = "Last 30 days · " & list.Count & " receipt(s) · " & UiHelpers.FormatPeso(list.Sum(Function(g) g.GoodValue), 0)
    End Function

    Private Async Sub PoChanged()
        Dim picked = TryCast(_cboPo.SelectedItem, PurchaseOrder)
        If picked Is Nothing Then
            ShowPo(Nothing)
            Return
        End If
        _itemsCard.IsLoading = True
        Dim po As PurchaseOrder
        Try
            po = Await Task.Run(Function() _service.GetPurchaseOrder(picked.PoId))
        Catch ex As Exception
            If IsDisposed Then Return
            _itemsCard.IsLoading = False
            UiHelpers.ShowFailure("The purchase order could not be loaded.", ex)
            Return
        End Try
        If IsDisposed OrElse Not ReferenceEquals(_cboPo.SelectedItem, picked) Then Return
        _itemsCard.IsLoading = False
        ShowPo(po)
    End Sub

    Private Sub ShowPo(po As PurchaseOrder)
        _po = po
        _rows.Clear()
        If po Is Nothing Then
            _itemsCard.SetList(Nothing)
            _itemsCard.Subtitle = ""
            UpdateTotals()
            Return
        End If
        _poInfo.ForeColor = If(po.IsOverdue, Theme.Danger, Theme.TextSecondary)
        _poInfo.Text = po.SupplierName & "  ·  " & po.StatusText & "  ·  ordered " & po.OrderDate.ToString("MMM d", CultureInfo.InvariantCulture) &
                       If(po.ExpectedDate.HasValue, "  ·  expected " & po.ExpectedDate.Value.ToString("MMM d, yyyy", CultureInfo.InvariantCulture) &
                                                    If(po.IsOverdue, " (overdue)", ""), "") &
                       "  ·  " & UiHelpers.FormatPeso(po.TotalAmount) & If(po.ReceivedText.Length > 0, "  ·  " & po.ReceivedText & " received", "")
        For Each i In po.Items
            _rows.Add(New ReceiveRow(i))
        Next
        _itemsCard.SetList(_rows)
        _itemsCard.Subtitle = "Type what arrived: good units go to stock, damaged ones to Damaged stock. Edit the cost if the invoice differs."
        If Not ReadOnlyMode Then
            For Each colName In {"GoodQty", "DamagedQty", "UnitCost"}
                _grid.Columns(colName).ReadOnly = False
            Next
            Dim first = _rows.FirstOrDefault(Function(r) r.Remaining > 0D)
            If first IsNot Nothing Then
                _grid.Focus()
                _grid.CurrentCell = _grid.Rows(_rows.IndexOf(first)).Cells("GoodQty")
            End If
        End If
        UpdateTotals()
    End Sub

#End Region

#Region "Editing and posting"

    Private Sub Grid_CellValidating(sender As Object, e As DataGridViewCellValidatingEventArgs)
        If e.RowIndex < 0 OrElse e.RowIndex >= _rows.Count OrElse Not _grid.IsCurrentCellInEditMode Then Return
        Dim name = _grid.Columns(e.ColumnIndex).Name
        If name <> "GoodQty" AndAlso name <> "DamagedQty" AndAlso name <> "UnitCost" Then Return
        Dim row = _rows(e.RowIndex)
        Dim text = Convert.ToString(e.FormattedValue, CultureInfo.InvariantCulture).Trim()
        If text.Length = 0 Then Return
        Dim v As Decimal
        If Not UiHelpers.TryParseDecimal(text, v) OrElse v < 0D Then
            e.Cancel = True
            ShowNote("Enter a number of 0 or more.", True)
            Return
        End If
        If name = "UnitCost" Then Return
        If v <> Math.Truncate(v) AndAlso Not AllowsDecimalQty(row.Unit) Then
            e.Cancel = True
            ShowNote(row.ProductName & " is counted per " & row.Unit & ": use a whole number.", True)
            Return
        End If
        Dim other = If(name = "GoodQty", row.DamagedQty, row.GoodQty)
        If v + other > row.Remaining Then
            e.Cancel = True
            ShowNote("Over-receiving: only " & UiHelpers.FormatQty(row.Remaining) & " " & row.Unit & " of " & row.ProductName &
                     " are still to receive (good + damaged).", True)
        End If
    End Sub

    Private Sub ShowNote(text As String, isProblem As Boolean)
        _lblNote.ForeColor = If(isProblem, Theme.Danger, Theme.Muted)
        _lblNote.Text = text
    End Sub

    Private Sub UpdateTotals()
        Dim lines = _rows.Where(Function(r) r.GoodQty + r.DamagedQty > 0D).ToList()
        _lblTotal.Text = UiHelpers.FormatPeso(lines.Sum(Function(r) r.GoodValue))
        _lblTotal.ForeColor = Theme.Current.Accent
        Dim damaged = lines.Where(Function(r) r.DamagedQty > 0D).Count()
        Dim willComplete = _rows.Count > 0 AndAlso _rows.All(Function(r) r.LeftAfter <= 0D)
        ShowNote(If(lines.Count = 0, "Nothing entered yet",
                    lines.Count & If(lines.Count = 1, " line", " lines") & If(damaged > 0, " · " & damaged & " with damage", "") &
                    If(willComplete, " · completes the PO", " · partial delivery")), False)
        Dim canPost = Not ReadOnlyMode AndAlso _po IsNot Nothing AndAlso lines.Count > 0
        _btnPost.Enabled = canPost
        _btnFill.Enabled = Not ReadOnlyMode AndAlso _po IsNot Nothing AndAlso _rows.Any(Function(r) r.Remaining > 0D)
    End Sub

    ''' <summary>Sets every line's good quantity to what is still to receive (the whole rest arrived in good order).</summary>
    Private Sub FillRemaining()
        If _grid.IsCurrentCellInEditMode AndAlso Not _grid.EndEdit() Then Return
        For Each r In _rows
            r.GoodQty = Math.Max(0D, r.Remaining - r.DamagedQty)
        Next
        _grid.Invalidate()
    End Sub

    Private Async Sub PostReceipt()
        If _po Is Nothing Then Return
        If _grid.IsCurrentCellInEditMode AndAlso Not _grid.EndEdit() Then Return
        Dim lines = _rows.Where(Function(r) r.GoodQty + r.DamagedQty > 0D).ToList()
        If lines.Count = 0 Then Return
        Dim damaged = lines.Where(Function(r) r.DamagedQty > 0D).ToList()
        If damaged.Count > 0 AndAlso _txtDamage.Text.Trim().Length = 0 Then
            UiHelpers.ShowWarning("Enter a damage note for the damaged units (e.g. ""Torn bags"").")
            _txtDamage.Focus()
            Return
        End If
        Dim summary = String.Join(Environment.NewLine, lines.Select(
            Function(r) "• " & r.ProductName & ": " & UiHelpers.FormatQty(r.GoodQty) & " " & r.Unit & " good" &
                        If(r.DamagedQty > 0D, " + " & UiHelpers.FormatQty(r.DamagedQty) & " damaged", "") &
                        " @ " & UiHelpers.FormatPeso(r.UnitCost) & If(r.UnitCost <> r.PoCost, " (PO " & UiHelpers.FormatPeso(r.PoCost) & ")", "")))
        If Not UiHelpers.Confirm("Post this delivery for " & _po.PoNo & " (" & _po.SupplierName & ")?" & Environment.NewLine & Environment.NewLine &
                                 summary & Environment.NewLine & Environment.NewLine &
                                 "Into stock: " & UiHelpers.FormatPeso(lines.Sum(Function(r) r.GoodValue)) & " at cost.") Then Return

        Dim poId = _po.PoId
        Dim dr = _txtDr.Text
        Dim remarks = _txtRemarks.Text
        Dim damageNote = _txtDamage.Text
        Dim requests = lines.Select(Function(r) New ReceiveLineRequest With {
            .PoItemId = r.Item.PoItemId, .QtyGood = r.GoodQty, .QtyDamaged = r.DamagedQty, .UnitCost = r.UnitCost}).ToList()
        _btnPost.Enabled = False
        UseWaitCursor = True
        Dim result As ReceiveResult = Nothing
        Dim failure As Exception = Nothing
        Try
            result = Await Task.Run(Function() _service.ReceiveGoods(poId, dr, remarks, damageNote, requests))
        Catch ex As Exception
            failure = ex
        End Try
        If IsDisposed Then Return
        UseWaitCursor = False
        If failure IsNot Nothing Then
            UpdateTotals()
            UiHelpers.ShowFailure("The delivery was not posted.", failure)
            Return
        End If

        UiHelpers.ShowInfo(result.GrNo & " was posted for " & result.PoNo & "." & Environment.NewLine & Environment.NewLine &
                           result.LineCount & " line(s), " & UiHelpers.FormatPeso(result.GoodValue) & " into stock." &
                           If(result.DamagedLines > 0, Environment.NewLine & result.DamagedLines & " line(s) recorded as damaged on arrival (Damaged stock).", "") &
                           If(result.CostChanges.Count > 0, Environment.NewLine & Environment.NewLine & "Cost updated:" & Environment.NewLine & "• " &
                              String.Join(Environment.NewLine & "• ", result.CostChanges), "") &
                           Environment.NewLine & Environment.NewLine & "The PO is now " & ProcurementStatus.DisplayText(result.PoStatus).ToLowerInvariant() & ".")
        _txtDr.Text = ""
        _txtRemarks.Text = ""
        _txtDamage.Text = ""
        LoadRecent()
        LoadOrders(If(result.PoStatus = ProcurementStatus.PoReceived, CType(Nothing, Integer?), poId))
    End Sub

#End Region

End Class
