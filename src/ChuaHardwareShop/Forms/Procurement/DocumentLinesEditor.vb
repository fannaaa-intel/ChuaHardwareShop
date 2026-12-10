Option Strict On
Option Explicit On

Imports System.ComponentModel
Imports System.Globalization

''' <summary>One editable line of a purchase request or purchase order.</summary>
Public NotInheritable Class DocumentLine
    Implements INotifyPropertyChanged

    Private _qty As Decimal
    Private _unitCost As Decimal

    Public Event PropertyChanged As PropertyChangedEventHandler Implements INotifyPropertyChanged.PropertyChanged

    Public Property ProductId As Integer
    Public Property ProductName As String = ""
    Public Property Sku As String = ""
    Public Property Unit As String = ""
    Public Property StockQty As Decimal
    ''' <summary>Good units already received (view of an approved PO).</summary>
    Public Property QtyReceived As Decimal
    Public Property QtyDamaged As Decimal

    Public Property Qty As Decimal
        Get
            Return _qty
        End Get
        Set(value As Decimal)
            _qty = value
            RaiseEvent PropertyChanged(Me, New PropertyChangedEventArgs(Nothing))
        End Set
    End Property

    Public Property UnitCost As Decimal
        Get
            Return _unitCost
        End Get
        Set(value As Decimal)
            _unitCost = value
            RaiseEvent PropertyChanged(Me, New PropertyChangedEventArgs(Nothing))
        End Set
    End Property

    Public ReadOnly Property LineTotal As Decimal
        Get
            Return Math.Round(_qty * _unitCost, 2)
        End Get
    End Property

    Public ReadOnly Property StockText As String
        Get
            Return UiHelpers.FormatQty(StockQty) & " " & Unit
        End Get
    End Property
End Class

