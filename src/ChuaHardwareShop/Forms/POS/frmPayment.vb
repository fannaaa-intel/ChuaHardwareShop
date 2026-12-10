Option Strict On
Option Explicit On

Imports System.Globalization

''' <summary>
''' Payment (Plan.md 8.2). Left: the amount due, the VAT type of the invoice (Regular · VAT-exempt · Zero-rated),
''' the payment method, and Cash (quick amounts + live change) or GCash / Maya / Card (required reference no.).
''' Right: the buyer (name, TIN, address; plus the certificate no. for exempt / zero-rated sales).
''' "Complete sale" calls <see cref="SalesService.CompleteSale"/>; a stock or price problem is shown here and nothing
''' is saved. Keys: F1–F4 payment method, Enter completes, Esc goes back to the cart.
''' </summary>
Public Class frmPayment
    Inherits DialogBase

    Private Shared ReadOnly MethodChips As String() = {"Cash  F1", "GCash  F2", "Maya  F3", "Card  F4"}
    Private Shared ReadOnly VatChips As String() = {"Regular", "VAT-exempt", "Zero-rated"}

    Private ReadOnly _service As SalesService
    Private ReadOnly _lines As List(Of CartLine)
    Private _totals As SaleTotals
    Private ReadOnly _vatTypes As New ChipGroup With {.Margin = New Padding(0, 4, 0, 0)}
    Private ReadOnly _methods As New ChipGroup With {.Margin = New Padding(0, 4, 0, 0)}
    Private ReadOnly _lblTotal As New Label With {.Dock = DockStyle.Fill, .Font = New Font(Theme.SemiboldFamilyName, 28.0F), .UseMnemonic = False,
                                                  .TextAlign = ContentAlignment.MiddleRight}
    Private ReadOnly _lblVatNote As New Label With {.Dock = DockStyle.Fill, .Font = Theme.FontLabel, .ForeColor = Theme.Muted, .UseMnemonic = False,
                                                    .TextAlign = ContentAlignment.TopRight, .AutoEllipsis = True}
    Private ReadOnly _txtTendered As ModernTextBox = NewTextBox("0.00", 14)
    Private ReadOnly _quick As New FlowLayoutPanel With {.Dock = DockStyle.Fill, .WrapContents = False, .BackColor = Theme.Card, .Margin = Padding.Empty}
    Private ReadOnly _lblChange As New Label With {.Dock = DockStyle.Fill, .Font = New Font(Theme.SemiboldFamilyName, 18.0F), .UseMnemonic = False,
                                                   .TextAlign = ContentAlignment.MiddleRight}
    Private ReadOnly _lblChangeCaption As New Label With {.Dock = DockStyle.Fill, .Font = Theme.FontBodySemibold, .ForeColor = Theme.TextSecondary,
                                                          .TextAlign = ContentAlignment.MiddleLeft, .UseMnemonic = False, .Text = "Change"}
    Private ReadOnly _txtRef As ModernTextBox = NewTextBox("Reference / approval number", 50)
    Private ReadOnly _lblRefNote As New Label With {.Dock = DockStyle.Fill, .Font = Theme.FontLabel, .ForeColor = Theme.Muted, .UseMnemonic = False}
    Private ReadOnly _cashPanel As New Panel With {.Dock = DockStyle.Top, .Height = 196, .BackColor = Theme.Card}
    Private ReadOnly _refPanel As New Panel With {.Dock = DockStyle.Top, .Height = 196, .BackColor = Theme.Card, .Visible = False}

    ' Buyer
    Private ReadOnly _txtCustomer As ModernTextBox = NewTextBox("Customer / registered name", 150)
    Private ReadOnly _txtTin As ModernTextBox = NewTextBox("e.g. 123-456-789-00000", 20)
    Private ReadOnly _txtAddress As ModernTextBox = NewTextBox("Business address", 255)
    Private ReadOnly _txtCert As ModernTextBox = NewTextBox("Certificate / ID no.", 50)
    Private ReadOnly _certRow As New Panel With {.Dock = DockStyle.Top, .Height = 74, .BackColor = Theme.Card, .Visible = False}
    Private ReadOnly _lblBuyerNote As New Label With {.Dock = DockStyle.Top, .Height = 64, .Font = Theme.FontLabel, .ForeColor = Theme.Muted, .UseMnemonic = False}
    Private ReadOnly _lblCustomerCaption As Label = FieldCaption("Customer")
    Private ReadOnly _lblTinCaption As Label = FieldCaption("Buyer TIN")

    ''' <summary>The saved sale (after OK).</summary>
    Public Property CompletedSale As Sale

    Public Sub New(service As SalesService, lines As List(Of CartLine), customerName As String)
        MyBase.New("Payment", "", New Size(920, 640), "Complete sale")
        _service = service
        _lines = lines
        _totals = SaleTotals.Compute(lines)
        BuildBody()
        _txtCustomer.Text = If(customerName, "")
        _txtTendered.TextBox.Font = New Font(Theme.FontFamilyName, 16.0F)
        _txtTendered.TextBox.TextAlign = HorizontalAlignment.Right
        _txtRef.TextBox.Font = New Font(Theme.FontFamilyName, 13.0F)
        AddHandler _vatTypes.SelectedIndexChanged, Sub(s, e) VatTypeChanged()
        AddHandler _methods.SelectedIndexChanged, Sub(s, e) MethodChanged()
        AddHandler _txtTendered.TextChanged, Sub(s, e) UpdateChange()
        For Each box In {_txtTendered, _txtRef, _txtCustomer, _txtTin, _txtAddress, _txtCert}
            AddHandler box.KeyDown, AddressOf EnterSaves
        Next
        VatTypeChanged()
        MethodChanged()
    End Sub

