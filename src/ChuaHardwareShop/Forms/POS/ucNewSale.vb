Option Strict On
Option Explicit On

Imports System.ComponentModel
Imports System.Drawing.Drawing2D
Imports System.Globalization
Imports System.Text.RegularExpressions

''' <summary>
''' New sale (Plan.md 8.2), a keyboard-first cashier screen:
''' <list type="bullet">
''' <item>Left: a large search bar (barcode scan + Enter adds; typing a name or SKU opens a drop-down with a stock badge;
''' "3*code" adds 3) above the cart grid (40 px rows; Qty and Discount are edited in place).</item>
''' <item>Right: the totals card (subtotal, discount, VAT, TOTAL in 28 pt accent) and the large Pay button.</item>
''' <item>Keys: F2 search · F4 quantity · F8 discount · F12 pay · Del remove line · Esc cancel.</item>
''' </list>
''' The cart survives page switches for the same user. Saving goes through <see cref="SalesService.CompleteSale"/>.
''' </summary>
Public Class ucNewSale
    Inherits PageBase

    ' Only "*" is a multiplier: "x" would turn a size search like "2 x 4" (Coco Lumber 2 x 4 in) into qty 2 of "4".
    Private Shared ReadOnly MultiplierPattern As New Regex("^\s*(\d+(?:\.\d+)?)\s*\*\s*(.+)$", RegexOptions.CultureInvariant)

    ' The cart kept while the cashier visits other pages (same user only).
    Private Shared _parkedUserId As Integer
    Private Shared _parkedLines As List(Of CartLine)
    Private Shared _parkedCustomer As String

    Private ReadOnly _service As New SalesService()
    Private ReadOnly _cart As New BindingList(Of CartLine)
    Private ReadOnly _searchTimer As New Timer With {.Interval = 220}
    Private ReadOnly _statusTimer As New Timer With {.Interval = 7000}
    Private _searchVersion As Integer
    Private _navigated As Boolean
    Private _busy As Boolean
    Private _lastSale As Sale

    ' Left column
    Private ReadOnly _search As New ModernTextBox With {.Icon = Icons.Search, .Dock = DockStyle.Fill, .MaxLength = 100,
                                                        .PlaceholderText = "Scan a barcode, or type a product name or SKU  (F2)"}
    Private ReadOnly _searchHint As New Label With {.AutoSize = True, .Font = Theme.FontCaption, .ForeColor = Theme.Muted, .UseMnemonic = False,
                                                    .Text = "Enter adds  ·  3*code adds 3", .Anchor = AnchorStyles.Right, .Margin = New Padding(12, 0, 4, 0)}
    Private ReadOnly _dropDown As New ProductDropDown()
    Private ReadOnly _cartCard As New ShadowPanel With {.Dock = DockStyle.Fill, .HoverEnabled = False}
    Private ReadOnly _cartHeader As New CardHeader With {.Title = "Cart"}
    Private ReadOnly _grid As New DataGridView With {.Dock = DockStyle.Fill}
    Private ReadOnly _cartEmpty As New EmptyState With {.Dock = DockStyle.Fill, .Icon = Icons.Cart, .Title = "The cart is empty",
                                                        .Message = "Scan a barcode or search for a product to start the sale."}
    Private ReadOnly _btnQty As New Button With {.Text = "Qty  F4", .Height = 34, .Width = 84, .Margin = New Padding(6, 0, 0, 0)}
    Private ReadOnly _btnDiscount As New Button With {.Text = "Discount  F8", .Height = 34, .Width = 112, .Margin = New Padding(6, 0, 0, 0)}
    Private ReadOnly _btnRemove As New Button With {.Text = "Remove  Del", .Height = 34, .Width = 108, .Margin = New Padding(6, 0, 0, 0)}
    Private ReadOnly _status As New Label With {.Dock = DockStyle.Fill, .Font = Theme.FontBodySemibold, .ForeColor = Theme.Muted,
                                                .TextAlign = ContentAlignment.MiddleLeft, .UseMnemonic = False, .AutoEllipsis = True,
                                                .Padding = New Padding(8, 0, 0, 0)}

    ' Right column
    Private ReadOnly _totalsCard As New ShadowPanel With {.Dock = DockStyle.Fill, .HoverEnabled = False, .Padding = New Padding(20, 16, 20, 16)}
    Private ReadOnly _totalsHeader As New CardHeader With {.Title = "Current sale"}
    Private ReadOnly _lblItems As Label = ValueLabel()
    Private ReadOnly _lblSubtotal As Label = ValueLabel()
    Private ReadOnly _lblDiscount As Label = ValueLabel()
    Private ReadOnly _lblVatable As Label = ValueLabel()
    Private ReadOnly _lblVat As Label = ValueLabel()
    Private ReadOnly _lblVatCaption As Label = CaptionLabel("VAT")
    Private ReadOnly _lblTotal As New Label With {.Dock = DockStyle.Fill, .Font = New Font(Theme.SemiboldFamilyName, 28.0F), .UseMnemonic = False,
                                                  .TextAlign = ContentAlignment.MiddleRight, .AutoEllipsis = True, .Text = UiHelpers.FormatPeso(0D)}
    Private ReadOnly _customer As New ModernTextBox With {.Dock = DockStyle.Top, .PlaceholderText = "Customer name (optional)", .MaxLength = 150}
    Private ReadOnly _btnPay As New Button With {.Text = "Pay   F12", .Dock = DockStyle.Fill, .Height = 56}
    Private ReadOnly _btnCancel As New Button With {.Text = "Cancel sale   Esc", .Dock = DockStyle.Fill, .Height = 42}
    Private ReadOnly _lastSaleBanner As New LastSaleBanner With {.Dock = DockStyle.Fill, .Visible = False}

    Public Sub New()
        SuspendLayout()
        BuildLayout()
        ConfigureGrid()
        ResumeLayout(True)

        AddHandler _search.TextChanged, AddressOf Search_TextChanged
        AddHandler _search.KeyDown, AddressOf Search_KeyDown
        AddHandler _searchTimer.Tick, AddressOf SearchTimer_Tick
        AddHandler _statusTimer.Tick, Sub(s, e) SetStatus("", False)
        AddHandler _dropDown.ItemChosen, Sub(s, p) AddProduct(p, 1D)
        AddHandler _cart.ListChanged, Sub(s, e) UpdateTotals()
        AddHandler _btnPay.Click, Sub(s, e) Pay()
        AddHandler _btnCancel.Click, Sub(s, e) CancelSale()
        AddHandler _btnQty.Click, Sub(s, e) EditCurrent("Qty")
        AddHandler _btnDiscount.Click, Sub(s, e) EditCurrent("Discount")
        AddHandler _btnRemove.Click, Sub(s, e) RemoveCurrent()
        AddHandler _lastSaleBanner.ReprintClicked, Sub(s, e) ReprintLast()
        UpdateTotals()
    End Sub

#Region "Layout"

    Private Shared Function ValueLabel() As Label
        Return New Label With {.Dock = DockStyle.Fill, .Font = Theme.FontBodySemibold, .ForeColor = Theme.Ink, .UseMnemonic = False,
                               .TextAlign = ContentAlignment.MiddleRight}
    End Function

    Private Shared Function CaptionLabel(text As String) As Label
        Return New Label With {.Dock = DockStyle.Fill, .Font = Theme.FontBody, .ForeColor = Theme.TextSecondary, .UseMnemonic = False,
                               .TextAlign = ContentAlignment.MiddleLeft, .Text = text}
    End Function

    Private Shared Function Grid(cols As Integer, rows As Integer) As TableLayoutPanel
        Dim t As New TableLayoutPanel With {.Dock = DockStyle.Fill, .ColumnCount = cols, .RowCount = rows, .BackColor = Color.Transparent,
                                            .Margin = Padding.Empty, .Padding = Padding.Empty}
        UiHelpers.EnableDoubleBuffer(t)
        Return t
    End Function

    Private Sub BuildLayout()
        Dim root = Grid(2, 1)
        root.Padding = New Padding(16, 14, 16, 10)
        root.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 66))
        root.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 34))
        root.RowStyles.Add(New RowStyle(SizeType.Percent, 100))

        ' ---- Left: search card, cart card, status line
        Dim left = Grid(1, 3)
        left.RowStyles.Add(New RowStyle(SizeType.Absolute, 88))
        left.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        left.RowStyles.Add(New RowStyle(SizeType.Absolute, 30))
        left.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))

        Dim searchCard As New ShadowPanel With {.Dock = DockStyle.Fill, .HoverEnabled = False, .Padding = New Padding(14, 10, 14, 8)}
        Dim searchRow = Grid(2, 1)
        searchRow.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        searchRow.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        searchRow.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        searchRow.BackColor = Theme.Card
        _search.TextBox.Font = New Font(Theme.FontFamilyName, 13.0F)
        searchRow.Controls.Add(_search, 0, 0)
        searchRow.Controls.Add(_searchHint, 1, 0)
        searchCard.Controls.Add(searchRow)

        For Each b In {_btnQty, _btnDiscount, _btnRemove}
            UiHelpers.StyleSecondaryButton(b)
            b.Height = 34
            b.Font = Theme.FontLabelSemibold
            _cartHeader.Actions.Controls.Add(b)
        Next
        _cartHeader.Subtitle = "No items"
        Dim cartBody As New Panel With {.Dock = DockStyle.Fill, .BackColor = Theme.Card, .Padding = New Padding(0, 8, 0, 0)}
        cartBody.Controls.Add(_grid)
        cartBody.Controls.Add(_cartEmpty)
        _cartCard.Controls.Add(cartBody)
        _cartCard.Controls.Add(_cartHeader)

        left.Controls.Add(searchCard, 0, 0)
        left.Controls.Add(_cartCard, 0, 1)
        left.Controls.Add(_status, 0, 2)

        ' ---- Right: totals card
        Dim right = Grid(1, 11)
        right.BackColor = Theme.Card
        For Each h In {48, 30, 30, 30, 30, 30, 18, 26, 64, 76, -1}
            right.RowStyles.Add(If(h < 0, New RowStyle(SizeType.Percent, 100), New RowStyle(SizeType.Absolute, h)))
        Next
        right.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        right.Controls.Add(_totalsHeader, 0, 0)
        right.Controls.Add(Pair(CaptionLabel("Items"), _lblItems), 0, 1)
        right.Controls.Add(Pair(CaptionLabel("Subtotal"), _lblSubtotal), 0, 2)
        right.Controls.Add(Pair(CaptionLabel("Discount"), _lblDiscount), 0, 3)
        right.Controls.Add(Pair(CaptionLabel("VATable sales"), _lblVatable), 0, 4)
        right.Controls.Add(Pair(_lblVatCaption, _lblVat), 0, 5)
        Dim rule As New Panel With {.Dock = DockStyle.Fill, .BackColor = Theme.Card, .Margin = Padding.Empty}
        AddHandler rule.Paint, Sub(s, e)
                                   Using pen As New Pen(Theme.Border) With {.DashStyle = DashStyle.Dash}
                                       e.Graphics.DrawLine(pen, 0, rule.Height \ 2, rule.Width, rule.Height \ 2)
                                   End Using
                               End Sub
        right.Controls.Add(rule, 0, 6)
        Dim totalCaption = CaptionLabel("TOTAL")
        totalCaption.Font = Theme.FontLabelSemibold
        totalCaption.ForeColor = Theme.Muted
        right.Controls.Add(totalCaption, 0, 7)
        right.Controls.Add(_lblTotal, 0, 8)
        right.Controls.Add(_lastSaleBanner, 0, 9)

        ' Bottom block: customer, Pay, Cancel, key legend (docked from the bottom up).
        Dim bottom As New Panel With {.Dock = DockStyle.Fill, .BackColor = Theme.Card, .Margin = Padding.Empty}
        Dim legend As New Label With {.Dock = DockStyle.Bottom, .Height = 40, .Font = Theme.FontCaption, .ForeColor = Theme.Muted,
                                      .TextAlign = ContentAlignment.MiddleCenter, .UseMnemonic = False,
                                      .Text = "F2 Search   F4 Qty   F8 Discount   F12 Pay" & Environment.NewLine & "Del Remove line   Esc Cancel"}
        Dim cancelHost As New Panel With {.Dock = DockStyle.Bottom, .Height = 50, .Padding = New Padding(0, 8, 0, 0), .BackColor = Theme.Card}
        cancelHost.Controls.Add(_btnCancel)
        Dim payHost As New Panel With {.Dock = DockStyle.Bottom, .Height = 64, .Padding = New Padding(0, 8, 0, 0), .BackColor = Theme.Card}
        payHost.Controls.Add(_btnPay)
        Dim customerCaption As New Label With {.Dock = DockStyle.Top, .Height = 20, .Text = "Customer", .Font = Theme.FontLabelSemibold,
                                               .ForeColor = Theme.TextSecondary, .UseMnemonic = False}
        Dim customerHost As New Panel With {.Dock = DockStyle.Bottom, .Height = 74, .BackColor = Theme.Card}
        customerHost.Controls.Add(_customer)
        customerHost.Controls.Add(customerCaption)
        bottom.Controls.Add(customerHost)
        bottom.Controls.Add(payHost)
        bottom.Controls.Add(cancelHost)
        bottom.Controls.Add(legend)
        right.Controls.Add(bottom, 0, 10)
        _totalsCard.Controls.Add(right)

        UiHelpers.StyleAccentButton(_btnPay)
        _btnPay.Font = New Font(Theme.SemiboldFamilyName, 14.0F)
        UiHelpers.StyleSecondaryButton(_btnCancel)

        root.Controls.Add(left, 0, 0)
        root.Controls.Add(_totalsCard, 1, 0)
        Controls.Add(root)
        Controls.Add(_dropDown)
        _dropDown.BringToFront()
        AutoScroll = True
        ModernScroll.Attach(Me)
        AutoScrollMinSize = New Size(1000, 600)
    End Sub

    Private Shared Function Pair(caption As Label, value As Label) As TableLayoutPanel
        Dim t = Grid(2, 1)
        t.BackColor = Theme.Card
        t.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 55))
        t.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 45))
        t.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        t.Controls.Add(caption, 0, 0)
        t.Controls.Add(value, 1, 0)
        Return t
    End Function

    Private Sub ConfigureGrid()
        UiHelpers.StyleGrid(_grid, AppModule.POS)
        _grid.AutoGenerateColumns = False
        _grid.ReadOnly = False
        _grid.EditMode = DataGridViewEditMode.EditOnKeystrokeOrF2
        _grid.Font = Theme.FontInput
        _grid.DefaultCellStyle.Font = Theme.FontInput
        _grid.RowTemplate.Height = 40
        _grid.StandardTab = True

        Dim num = UiHelpers.AddColumn(_grid, "", "#", 36, name:="No")
        num.DefaultCellStyle.ForeColor = Theme.Muted
        UiHelpers.AddColumn(_grid, "Name", "Product", 230)
        AddHandler _grid.CellToolTipTextNeeded,
            Sub(s, e)
                If e.RowIndex >= 0 AndAlso e.RowIndex < _cart.Count AndAlso e.ColumnIndex >= 0 AndAlso _grid.Columns(e.ColumnIndex).Name = "Name" Then
                    e.ToolTipText = _cart(e.RowIndex).Name & "  ·  SKU " & _cart(e.RowIndex).Sku & "  ·  " &
                                    UiHelpers.FormatQty(_cart(e.RowIndex).StockOnHand) & " " & _cart(e.RowIndex).Unit & " in stock"
                End If
            End Sub
        UiHelpers.AddColumn(_grid, "UnitPrice", "Price", 100, "peso", alignRight:=True)
        Dim qty = UiHelpers.AddColumn(_grid, "Qty", "Qty", 70, "#,##0.###", alignRight:=True)
        qty.ReadOnly = False
        qty.DefaultCellStyle.Font = New Font(Theme.SemiboldFamilyName, 10.5F)
        UiHelpers.AddColumn(_grid, "Unit", "Unit", 58)
        Dim disc = UiHelpers.AddColumn(_grid, "Discount", "Discount", 88, "peso", alignRight:=True)
        disc.ReadOnly = False
        Dim total = UiHelpers.AddColumn(_grid, "LineTotal", "Total", 105, "peso", alignRight:=True)
        total.DefaultCellStyle.Font = New Font(Theme.SemiboldFamilyName, 10.5F)
        Dim remove = UiHelpers.AddColumn(_grid, "", "", 40, name:="Remove")
        remove.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter
        remove.DefaultCellStyle.ForeColor = Theme.Muted
        remove.ToolTipText = "Remove line (Del)"

        ' Editable cells get a faint tint so the cashier sees where to type.
        For Each c In {qty, disc}
            c.DefaultCellStyle.BackColor = Theme.FromHex("#F6FBF9")
        Next
        _grid.DataSource = _cart

        AddHandler _grid.CellFormatting, AddressOf Grid_CellFormatting
        AddHandler _grid.CellParsing, AddressOf Grid_CellParsing
        AddHandler _grid.CellValidating, AddressOf Grid_CellValidating
        AddHandler _grid.CellEndEdit, Sub(s, e) BeginInvoke(New Action(AddressOf FocusSearch))
        AddHandler _grid.DataError, Sub(s, e)
                                        e.ThrowException = False
                                        SetStatus("Enter a number.", True)
                                    End Sub
        AddHandler _grid.CellClick, Sub(s, e)
                                        If e.RowIndex >= 0 AndAlso e.ColumnIndex >= 0 AndAlso _grid.Columns(e.ColumnIndex).Name = "Remove" Then RemoveAt(e.RowIndex)
                                    End Sub
        AddHandler _grid.CellMouseEnter, Sub(s, e)
                                             _grid.Cursor = If(e.RowIndex >= 0 AndAlso e.ColumnIndex >= 0 AndAlso _grid.Columns(e.ColumnIndex).Name = "Remove",
                                                               Cursors.Hand, Cursors.Default)
                                         End Sub
        AddHandler _grid.EditingControlShowing, Sub(s, e)
                                                    Dim tb = TryCast(e.Control, TextBox)
                                                    If tb IsNot Nothing Then tb.TextAlign = HorizontalAlignment.Right
                                                End Sub
    End Sub

    Public Overrides Sub ApplyTheme(p As ModulePalette)
        MyBase.ApplyTheme(p)
        _lblTotal.ForeColor = p.Accent
        UiHelpers.StyleGrid(_grid, p.Module)
        _grid.RowTemplate.Height = 40
        For Each r As DataGridViewRow In _grid.Rows
            r.Height = 40
        Next
        _grid.Font = Theme.FontInput
        _grid.DefaultCellStyle.Font = Theme.FontInput
    End Sub