''' <summary>
''' Product picker + quantity + "Add" above an editable grid of <see cref="DocumentLine"/>s (Qty, and Unit cost when
''' <c>showCost</c>). Del removes the current line. Used by the purchase request and purchase order dialogs.
''' </summary>
Public Class DocumentLinesEditor
    Inherits Panel

    Private ReadOnly _showCost As Boolean
    Private ReadOnly _cboProduct As New ModernComboBox With {.Searchable = True, .Dock = DockStyle.Fill, .Margin = Padding.Empty}
    Private ReadOnly _txtQty As New ModernTextBox With {.PlaceholderText = "Qty", .MaxLength = 14, .Dock = DockStyle.Fill, .Margin = New Padding(8, 0, 0, 0)}
    Private ReadOnly _btnAdd As New Button With {.Text = "Add", .Dock = DockStyle.Fill, .Margin = New Padding(8, 3, 0, 3)}
    Private ReadOnly _btnRemove As New Button With {.Text = "Remove", .Dock = DockStyle.Fill, .Margin = New Padding(8, 3, 0, 3)}
    Private ReadOnly _picker As New TableLayoutPanel With {.Dock = DockStyle.Top, .Height = 52, .ColumnCount = 4, .RowCount = 1, .BackColor = Theme.Card}
    Private ReadOnly _grid As New DataGridView With {.Dock = DockStyle.Fill}
    Private ReadOnly _hint As New Label With {.Dock = DockStyle.Bottom, .Height = 22, .Font = Theme.FontLabel, .ForeColor = Theme.Muted,
                                             .UseMnemonic = False, .TextAlign = ContentAlignment.MiddleLeft, .AutoEllipsis = True}
    Private _readOnly As Boolean

    ''' <summary>The lines; bind-safe (the grid follows changes).</summary>
    Public ReadOnly Property Lines As New BindingList(Of DocumentLine)

    ''' <summary>Default unit cost of a newly added product (PO: last cost from the supplier, else the product cost).</summary>
    Public Property CostLookup As Func(Of Product, Decimal)

    ''' <summary>Raised when a line is added, removed or changed.</summary>
    Public Event LinesChanged As EventHandler

    Public Sub New(showCost As Boolean, Optional showReceived As Boolean = False)
        _showCost = showCost
        BackColor = Theme.Card
        _picker.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        _picker.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 110))
        _picker.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 88))
        _picker.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 104))
        _picker.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        _picker.Controls.Add(_cboProduct, 0, 0)
        _picker.Controls.Add(_txtQty, 1, 0)
        _picker.Controls.Add(_btnAdd, 2, 0)
        _picker.Controls.Add(_btnRemove, 3, 0)
        UiHelpers.StyleSecondaryButton(_btnAdd)
        UiHelpers.StyleSecondaryButton(_btnRemove)

        Dim gridHost As New Panel With {.Dock = DockStyle.Fill, .BackColor = Theme.Card, .Padding = New Padding(0, 6, 0, 0)}
        gridHost.Controls.Add(_grid)
        Controls.Add(gridHost)
        Controls.Add(_hint)
        Controls.Add(_picker)

        UiHelpers.StyleGrid(_grid, AppModule.Procurement)
        _grid.AutoGenerateColumns = False
        _grid.EditMode = DataGridViewEditMode.EditOnEnter
        UiHelpers.CompactGrid(_grid)
        UiHelpers.AddColumn(_grid, "Sku", "SKU", 80)
        UiHelpers.AddColumn(_grid, "ProductName", "Product", 230)
        UiHelpers.AddColumn(_grid, "StockText", "In stock", 75, alignRight:=True)
        Dim qty = UiHelpers.AddColumn(_grid, "Qty", "Qty", 70, "#,##0.###", alignRight:=True)
        qty.ReadOnly = False
        UiHelpers.AddColumn(_grid, "Unit", "Unit", 45)
        If showReceived Then
            UiHelpers.AddColumn(_grid, "QtyReceived", "Received", 70, "qty", alignRight:=True)
            UiHelpers.AddColumn(_grid, "QtyDamaged", "Damaged", 65, "qty", alignRight:=True)
        End If
        If showCost Then
            Dim cost = UiHelpers.AddColumn(_grid, "UnitCost", "Unit cost", 85, "#,##0.00", alignRight:=True)
            cost.ReadOnly = False
            UiHelpers.AddColumn(_grid, "LineTotal", "Amount", 95, "peso", alignRight:=True)
        End If
        _grid.DataSource = Lines
        For Each colName In {"Qty", "UnitCost"}
            If _grid.Columns.Contains(colName) Then
                _grid.Columns(colName).DefaultCellStyle.BackColor = Theme.FromHex("#FFF8F1")
                _grid.Columns(colName).DefaultCellStyle.Font = Theme.FontBodySemibold
            End If
        Next

        AddHandler _btnAdd.Click, Sub(s, e) AddCurrent()
        AddHandler _btnRemove.Click, Sub(s, e) RemoveCurrent()
        AddHandler _txtQty.KeyDown, Sub(s, e)
                                        If e.KeyCode = Keys.Enter Then
                                            e.SuppressKeyPress = True
                                            AddCurrent()
                                        End If
                                    End Sub
        AddHandler _cboProduct.KeyDown, Sub(s, e)
                                            If e.KeyCode = Keys.Enter Then
                                                e.SuppressKeyPress = True
                                                _txtQty.Focus()
                                            End If
                                        End Sub
        AddHandler _grid.KeyDown, Sub(s, e)
                                      If e.KeyCode = Keys.Delete AndAlso Not _readOnly AndAlso Not _grid.IsCurrentCellInEditMode Then
                                          e.Handled = True
                                          RemoveCurrent()
                                      End If
                                  End Sub
        AddHandler _grid.CellParsing, AddressOf Grid_CellParsing
        AddHandler _grid.CellValidating, AddressOf Grid_CellValidating
        AddHandler _grid.DataError, Sub(s, e) e.ThrowException = False
        AddHandler Lines.ListChanged, Sub(s, e)
                                          RaiseEvent LinesChanged(Me, EventArgs.Empty)
                                          _btnRemove.Enabled = Not _readOnly AndAlso Lines.Count > 0
                                      End Sub
        _btnRemove.Enabled = False
        Hint = "Pick a product, type the quantity and press Enter. Edit quantities" & If(showCost, " and costs", "") & " in the grid; Del removes a line."
    End Sub

    Public Property Hint As String
        Get
            Return _hint.Text
        End Get
        Set(value As String)
            _hint.ForeColor = Theme.Muted
            _hint.Text = If(value, "")
        End Set
    End Property

    Public ReadOnly Property Grid As DataGridView
        Get
            Return _grid
        End Get
    End Property

    ''' <summary>Products offered in the picker.</summary>
    Public Sub SetProducts(products As IEnumerable(Of Product))
        _cboProduct.SetItems(If(products, Enumerable.Empty(Of Product)()).ToList(), -1)
    End Sub

    ''' <summary>Read-only: no picker, nothing editable.</summary>
    Public Property IsReadOnly As Boolean
        Get
            Return _readOnly
        End Get
        Set(value As Boolean)
            _readOnly = value
            _picker.Visible = Not value
            _grid.ReadOnly = value
            If Not value Then
                For Each colName In {"Qty", "UnitCost"}
                    If _grid.Columns.Contains(colName) Then _grid.Columns(colName).ReadOnly = False
                Next
            End If
            For Each colName In {"Qty", "UnitCost"}
                If _grid.Columns.Contains(colName) Then _grid.Columns(colName).DefaultCellStyle.BackColor = If(value, Theme.Card, Theme.FromHex("#FFF8F1"))
            Next
            _hint.Visible = Not value
            _btnRemove.Enabled = Not value AndAlso Lines.Count > 0
        End Set
    End Property

    Public Sub FocusPicker()
        If Not _readOnly Then _cboProduct.Focus()
    End Sub

    Public Sub AddLine(line As DocumentLine)
        Lines.Add(line)
    End Sub

    ''' <summary>Re-reads the default cost of every line (after the supplier changed).</summary>
    Public Sub RefreshCosts(costFor As Func(Of Integer, Decimal?))
        For Each l In Lines
            Dim c = costFor(l.ProductId)
            If c.HasValue Then l.UnitCost = c.Value
        Next
    End Sub

    Private Sub ShowProblem(text As String)
        _hint.ForeColor = Theme.Danger
        _hint.Text = text
    End Sub

    Private Sub AddCurrent()
        If _readOnly Then Return
        Dim p = TryCast(_cboProduct.SelectedItem, Product)
        If p Is Nothing Then
            ShowProblem("Pick the product from the list first.")
            _cboProduct.Focus()
            Return
        End If
        Dim qty As Decimal
        If Not UiHelpers.TryParseDecimal(_txtQty.Text, qty) OrElse qty <= 0D Then
            ShowProblem("Enter a quantity above zero.")
            _txtQty.Focus()
            Return
        End If
        If qty <> Math.Truncate(qty) AndAlso Not AllowsDecimalQty(p.Unit) Then
            ShowProblem(p.Name & " is counted per " & p.Unit & ": use a whole number.")
            _txtQty.Focus()
            Return
        End If
        Dim existing = Lines.FirstOrDefault(Function(l) l.ProductId = p.ProductId)
        If existing IsNot Nothing Then
            existing.Qty += qty
            Hint = p.Name & ": quantity is now " & UiHelpers.FormatQty(existing.Qty) & " " & p.Unit & "."
        Else
            Lines.Add(New DocumentLine With {
                .ProductId = p.ProductId, .ProductName = p.Name, .Sku = p.Sku, .Unit = p.Unit, .StockQty = p.StockQty,
                .Qty = qty, .UnitCost = If(CostLookup Is Nothing, p.CostPrice, CostLookup(p))
            })
            Hint = "Added " & UiHelpers.FormatQty(qty) & " " & p.Unit & " " & p.Name & "."
        End If
        _txtQty.Text = ""
        _cboProduct.SelectedIndex = -1
        _cboProduct.ComboBox.Text = ""
        _cboProduct.Focus()
    End Sub

    Private Sub RemoveCurrent()
        If _readOnly OrElse _grid.CurrentRow Is Nothing Then Return
        Dim line = TryCast(_grid.CurrentRow.DataBoundItem, DocumentLine)
        If line IsNot Nothing Then Lines.Remove(line)
    End Sub

    Private Sub Grid_CellParsing(sender As Object, e As DataGridViewCellParsingEventArgs)
        Dim name = _grid.Columns(e.ColumnIndex).Name
        If name <> "Qty" AndAlso name <> "UnitCost" Then Return
        Dim v As Decimal
        If UiHelpers.TryParseDecimal(Convert.ToString(e.Value, CultureInfo.InvariantCulture), v) Then
            e.Value = v
            e.ParsingApplied = True
        End If
    End Sub

    Private Sub Grid_CellValidating(sender As Object, e As DataGridViewCellValidatingEventArgs)
        If e.RowIndex < 0 OrElse e.RowIndex >= Lines.Count OrElse Not _grid.IsCurrentCellInEditMode Then Return
        Dim name = _grid.Columns(e.ColumnIndex).Name
        If name <> "Qty" AndAlso name <> "UnitCost" Then Return
        Dim line = Lines(e.RowIndex)
        Dim v As Decimal
        If Not UiHelpers.TryParseDecimal(Convert.ToString(e.FormattedValue, CultureInfo.InvariantCulture), v) OrElse v < 0D Then
            e.Cancel = True
            ShowProblem(If(name = "Qty", "Enter a quantity.", "Enter a unit cost of 0 or more."))
            Return
        End If
        If name = "Qty" Then
            If v = 0D Then
                e.Cancel = True
                ShowProblem("The quantity must be above zero. Press Del to remove the line instead.")
            ElseIf v <> Math.Truncate(v) AndAlso Not AllowsDecimalQty(line.Unit) Then
                e.Cancel = True
                ShowProblem(line.ProductName & " is counted per " & line.Unit & ": use a whole number.")
            End If
        End If
    End Sub

    ''' <summary>Ends a grid edit in progress. False when the typed value is not valid.</summary>
    Public Function CommitEdits() As Boolean
        If _grid.IsCurrentCellInEditMode Then Return _grid.EndEdit()
        Return True
    End Function

End Class