#Region "Layout"

    Private Sub BuildBody()
        Dim cols As New TableLayoutPanel With {.Dock = DockStyle.Fill, .ColumnCount = 3, .RowCount = 1, .BackColor = Theme.Card, .Margin = Padding.Empty}
        cols.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 60))
        cols.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 25))
        cols.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 40))
        cols.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        Dim left As New Panel With {.Dock = DockStyle.Fill, .BackColor = Theme.Card, .Margin = Padding.Empty}
        Dim right As New Panel With {.Dock = DockStyle.Fill, .BackColor = Theme.Card, .Margin = Padding.Empty}
        Dim rule As New Panel With {.Dock = DockStyle.Fill, .BackColor = Theme.Card, .Margin = Padding.Empty}
        AddHandler rule.Paint, Sub(s, e)
                                   Using pen As New Pen(Theme.Border)
                                       e.Graphics.DrawLine(pen, rule.Width \ 2, 4, rule.Width \ 2, rule.Height - 4)
                                   End Using
                               End Sub
        cols.Controls.Add(left, 0, 0)
        cols.Controls.Add(rule, 1, 0)
        cols.Controls.Add(right, 2, 0)
        Body.Controls.Add(cols)

        ' ---- Left: amount due, VAT type, method, cash / reference
        Dim totalRow As New TableLayoutPanel With {.Dock = DockStyle.Top, .Height = 78, .ColumnCount = 2, .RowCount = 2, .BackColor = Theme.Card}
        totalRow.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 38))
        totalRow.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 62))
        totalRow.RowStyles.Add(New RowStyle(SizeType.Absolute, 54))
        totalRow.RowStyles.Add(New RowStyle(SizeType.Absolute, 22))
        totalRow.Controls.Add(New Label With {.Text = "Amount due", .Dock = DockStyle.Fill, .Font = Theme.FontCardTitle, .ForeColor = Theme.Ink,
                                              .TextAlign = ContentAlignment.MiddleLeft, .UseMnemonic = False}, 0, 0)
        totalRow.Controls.Add(_lblTotal, 1, 0)
        totalRow.Controls.Add(_lblVatNote, 0, 1)
        totalRow.SetColumnSpan(_lblVatNote, 2)
        Stack(left, totalRow)

        If AppSettings.VatRegistered Then
            _vatTypes.SetItems(VatChips)
            Stack(left, ChipRow("Invoice VAT type", _vatTypes))
        End If
        _methods.SetItems(MethodChips)
        _methods.Font = Theme.FontBodySemibold
        Stack(left, ChipRow("Payment method", _methods))

        Dim cash As New TableLayoutPanel With {.Dock = DockStyle.Fill, .ColumnCount = 2, .RowCount = 4, .BackColor = Theme.Card}
        cash.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 50))
        cash.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 50))
        cash.RowStyles.Add(New RowStyle(SizeType.Absolute, 22))
        cash.RowStyles.Add(New RowStyle(SizeType.Absolute, 56))
        cash.RowStyles.Add(New RowStyle(SizeType.Absolute, 60))
        cash.RowStyles.Add(New RowStyle(SizeType.Absolute, 50))
        Dim tenderedCaption = FieldCaption("Cash tendered")
        cash.Controls.Add(tenderedCaption, 0, 0)
        cash.SetColumnSpan(tenderedCaption, 2)
        _txtTendered.Dock = DockStyle.Fill
        cash.Controls.Add(_txtTendered, 0, 1)
        cash.SetColumnSpan(_txtTendered, 2)
        cash.Controls.Add(_quick, 0, 2)
        cash.SetColumnSpan(_quick, 2)
        cash.Controls.Add(_lblChangeCaption, 0, 3)
        cash.Controls.Add(_lblChange, 1, 3)
        _cashPanel.Controls.Add(cash)
        Stack(left, _cashPanel)

        Dim refGrid As New TableLayoutPanel With {.Dock = DockStyle.Fill, .ColumnCount = 1, .RowCount = 3, .BackColor = Theme.Card}
        refGrid.RowStyles.Add(New RowStyle(SizeType.Absolute, 22))
        refGrid.RowStyles.Add(New RowStyle(SizeType.Absolute, 56))
        refGrid.RowStyles.Add(New RowStyle(SizeType.Absolute, 60))
        refGrid.Controls.Add(FieldCaption("Reference no. (required)"), 0, 0)
        _txtRef.Dock = DockStyle.Fill
        refGrid.Controls.Add(_txtRef, 0, 1)
        refGrid.Controls.Add(_lblRefNote, 0, 2)
        _refPanel.Controls.Add(refGrid)
        Stack(left, _refPanel)

        ' ---- Right: buyer
        Dim buyerTitle As New Label With {.Text = "Buyer", .Dock = DockStyle.Top, .Height = 34, .Font = Theme.FontCardTitle, .ForeColor = Theme.Ink,
                                          .UseMnemonic = False, .TextAlign = ContentAlignment.MiddleLeft}
        Stack(right, buyerTitle)
        Stack(right, Field(_lblCustomerCaption, _txtCustomer))
        Stack(right, Field(_lblTinCaption, _txtTin))
        Stack(right, Field(FieldCaption("Address"), _txtAddress))
        _txtCert.Dock = DockStyle.Top
        _certRow.Controls.Add(_txtCert)
        _certRow.Controls.Add(FieldCaption("Exemption certificate no. (required)"))
        Stack(right, _certRow)
        Stack(right, _lblBuyerNote)
    End Sub

    Private Shared Sub Stack(host As Control, c As Control)
        host.Controls.Add(c)
        c.BringToFront()      ' docked Top: added later = lower
    End Sub

    Private Shared Function ChipRow(caption As String, chips As ChipGroup) As Panel
        Dim row As New Panel With {.Dock = DockStyle.Top, .Height = 68, .BackColor = Theme.Card, .Padding = New Padding(4, 4, 4, 0)}
        row.Controls.Add(FieldCaption(caption))
        chips.Location = New Point(4, 28)
        row.Controls.Add(chips)
        chips.BringToFront()
        Return row
    End Function

    Private Shared Function Field(caption As Label, box As ModernTextBox) As Panel
        Dim row As New Panel With {.Dock = DockStyle.Top, .Height = 74, .BackColor = Theme.Card}
        box.Dock = DockStyle.Top
        row.Controls.Add(box)
        row.Controls.Add(caption)
        Return row
    End Function

    Private Shared Function FieldCaption(text As String) As Label
        Return New Label With {.Text = text, .Dock = DockStyle.Top, .Height = 20, .Font = Theme.FontLabelSemibold, .ForeColor = Theme.TextSecondary,
                               .UseMnemonic = False, .Padding = New Padding(2, 0, 0, 0)}
    End Function

    ''' <summary>"Exact" plus the next round amounts above the total (₱20, ₱50, ₱100, ₱500, ₱1,000 steps).</summary>
    Private Sub BuildQuickAmounts()
        _quick.Controls.Clear()
        Dim total = _totals.Total
        Dim amounts As New List(Of Decimal) From {total}
        For Each stepSize In {20D, 50D, 100D, 500D, 1000D}
            Dim v = Math.Ceiling(total / stepSize) * stepSize
            If v = total Then v += stepSize
            If Not amounts.Contains(v) Then amounts.Add(v)
        Next
        amounts = amounts.Take(1).Concat(amounts.Skip(1).OrderBy(Function(a) a).Take(4)).ToList()
        For i = 0 To amounts.Count - 1
            Dim amount = amounts(i)
            Dim btn As New Button With {.Text = If(i = 0, "Exact", UiHelpers.FormatPeso(amount, 0)), .Height = 44, .Width = 88,
                                        .Margin = New Padding(0, 8, 8, 0), .TabStop = False}
            UiHelpers.StyleSecondaryButton(btn)
            btn.Height = 44
            AddHandler btn.Click, Sub(s, e)
                                      _txtTendered.Text = amount.ToString("0.00", CultureInfo.InvariantCulture)
                                      _txtTendered.Focus()
                                      _txtTendered.TextBox.SelectionStart = _txtTendered.Text.Length
                                  End Sub
            _quick.Controls.Add(btn)
        Next
    End Sub

#End Region

#Region "Behaviour"

    Private ReadOnly Property Method As PaymentMethod
        Get
            Return CType(Math.Max(0, _methods.SelectedIndex), PaymentMethod)
        End Get
    End Property

    Private ReadOnly Property VatType As SaleVatType
        Get
            Return If(AppSettings.VatRegistered, CType(Math.Max(0, _vatTypes.SelectedIndex), SaleVatType), SaleVatType.Regular)
        End Get
    End Property

    ''' <summary>Recomputes the amount due for the chosen VAT type and shows the buyer fields it needs.</summary>
    Private Sub VatTypeChanged()
        _totals = SaleTotals.Compute(_lines, VatType)
        Dim special = _totals.VatType <> SaleVatType.Regular
        _lblTotal.Text = UiHelpers.FormatPeso(_totals.Total)
        _lblTotal.ForeColor = Theme.Current.Accent
        Dim rate = _totals.VatRate.ToString("0.##", CultureInfo.InvariantCulture)
        If Not _totals.VatRegistered Then
            _lblVatNote.Text = "Non-VAT store: no VAT is charged."
        ElseIf special Then
            _lblVatNote.Text = "Shelf price " & UiHelpers.FormatPeso(_totals.Subtotal - _totals.DiscountTotal) & "  −  VAT " & rate & "% " &
                               UiHelpers.FormatPeso(_totals.VatRemoved) & "  =  " & If(_totals.VatType = SaleVatType.ZeroRated, "zero-rated", "VAT-exempt") & " sale"
        Else
            _lblVatNote.Text = "VATable " & UiHelpers.FormatPeso(_totals.VatableSales) & "  +  VAT " & rate & "% " & UiHelpers.FormatPeso(_totals.VatAmount)
        End If
        Subtitle = _totals.ItemCount & If(_totals.ItemCount = 1, " line", " lines") & "  ·  qty " & UiHelpers.FormatQty(_totals.TotalQty) &
                   If(_totals.DiscountTotal > 0D, "  ·  discount " & UiHelpers.FormatPeso(_totals.DiscountTotal), "") &
                   "  ·  " & Sale.VatTypeName(_totals.VatType) & " invoice"

        _certRow.Visible = special
        _lblCustomerCaption.Text = If(special, "Registered name (required)", "Customer")
        _lblTinCaption.Text = If(special, "Buyer TIN (required)", "Buyer TIN (for business buyers)")
        _lblBuyerNote.Text = If(special,
            "BIR: an exempt or zero-rated invoice needs the buyer's registered name, TIN and certificate (e.g. PEZA, BOI or DFA). Keep a copy of the certificate.",
            "Name, TIN and address print on the sales invoice. Fill them in when the buyer is a business that needs the invoice for its books.")
        BuildQuickAmounts()
        UpdateChange()
        ErrorText = ""
    End Sub

    Private Sub MethodChanged()
        Dim isCash = Method = PaymentMethod.Cash
        _cashPanel.Visible = isCash
        _refPanel.Visible = Not isCash
        ErrorText = ""
        Select Case Method
            Case PaymentMethod.GCash : _lblRefNote.Text = "Type the 13-digit GCash reference number shown on the customer's phone."
            Case PaymentMethod.Maya : _lblRefNote.Text = "Type the Maya reference number shown on the customer's phone."
            Case PaymentMethod.Card : _lblRefNote.Text = "Type the approval code printed on the card terminal slip."
        End Select
        If IsHandleCreated Then BeginInvoke(New Action(AddressOf FocusInput))
    End Sub

    Private Sub FocusInput()
        If Method = PaymentMethod.Cash Then _txtTendered.Focus() Else _txtRef.Focus()
    End Sub

    Private Sub UpdateChange()
        Dim tendered As Decimal
        If Not UiHelpers.TryParseDecimal(_txtTendered.Text, tendered) Then
            _lblChangeCaption.Text = "Change"
            _lblChange.Text = "–"
            _lblChange.ForeColor = Theme.Muted
            Return
        End If
        Dim diff = tendered - _totals.Total
        _lblChangeCaption.Text = If(diff < 0D, "Still due", "Change")
        _lblChange.Text = UiHelpers.FormatPeso(Math.Abs(diff))
        _lblChange.ForeColor = If(diff < 0D, Theme.Danger, Theme.FromHex("#15803D"))
    End Sub

    Protected Overrides Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        _txtTendered.Focus()
    End Sub

    Protected Overrides Function ProcessCmdKey(ByRef msg As Message, keyData As Keys) As Boolean
        Select Case keyData
            Case Keys.F1 : _methods.SelectedIndex = 0 : Return True
            Case Keys.F2 : _methods.SelectedIndex = 1 : Return True
            Case Keys.F3 : _methods.SelectedIndex = 2 : Return True
            Case Keys.F4 : _methods.SelectedIndex = 3 : Return True
            Case Keys.F12 : SaveButton.PerformClick() : Return True
        End Select
        Return MyBase.ProcessCmdKey(msg, keyData)
    End Function

    Private Sub EnterSaves(sender As Object, e As KeyEventArgs)
        If e.KeyCode = Keys.Enter AndAlso Not e.Control Then
            e.SuppressKeyPress = True
            SaveButton.PerformClick()
        End If
    End Sub

    Protected Overrides Function PrepareSave() As Action
        Dim info As New PaymentInfo With {
            .Method = Method, .VatType = VatType, .CustomerName = _txtCustomer.Text, .CustomerTin = _txtTin.Text,
            .CustomerAddress = _txtAddress.Text, .ExemptionRef = If(VatType = SaleVatType.Regular, Nothing, _txtCert.Text)
        }
        If Method = PaymentMethod.Cash Then
            Dim tendered As Decimal
            If String.IsNullOrWhiteSpace(_txtTendered.Text) Then
                tendered = _totals.Total          ' Enter on an empty box = exact amount
                _txtTendered.Text = tendered.ToString("0.00", CultureInfo.InvariantCulture)
            ElseIf Not UiHelpers.TryParseDecimal(_txtTendered.Text, tendered) Then
                ErrorText = "Enter the cash tendered as a number."
                _txtTendered.Focus()
                Return Nothing
            End If
            info.AmountPaid = tendered
        Else
            info.AmountPaid = _totals.Total
            info.Reference = _txtRef.Text.Trim()
        End If
        Dim problem = SalesService.CheckPayment(info, _totals.Total)
        If problem IsNot Nothing Then
            ErrorText = problem
            Return Nothing
        End If
        Dim lines = _lines
        Return Sub() CompletedSale = _service.CompleteSale(lines, info)
    End Function

#End Region

End Class