#End Region

#Region "Lifecycle"

    Protected Overrides Sub OnLoad(e As EventArgs)
        MyBase.OnLoad(e)
        If DesignMode OrElse Not Session.IsLoggedIn Then Return
        _totalsHeader.Subtitle = Session.CurrentUser.FullName & "  ·  " & DateTime.Now.ToString("MMM d, yyyy", CultureInfo.InvariantCulture)
        RestoreParkedCart()
        BeginInvoke(New Action(AddressOf FocusSearch))
    End Sub

    Public Overrides ReadOnly Property SupportsLiveRefresh As Boolean
        Get
            Return True
        End Get
    End Property

    ''' <summary>
    ''' Auto-refresh: the stock on hand of the items in the cart (other tills sell too). Prices are re-checked
    ''' at Pay, so the total never changes under the cashier; nothing is done while a cell is being edited.
    ''' </summary>
    Public Overrides Async Function RefreshLiveAsync() As Task
        If _busy OrElse _cart.Count = 0 OrElse _grid.IsCurrentCellInEditMode Then Return
        Dim ids = _cart.Select(Function(l) l.ProductId).Distinct().ToList()
        Dim fresh = Await Task.Run(Function() _service.RefreshProducts(ids))
        If IsDisposed OrElse _busy Then Return
        For Each l In _cart
            Dim p = fresh.FirstOrDefault(Function(x) x.ProductId = l.ProductId)
            If p IsNot Nothing Then l.StockOnHand = p.StockQty
        Next
        _grid.Invalidate()
    End Function

    ''' <summary>Keeps the cart when the cashier opens another page; it comes back on return (same user).</summary>
    Private Sub ParkCart()
        If Not Session.IsLoggedIn Then Return
        _parkedUserId = Session.UserId
        _parkedLines = If(_cart.Count > 0, _cart.ToList(), Nothing)
        _parkedCustomer = _customer.Text
    End Sub

    Private Sub RestoreParkedCart()
        If _parkedLines Is Nothing OrElse _parkedUserId <> Session.UserId Then
            _parkedLines = Nothing
            Return
        End If
        For Each l In _parkedLines
            _cart.Add(l)
        Next
        _customer.Text = If(_parkedCustomer, "")
        _parkedLines = Nothing
        SetStatus("The cart you left open was restored (" & _cart.Count & " line(s)).", False)
    End Sub

    Private Sub FocusSearch()
        If IsDisposed Then Return
        _search.Focus()
        _search.TextBox.SelectAll()
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then
            ParkCart()
            _searchTimer.Stop()
            _searchTimer.Dispose()
            _statusTimer.Stop()
            _statusTimer.Dispose()
        End If
        MyBase.Dispose(disposing)
    End Sub

#End Region

#Region "Keyboard"

    Protected Overrides Function ProcessCmdKey(ByRef msg As Message, keyData As Keys) As Boolean
        Dim editing = _grid.IsCurrentCellInEditMode
        Select Case keyData
            Case Keys.F2
                If editing Then _grid.CancelEdit() : _grid.EndEdit()
                HideDropDown()
                FocusSearch()
                Return True
            Case Keys.F4
                EditCurrent("Qty")
                Return True
            Case Keys.F8
                EditCurrent("Discount")
                Return True
            Case Keys.F12
                Pay()
                Return True
            Case Keys.Escape
                If editing Then Return MyBase.ProcessCmdKey(msg, keyData)     ' Esc cancels the cell edit
                If _dropDown.Visible Then
                    HideDropDown()
                ElseIf _search.Text.Length > 0 AndAlso _search.TextBox.Focused Then
                    _search.Text = ""
                Else
                    CancelSale()
                End If
                Return True
            Case Keys.Delete
                If editing Then Return MyBase.ProcessCmdKey(msg, keyData)
                If (_search.TextBox.Focused AndAlso _search.Text.Length > 0) OrElse _customer.TextBox.Focused Then
                    Return MyBase.ProcessCmdKey(msg, keyData)
                End If
                RemoveCurrent()
                Return True
        End Select
        Return MyBase.ProcessCmdKey(msg, keyData)
    End Function

    Private Sub Search_KeyDown(sender As Object, e As KeyEventArgs)
        Select Case e.KeyCode
            Case Keys.Down
                e.Handled = True
                e.SuppressKeyPress = True
                If _dropDown.Visible Then
                    _dropDown.MoveSelection(1)
                    _navigated = True
                ElseIf _cart.Count > 0 Then
                    _grid.Focus()
                End If
            Case Keys.Up
                e.Handled = True
                e.SuppressKeyPress = True
                If _dropDown.Visible Then
                    _dropDown.MoveSelection(-1)
                    _navigated = True
                End If
            Case Keys.Enter
                e.Handled = True
                e.SuppressKeyPress = True
                HandleEnter()
        End Select
    End Sub

#End Region

#Region "Search and add"

    Private Sub Search_TextChanged(sender As Object, e As EventArgs)
        _navigated = False
        _searchTimer.Stop()
        If _search.Text.Trim().Length < 2 Then
            HideDropDown()
            Return
        End If
        _searchTimer.Start()
    End Sub

    Private Async Sub SearchTimer_Tick(sender As Object, e As EventArgs)
        _searchTimer.Stop()
        Dim qty As Decimal
        Dim text = SplitMultiplier(_search.Text, qty)
        If text.Length < 2 Then Return
        _searchVersion += 1
        Dim version = _searchVersion
        Dim results As List(Of Product)
        Try
            results = Await Task.Run(Function() _service.SearchProducts(text))
        Catch ex As Exception
            If IsDisposed OrElse version <> _searchVersion Then Return
            SetStatus("Search failed: " & ex.Message, True)
            Return
        End Try
        If IsDisposed OrElse version <> _searchVersion Then Return
        ShowDropDown(results, text)
    End Sub

    ''' <summary>"3*4800012345678" -> qty 3, code "4800012345678". No prefix -> qty 1.</summary>
    Private Shared Function SplitMultiplier(text As String, ByRef qty As Decimal) As String
        qty = 1D
        Dim m = MultiplierPattern.Match(If(text, ""))
        If m.Success Then
            Dim q As Decimal
            If Decimal.TryParse(m.Groups(1).Value, NumberStyles.Number, CultureInfo.InvariantCulture, q) AndAlso q > 0D Then
                qty = q
                Return m.Groups(2).Value.Trim()
            End If
        End If
        Return If(text, "").Trim()
    End Function

    ''' <summary>
    ''' Enter in the search bar: a row picked with the arrow keys wins; otherwise an exact barcode / SKU
    ''' (what a scanner sends); otherwise the only search hit, or the drop-down to choose from.
    ''' </summary>
    Private Async Sub HandleEnter()
        _searchTimer.Stop()
        Dim qty As Decimal
        Dim code = SplitMultiplier(_search.Text, qty)
        If code.Length = 0 Then
            If _cart.Count > 0 Then SetStatus("Press F12 to pay.", False)
            Return
        End If
        If _navigated AndAlso _dropDown.Visible AndAlso _dropDown.SelectedProduct IsNot Nothing Then
            AddProduct(_dropDown.SelectedProduct, qty)
            Return
        End If

        _searchVersion += 1
        Dim version = _searchVersion
        Dim found As Product = Nothing
        Dim results As List(Of Product) = Nothing
        Try
            found = Await Task.Run(Function() _service.FindProductByCode(code))
            If found Is Nothing Then results = Await Task.Run(Function() _service.SearchProducts(code))
        Catch ex As Exception
            If IsDisposed Then Return
            UiHelpers.ShowFailure("The product could not be looked up.", ex)
            Return
        End Try
        If IsDisposed OrElse version <> _searchVersion Then Return

        If found IsNot Nothing Then
            AddProduct(found, qty)
        ElseIf results.Count = 1 Then
            AddProduct(results(0), qty)
        ElseIf results.Count > 1 Then
            ShowDropDown(results, code)
            SetStatus(results.Count & " products match. Pick one with ↑ ↓ and Enter.", False)
        Else
            HideDropDown()
            SetStatus("No product matches """ & code & """.", True)
            _search.TextBox.SelectAll()
        End If
    End Sub

    ''' <summary>
    ''' Adds <paramref name="qty"/> of <paramref name="p"/> (or adds to its line). Live stock check: the cart may not
    ''' hold more than is on hand, unless Admin allowed negative stock in Settings.
    ''' </summary>
    Private Sub AddProduct(p As Product, qty As Decimal)
        If p Is Nothing Then Return
        HideDropDown()
        If Not AllowsDecimalQty(p.Unit) AndAlso qty <> Math.Truncate(qty) Then
            SetStatus("""" & p.Name & """ is sold per " & p.Unit & ": use a whole number.", True)
            Return
        End If
        Dim line = _cart.FirstOrDefault(Function(l) l.ProductId = p.ProductId)
        Dim newQty = qty + If(line Is Nothing, 0D, line.Qty)
        If Not AppSettings.AllowNegativeStock AndAlso newQty > p.StockQty Then
            SetStatus(If(p.StockQty <= 0D, """" & p.Name & """ is out of stock.",
                         "Only " & p.StockText & " of """ & p.Name & """ in stock" & If(line Is Nothing, ".", " (" & line.QtyText & " already in the cart).")), True)
            FocusSearch()
            Return
        End If

        Dim priceChanged = line IsNot Nothing AndAlso line.UnitPrice <> p.SellingPrice
        If line Is Nothing Then
            line = CartLine.FromProduct(p, newQty)
            _cart.Add(line)
        Else
            line.StockOnHand = p.StockQty
            line.UnitPrice = p.SellingPrice
            line.Qty = newQty
        End If
        SelectLine(line)
        SetStatus("Added " & UiHelpers.FormatQty(qty) & " " & p.Unit & "  " & p.Name & "  ·  " & UiHelpers.FormatPeso(p.SellingPrice) &
                  If(priceChanged, "  (price updated)", ""), False, success:=True)
        _search.Text = ""
        FocusSearch()
    End Sub

    Private Sub SelectLine(line As CartLine)
        Dim i = _cart.IndexOf(line)
        If i < 0 OrElse i >= _grid.Rows.Count Then Return
        _grid.ClearSelection()
        _grid.Rows(i).Selected = True
        _grid.CurrentCell = _grid.Rows(i).Cells("Name")
    End Sub

    Private Sub ShowDropDown(results As List(Of Product), text As String)
        If results Is Nothing OrElse results.Count = 0 Then
            HideDropDown()
            If text.Length >= 2 Then SetStatus("No product matches """ & text & """.", True)
            Return
        End If
        Dim origin = PointToClient(_search.PointToScreen(Point.Empty))
        _dropDown.SetProducts(results)
        _dropDown.SetBounds(origin.X + 3, origin.Y + _search.Height - 2, _search.Width - 6, _dropDown.PreferredHeightFor(results.Count))
        _dropDown.Visible = True
        _dropDown.BringToFront()
        _navigated = False
    End Sub

    Private Sub HideDropDown()
        _dropDown.Visible = False
    End Sub

#End Region

#Region "Cart grid"

    Private Sub Grid_CellFormatting(sender As Object, e As DataGridViewCellFormattingEventArgs)
        If e.RowIndex < 0 OrElse e.ColumnIndex < 0 Then Return
        Select Case _grid.Columns(e.ColumnIndex).Name
            Case "No"
                e.Value = (e.RowIndex + 1).ToString(CultureInfo.InvariantCulture)
                e.FormattingApplied = True
            Case "Remove"
                e.Value = ChrW(&HD7).ToString()     ' "×" (a String: a Char here raises DataError)
                e.FormattingApplied = True
                e.CellStyle.Font = Theme.FontCardTitle
                e.CellStyle.Padding = Padding.Empty
            Case "Discount"
                If TypeOf e.Value Is Decimal AndAlso CDec(e.Value) = 0D Then
                    e.Value = "–"
                    e.FormattingApplied = True
                    e.CellStyle.ForeColor = Theme.Muted
                End If
            Case "Qty"
                ' Live stock check: a line that takes stock below zero shows in red.
                Dim line = If(e.RowIndex < _cart.Count, _cart(e.RowIndex), Nothing)
                If line IsNot Nothing AndAlso line.StockAfter < 0D Then
                    e.CellStyle.ForeColor = Theme.Danger
                    e.CellStyle.SelectionForeColor = Theme.Danger
                End If
        End Select
    End Sub

    ''' <summary>Accepts "2.5", "1,000" and, for the discount, "10%" of the line amount.</summary>
    Private Sub Grid_CellParsing(sender As Object, e As DataGridViewCellParsingEventArgs)
        If e.RowIndex < 0 OrElse e.RowIndex >= _cart.Count Then Return
        Dim text = Convert.ToString(e.Value, CultureInfo.InvariantCulture).Trim()
        Dim name = _grid.Columns(e.ColumnIndex).Name
        Dim value As Decimal
        If name = "Discount" AndAlso text.EndsWith("%", StringComparison.Ordinal) Then
            If UiHelpers.TryParseDecimal(text.TrimEnd("%"c), value) Then
                e.Value = Math.Round(_cart(e.RowIndex).Gross * value / 100D, 2, MidpointRounding.AwayFromZero)
                e.ParsingApplied = True
            End If
        ElseIf name = "Discount" AndAlso (text.Length = 0 OrElse text = "–") Then
            e.Value = 0D
            e.ParsingApplied = True
        ElseIf UiHelpers.TryParseDecimal(text, value) Then
            e.Value = value
            e.ParsingApplied = True
        End If
    End Sub

    Private Sub Grid_CellValidating(sender As Object, e As DataGridViewCellValidatingEventArgs)
        If Not _grid.IsCurrentCellInEditMode OrElse e.RowIndex < 0 OrElse e.RowIndex >= _cart.Count Then Return
        Dim name = _grid.Columns(e.ColumnIndex).Name
        If name <> "Qty" AndAlso name <> "Discount" Then Return
        Dim line = _cart(e.RowIndex)
        Dim text = Convert.ToString(e.FormattedValue, CultureInfo.InvariantCulture).Trim()
        Dim value As Decimal
        Dim isPercent = name = "Discount" AndAlso text.EndsWith("%", StringComparison.Ordinal)
        If name = "Discount" AndAlso (text.Length = 0 OrElse text = "–") Then
            value = 0D
        ElseIf Not UiHelpers.TryParseDecimal(If(isPercent, text.TrimEnd("%"c), text), value) Then
            Fail(e, If(name = "Qty", "Enter the quantity as a number.", "Enter the discount in pesos (e.g. 20) or percent (e.g. 5%)."))
            Return
        End If
        If isPercent Then
            If value < 0D OrElse value > 100D Then
                Fail(e, "The discount percent must be 0–100.")
                Return
            End If
            value = Math.Round(line.Gross * value / 100D, 2, MidpointRounding.AwayFromZero)
        End If

        Dim probe As New CartLine With {.Name = line.Name, .Unit = line.Unit, .UnitPrice = line.UnitPrice,
                                        .Qty = If(name = "Qty", value, line.Qty), .Discount = If(name = "Discount", value, line.Discount)}
        If name = "Qty" AndAlso probe.Discount > probe.Gross Then probe.Discount = 0D       ' a smaller qty drops a too-big discount
        Dim problem = SalesService.CheckLine(probe)
        If problem Is Nothing AndAlso name = "Qty" AndAlso Not AppSettings.AllowNegativeStock AndAlso value > line.StockOnHand Then
            problem = "Only " & UiHelpers.FormatQty(line.StockOnHand) & " " & line.Unit & " of """ & line.Name & """ in stock."
        End If
        If problem IsNot Nothing Then
            Fail(e, problem)
            Return
        End If
        If name = "Qty" AndAlso line.Discount > probe.Gross Then
            line.Discount = 0D
            SetStatus("The discount was cleared because it was more than the new line amount.", False)
        Else
            SetStatus("", False)
        End If
    End Sub

    Private Sub Fail(e As DataGridViewCellValidatingEventArgs, message As String)
        e.Cancel = True
        SetStatus(message & "  (Esc to undo)", True)
    End Sub

    ''' <summary>F4 / F8: edit the quantity or discount of the selected line.</summary>
    Private Sub EditCurrent(columnName As String)
        If _cart.Count = 0 Then
            SetStatus("Add an item first.", True)
            Return
        End If
        HideDropDown()
        Dim row = If(_grid.CurrentRow, _grid.Rows(_grid.Rows.Count - 1))
        _grid.Focus()
        _grid.CurrentCell = row.Cells(columnName)
        _grid.BeginEdit(True)
        SetStatus(If(columnName = "Qty", "Type the quantity and press Enter" & If(_cart(row.Index).AllowsDecimal, " (decimals allowed: " & _cart(row.Index).Unit & ").", "."),
                     "Type the discount in pesos (e.g. 20) or percent (e.g. 5%) and press Enter."), False)
    End Sub

    Private Sub RemoveCurrent()
        If _cart.Count = 0 Then Return
        Dim row = If(_grid.CurrentRow, _grid.Rows(_grid.Rows.Count - 1))
        RemoveAt(row.Index)
    End Sub

    Private Sub RemoveAt(index As Integer)
        If index < 0 OrElse index >= _cart.Count Then Return
        If _grid.IsCurrentCellInEditMode Then _grid.CancelEdit()
        Dim line = _cart(index)
        _cart.RemoveAt(index)
        SetStatus("Removed " & line.Name & ".", False)
        If _cart.Count > 0 Then SelectLine(_cart(Math.Min(index, _cart.Count - 1)))
        FocusSearch()
    End Sub

    Private Sub UpdateTotals()
        Dim t = SaleTotals.Compute(_cart)
        _lblItems.Text = t.ItemCount & If(t.ItemCount = 1, " line", " lines") & "  ·  qty " & UiHelpers.FormatQty(t.TotalQty)
        _lblSubtotal.Text = UiHelpers.FormatPeso(t.Subtotal)
        _lblDiscount.Text = If(t.DiscountTotal > 0D, "-" & UiHelpers.FormatPeso(t.DiscountTotal), UiHelpers.FormatPeso(0D))
        _lblDiscount.ForeColor = If(t.DiscountTotal > 0D, Theme.FromHex("#B91C1C"), Theme.Ink)
        _lblVatable.Text = UiHelpers.FormatPeso(t.VatableSales)
        _lblVatCaption.Text = If(t.VatRegistered, "VAT " & t.VatRate.ToString("0.##", CultureInfo.InvariantCulture) & "% (included)", "VAT (not VAT-registered)")
        _lblVat.Text = UiHelpers.FormatPeso(t.VatAmount)
        _lblTotal.Text = UiHelpers.FormatPeso(t.Total)
        _lblTotal.ForeColor = Theme.Current.Accent
        _cartHeader.Subtitle = If(t.ItemCount = 0, "No items", t.ItemCount & If(t.ItemCount = 1, " item", " items") & "  ·  F4 qty  ·  F8 discount  ·  Del remove")
        Dim has = _cart.Count > 0
        _cartEmpty.Visible = Not has
        _grid.Visible = has
        _btnPay.Enabled = has
        _btnQty.Enabled = has
        _btnDiscount.Enabled = has
        _btnRemove.Enabled = has
        _btnCancel.Enabled = has
        If has AndAlso _lastSaleBanner.Visible AndAlso _lastSaleBanner.Dimmed = False Then _lastSaleBanner.Dimmed = True
    End Sub

#End Region

#Region "Pay, cancel, receipt"

    ''' <summary>F12: re-reads prices and stock, opens the payment dialog, saves the sale, prints the receipt.</summary>
    Private Async Sub Pay()
        If _busy Then Return
        HideDropDown()
        If _grid.IsCurrentCellInEditMode AndAlso Not _grid.EndEdit() Then Return
        If _cart.Count = 0 Then
            SetStatus("The cart is empty.", True)
            FocusSearch()
            Return
        End If
        For Each l In _cart
            Dim problem = SalesService.CheckLine(l)
            If problem IsNot Nothing Then
                SelectLine(l)
                SetStatus(problem, True)
                Return
            End If
        Next

        ' Live check (Plan.md link 8): the price and stock right now, not when the item was scanned.
        _busy = True
        UseWaitCursor = True
        Dim fresh As List(Of Product) = Nothing
        Try
            Dim ids = _cart.Select(Function(l) l.ProductId).ToList()
            fresh = Await Task.Run(Function() _service.RefreshProducts(ids))
        Catch ex As Exception
            _busy = False
            UseWaitCursor = False
            UiHelpers.ShowFailure("The prices could not be checked.", ex)
            Return
        End Try
        _busy = False
        UseWaitCursor = False
        If IsDisposed Then Return

        Dim notes As New List(Of String)
        For Each l In _cart.ToList()
            Dim p = fresh.FirstOrDefault(Function(x) x.ProductId = l.ProductId)
            If p Is Nothing OrElse Not p.IsActive Then
                notes.Add(l.Name & " is no longer sold. Remove it from the cart.")
                Continue For
            End If
            l.StockOnHand = p.StockQty
            If p.SellingPrice <> l.UnitPrice Then
                notes.Add(l.Name & ": price changed " & UiHelpers.FormatPeso(l.UnitPrice) & " -> " & UiHelpers.FormatPeso(p.SellingPrice) & " (updated).")
                l.UnitPrice = p.SellingPrice
                If l.Discount > l.Gross Then l.Discount = 0D
            End If
            If Not AppSettings.AllowNegativeStock AndAlso l.Qty > p.StockQty Then
                notes.Add(l.Name & ": only " & p.StockText & " in stock now (cart has " & l.QtyText & ").")
            End If
        Next
        _grid.Invalidate()
        If notes.Count > 0 Then
            UiHelpers.ShowWarning("Please check the cart before taking payment:" & Environment.NewLine & Environment.NewLine &
                                  "• " & String.Join(Environment.NewLine & "• ", notes))
            Return
        End If

        Dim sale As Sale
        Using dlg As New frmPayment(_service, _cart.ToList(), _customer.Text)
            If dlg.ShowDialog(FindForm()) <> DialogResult.OK OrElse dlg.CompletedSale Is Nothing Then
                FocusSearch()
                Return
            End If
            sale = dlg.CompletedSale
        End Using

        _cart.Clear()
        _customer.Text = ""
        _lastSale = sale
        _lastSaleBanner.ShowSale(sale)
        Dim printed = PrintReceipt(sale, reprint:=False)
        SetStatus(sale.InvoiceNo & " saved" & If(sale.PaymentMethod = PaymentMethod.Cash, "  ·  change " & UiHelpers.FormatPeso(sale.ChangeDue), "") &
                  If(printed, "  ·  receipt printed", ""), False, success:=True)
        FocusSearch()
    End Sub

    ''' <summary>Prints the receipt. Returns False when there is no printer (the preview opened) or printing failed.</summary>
    Private Function PrintReceipt(sale As Sale, reprint As Boolean) As Boolean
        Try
            Return ReceiptPrinter.Print(ReceiptPrinter.BuildSaleLines(sale, reprint), ReceiptPrinter.DefaultPaperMm,
                                        "Receipt " & sale.InvoiceNo, FindForm())
        Catch ex As Exception
            UiHelpers.ShowFailure("The sale is saved, but the receipt could not be printed. Use Reprint in Sales history.", ex)
            Return False
        End Try
    End Function

    Private Sub ReprintLast()
        If _lastSale Is Nothing Then Return
        _service.LogReprint(_lastSale)
        PrintReceipt(_lastSale, reprint:=True)
        FocusSearch()
    End Sub

    Private Sub CancelSale()
        HideDropDown()
        If _cart.Count = 0 Then
            _customer.Text = ""
            FocusSearch()
            Return
        End If
        If Not UiHelpers.Confirm("Cancel this sale and clear the cart (" & _cart.Count & " line(s), " &
                                 UiHelpers.FormatPeso(SaleTotals.Compute(_cart).Total) & ")?") Then
            FocusSearch()
            Return
        End If
        If _grid.IsCurrentCellInEditMode Then _grid.CancelEdit()
        _cart.Clear()
        _customer.Text = ""
        SetStatus("Sale cancelled. Nothing was saved.", False)
        FocusSearch()
    End Sub

    Private Sub SetStatus(text As String, isError As Boolean, Optional success As Boolean = False)
        _status.Text = If(text, "")
        _status.ForeColor = If(isError, Theme.Danger, If(success, Theme.FromHex("#15803D"), Theme.Muted))
        _statusTimer.Stop()
        If Not String.IsNullOrEmpty(text) Then _statusTimer.Start()
    End Sub

#End Region

#Region "Nested controls"

    ''' <summary>Search results under the search bar: name and price, SKU, and a stock badge (Success / Warning / Danger).</summary>
    Private NotInheritable Class ProductDropDown
        Inherits Control

        Private Const RowHeight As Integer = 54
        Private Const MaxRows As Integer = 7
        Private ReadOnly _list As New ListBox With {.Dock = DockStyle.Fill, .BorderStyle = BorderStyle.None, .DrawMode = DrawMode.OwnerDrawFixed,
                                                    .ItemHeight = RowHeight, .IntegralHeight = False, .TabStop = False}

        Public Event ItemChosen As EventHandler(Of Product)

        Public Sub New()
            SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or ControlStyles.UserPaint Or ControlStyles.ResizeRedraw, True)
            Visible = False
            Padding = New Padding(1, 4, 1, 4)
            BackColor = Theme.Card
            Controls.Add(_list)
            AddHandler _list.DrawItem, AddressOf List_DrawItem
            AddHandler _list.MouseClick, Sub(s, e)
                                             Dim i = _list.IndexFromPoint(e.Location)
                                             If i >= 0 Then RaiseEvent ItemChosen(Me, DirectCast(_list.Items(i), Product))
                                         End Sub
            AddHandler _list.MouseMove, Sub(s, e)
                                            Dim i = _list.IndexFromPoint(e.Location)
                                            If i >= 0 AndAlso i <> _list.SelectedIndex Then _list.SelectedIndex = i
                                        End Sub
            _list.Cursor = Cursors.Hand
        End Sub

        Public Function PreferredHeightFor(count As Integer) As Integer
            Return Math.Min(count, MaxRows) * RowHeight + Padding.Vertical + 2
        End Function

        Public Sub SetProducts(items As List(Of Product))
            _list.BeginUpdate()
            _list.Items.Clear()
            For Each p In items
                _list.Items.Add(p)
            Next
            _list.EndUpdate()
            _list.SelectedIndex = If(items.Count > 0, 0, -1)
        End Sub

        Public ReadOnly Property SelectedProduct As Product
            Get
                Return TryCast(_list.SelectedItem, Product)
            End Get
        End Property

        Public Sub MoveSelection(delta As Integer)
            If _list.Items.Count = 0 Then Return
            _list.SelectedIndex = Math.Max(0, Math.Min(_list.Items.Count - 1, _list.SelectedIndex + delta))
        End Sub

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            e.Graphics.Clear(Theme.Card)
            Using pen As New Pen(Theme.BorderStrong)
                e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1)
            End Using
        End Sub

        Private Sub List_DrawItem(sender As Object, e As DrawItemEventArgs)
            If e.Index < 0 Then Return
            Dim p = DirectCast(_list.Items(e.Index), Product)
            Dim g = e.Graphics
            Dim r = e.Bounds
            Dim selected = (e.State And DrawItemState.Selected) = DrawItemState.Selected
            Using b As New SolidBrush(If(selected, Theme.Current.Surface, Theme.Card))
                g.FillRectangle(b, r)
            End Using
            If e.Index < _list.Items.Count - 1 Then
                Using pen As New Pen(Theme.GridLine)
                    g.DrawLine(pen, r.X + 14, r.Bottom - 1, r.Right - 14, r.Bottom - 1)
                End Using
            End If

            Dim flags = TextFormatFlags.Left Or TextFormatFlags.SingleLine Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix Or TextFormatFlags.NoPadding
            Dim price = UiHelpers.FormatPeso(p.SellingPrice) & " / " & p.Unit
            Dim priceW = TextRenderer.MeasureText(price, Theme.FontBodySemibold).Width
            Dim badgeText = UiHelpers.FormatQty(p.StockQty) & " " & p.Unit & "  ·  " & p.StatusText
            Dim kind = If(p.Status = StockStatus.Out, BadgeKind.Danger, If(p.Status = StockStatus.Low, BadgeKind.Warning, BadgeKind.Success))
            Dim badgeSize = StatusBadge.MeasureBadge(badgeText, Theme.FontCaptionSemibold)
            Dim rightEdge = r.Right - 14

            TextRenderer.DrawText(g, p.Name, Theme.FontBodySemibold, New Rectangle(r.X + 14, r.Y + 8, Math.Max(10, rightEdge - priceW - 26 - r.X), 20), Theme.Ink, flags)
            TextRenderer.DrawText(g, price, Theme.FontBodySemibold, New Rectangle(rightEdge - priceW, r.Y + 8, priceW, 20), Theme.Ink,
                                  TextFormatFlags.Right Or TextFormatFlags.SingleLine Or TextFormatFlags.NoPrefix Or TextFormatFlags.NoPadding)
            Dim sub1 = p.Sku & If(String.IsNullOrEmpty(p.Barcode), "", "  ·  " & p.Barcode)
            TextRenderer.DrawText(g, sub1, Theme.FontCaption, New Rectangle(r.X + 14, r.Y + 30, Math.Max(10, rightEdge - badgeSize.Width - 26 - r.X), 18), Theme.Muted, flags)
            StatusBadge.DrawBadge(g, New Rectangle(rightEdge - badgeSize.Width, r.Y + 28, badgeSize.Width, badgeSize.Height), badgeText, kind)
        End Sub
    End Class

    ''' <summary>Green strip showing the last saved sale, its change and a Reprint link.</summary>
    Private NotInheritable Class LastSaleBanner
        Inherits Panel

        Private ReadOnly _title As New Label With {.Dock = DockStyle.Top, .Height = 22, .Font = Theme.FontLabelSemibold, .UseMnemonic = False,
                                                   .ForeColor = Theme.FromHex("#166534"), .BackColor = Color.Transparent, .AutoEllipsis = True}
        Private ReadOnly _detail As New Label With {.Dock = DockStyle.Fill, .Font = New Font(Theme.SemiboldFamilyName, 13.0F), .UseMnemonic = False,
                                                    .ForeColor = Theme.FromHex("#14532D"), .BackColor = Color.Transparent, .AutoEllipsis = True,
                                                    .TextAlign = ContentAlignment.MiddleLeft}
        Private ReadOnly _reprint As New LinkLabel With {.Dock = DockStyle.Right, .Width = 64, .Text = "Reprint", .Font = Theme.FontLabelSemibold,
                                                         .TextAlign = ContentAlignment.MiddleRight, .BackColor = Color.Transparent,
                                                         .LinkBehavior = LinkBehavior.HoverUnderline}
        Private _dimmed As Boolean

        Public Event ReprintClicked As EventHandler

        Public Sub New()
            SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or ControlStyles.UserPaint Or ControlStyles.ResizeRedraw, True)
            Padding = New Padding(12, 6, 10, 6)
            Margin = New Padding(0, 4, 0, 4)
            Controls.Add(_detail)
            Controls.Add(_reprint)
            Controls.Add(_title)
            _reprint.LinkColor = Theme.FromHex("#166534")
            _reprint.ActiveLinkColor = Theme.FromHex("#14532D")
            AddHandler _reprint.LinkClicked, Sub(s, e) RaiseEvent ReprintClicked(Me, EventArgs.Empty)
        End Sub

        ''' <summary>Fades the banner once the next sale starts.</summary>
        Public Property Dimmed As Boolean
            Get
                Return _dimmed
            End Get
            Set(value As Boolean)
                _dimmed = value
                Invalidate(True)
            End Set
        End Property

        Public Sub ShowSale(s As Sale)
            _title.Text = ChrW(&H2713) & "  " & s.InvoiceNo & " saved  ·  " & s.PaymentText & " " & UiHelpers.FormatPeso(s.Total)
            _detail.Text = If(s.PaymentMethod = PaymentMethod.Cash, "Change  " & UiHelpers.FormatPeso(s.ChangeDue), "Ref  " & s.PaymentRef)
            _dimmed = False
            Visible = True
            Invalidate(True)
        End Sub

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g = e.Graphics
            g.Clear(Theme.Card)
            g.SmoothingMode = SmoothingMode.AntiAlias
            Using path = UiHelpers.RoundedRect(New RectangleF(0.5F, 0.5F, Width - 1.0F, Height - 1.0F), 10.0F)
                Using b As New SolidBrush(If(_dimmed, Theme.Subtle, Theme.FromHex("#DCFCE7")))
                    g.FillPath(b, path)
                End Using
            End Using
        End Sub
    End Class

#End Region

End Class
