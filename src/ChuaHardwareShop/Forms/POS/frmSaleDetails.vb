Option Strict On
Option Explicit On

Imports System.Globalization

''' <summary>
''' One sale: header, items (with what was returned), totals and VAT. Reprint the receipt (58 or 80 mm),
''' void it with an Admin PIN, or start a customer return.
''' </summary>
Public Class frmSaleDetails
    Inherits DialogBase

    Private Shared ReadOnly PaperChips As String() = {"80 mm", "58 mm"}

    Private ReadOnly _service As SalesService
    Private _sale As Sale
    Private ReadOnly _info As New TableLayoutPanel With {.Dock = DockStyle.Top, .Height = 112, .ColumnCount = 3, .RowCount = 2, .BackColor = Theme.Card}
    Private ReadOnly _grid As New DataGridView With {.Dock = DockStyle.Fill, .ReadOnly = True}
    Private ReadOnly _totals As New Label With {.Dock = DockStyle.Fill, .Font = Theme.FontBody, .ForeColor = Theme.TextSecondary, .UseMnemonic = False,
                                               .TextAlign = ContentAlignment.MiddleLeft}
    Private ReadOnly _totalBig As New Label With {.Dock = DockStyle.Right, .Width = 200, .Font = New Font(Theme.SemiboldFamilyName, 18.0F),
                                                  .TextAlign = ContentAlignment.MiddleRight, .UseMnemonic = False}
    Private ReadOnly _paper As New ChipGroup With {.Margin = New Padding(0, 8, 12, 0)}
    Private ReadOnly _btnVoid As New Button With {.Text = "Void sale…", .Height = 40, .Width = 120, .Margin = New Padding(0, 4, 8, 0)}
    Private ReadOnly _btnReturn As New Button With {.Text = "Return items…", .Height = 40, .Width = 136, .Margin = New Padding(0, 4, 8, 0)}

    ''' <summary>True when the sale was voided here (the caller reloads its list).</summary>
    Public Property Changed As Boolean

    ''' <summary>True when the user chose "Return items" (the caller opens the Returns page).</summary>
    Public Property ReturnRequested As Boolean

    Public Sub New(service As SalesService, sale As Sale)
        MyBase.New(sale.InvoiceNo, "", New Size(860, 640), "Reprint receipt")
        _service = service
        CloseButton.Text = "Close"
        BuildBody()
        ShowSale(sale)
        AddHandler _btnVoid.Click, Sub(s, e) VoidSale()
        AddHandler _btnReturn.Click, Sub(s, e)
                                         ReturnRequested = True
                                         DialogResult = DialogResult.Cancel
                                         Close()
                                     End Sub
    End Sub

    ''' <summary>Loads the sale and shows it. Handles "Return items" by opening the Returns page on <paramref name="owner"/>.</summary>
    ''' <returns>True when something changed (voided), so the caller reloads.</returns>
    Public Shared Function ShowFor(owner As IWin32Window, saleId As Integer) As Boolean
        Dim service As New SalesService()
        Dim sale As Sale
        Try
            Cursor.Current = Cursors.WaitCursor
            sale = service.GetSale(saleId)
        Catch ex As Exception
            UiHelpers.ShowFailure("The sale could not be opened.", ex)
            Return False
        Finally
            Cursor.Current = Cursors.Default
        End Try
        If sale Is Nothing Then
            UiHelpers.ShowWarning("This sale no longer exists.")
            Return False
        End If
        Using dlg As New frmSaleDetails(service, sale)
            dlg.ShowDialog(owner)
            If dlg.ReturnRequested Then
                ucReturns.RequestedInvoice = dlg._sale.InvoiceNo
                Dim shell = TryCast(owner, frmMain)
                If shell Is Nothing OrElse Not shell.NavigateTo("pos.returns") Then ucReturns.RequestedInvoice = Nothing
            End If
            Return dlg.Changed
        End Using
    End Function

    Private Sub BuildBody()
        For i = 1 To 3
            _info.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 33.33F))
        Next
        _info.RowStyles.Add(New RowStyle(SizeType.Absolute, 52))
        _info.RowStyles.Add(New RowStyle(SizeType.Absolute, 52))
        Body.Controls.Add(_info)
        _info.BringToFront()

        UiHelpers.StyleGrid(_grid, AppModule.POS)
        _grid.AutoGenerateColumns = False
        UiHelpers.AddColumn(_grid, "ProductName", "Product", 230)
        UiHelpers.AddColumn(_grid, "Qty", "Qty", 55, "qty", alignRight:=True)
        UiHelpers.AddColumn(_grid, "Unit", "Unit", 45)
        UiHelpers.AddColumn(_grid, "UnitPrice", "Price", 75, "peso", alignRight:=True)
        UiHelpers.AddColumn(_grid, "Discount", "Discount", 70, "peso", alignRight:=True)
        UiHelpers.AddColumn(_grid, "LineTotal", "Total", 85, "peso", alignRight:=True)
        UiHelpers.AddColumn(_grid, "QtyReturned", "Returned", 65, "qty", alignRight:=True)
        Dim gridHost As New Panel With {.Dock = DockStyle.Fill, .Padding = New Padding(4, 8, 4, 0), .BackColor = Theme.Card}
        gridHost.Controls.Add(_grid)
        Body.Controls.Add(gridHost)

        Dim totalsRow As New Panel With {.Dock = DockStyle.Bottom, .Height = 56, .BackColor = Theme.Card, .Padding = New Padding(4, 4, 4, 0)}
        totalsRow.Controls.Add(_totals)
        totalsRow.Controls.Add(_totalBig)
        Body.Controls.Add(totalsRow)

        Dim actions As New FlowLayoutPanel With {.Dock = DockStyle.Bottom, .Height = 50, .BackColor = Theme.Card, .WrapContents = False,
                                                 .Padding = New Padding(4, 0, 0, 0)}
        UiHelpers.StyleSecondaryButton(_btnVoid)
        UiHelpers.StyleSecondaryButton(_btnReturn)
        _paper.SetItems(PaperChips)
        _paper.SelectedIndex = If(ReceiptPrinter.DefaultPaperMm = ReceiptPrinter.Paper58, 1, 0)
        actions.Controls.Add(New Label With {.Text = "Receipt paper", .AutoSize = True, .Font = Theme.FontLabelSemibold, .ForeColor = Theme.TextSecondary,
                                             .Margin = New Padding(0, 14, 8, 0), .UseMnemonic = False})
        actions.Controls.Add(_paper)
        actions.Controls.Add(_btnReturn)
        actions.Controls.Add(_btnVoid)
        Body.Controls.Add(actions)
        gridHost.BringToFront()     ' the Fill control docks last
    End Sub

    Private Shared Function InfoCell(caption As String, value As String, Optional valueColor As Color = Nothing) As Control
        Dim p As New Panel With {.Dock = DockStyle.Fill, .BackColor = Theme.Card, .Margin = New Padding(4, 0, 4, 0)}
        p.Controls.Add(New Label With {.Text = If(value, "–"), .Dock = DockStyle.Top, .Height = 24, .Font = Theme.FontBodySemibold, .AutoEllipsis = True,
                                       .ForeColor = If(valueColor.IsEmpty, Theme.Ink, valueColor), .UseMnemonic = False})
        p.Controls.Add(New Label With {.Text = caption, .Dock = DockStyle.Top, .Height = 20, .Font = Theme.FontLabel, .ForeColor = Theme.Muted, .UseMnemonic = False})
        Return p
    End Function

    Private Sub ShowSale(s As Sale)
        _sale = s
        Text = s.InvoiceNo
        Subtitle = s.SaleDate.ToString("dddd, MMMM d, yyyy  h:mm tt", CultureInfo.InvariantCulture) & "  ·  " & s.StatusText
        _info.SuspendLayout()
        _info.Controls.Clear()
        Dim statusColor = If(s.IsVoided, Theme.Danger, If(s.HasReturns, Theme.FromHex("#854D0E"), Theme.FromHex("#15803D")))
        _info.Controls.Add(InfoCell("Invoice", s.InvoiceNo), 0, 0)
        _info.Controls.Add(InfoCell("Cashier", s.CashierName), 1, 0)
        _info.Controls.Add(InfoCell("Status", s.StatusText & If(s.IsVoided AndAlso s.VoidedByName IsNot Nothing, " by " & s.VoidedByName, ""), statusColor), 2, 0)
        _info.Controls.Add(InfoCell("Payment", s.PaymentText & If(s.PaymentRef Is Nothing, "", "  ·  ref " & s.PaymentRef)), 0, 1)
        _info.Controls.Add(InfoCell("Customer" & If(s.VatType = SaleVatType.Regular, "", "  ·  " & s.VatTypeText),
                                    If(s.CustomerName, "Walk-in") & If(s.CustomerTin Is Nothing, "", "  ·  TIN " & s.CustomerTin) &
                                    If(s.ExemptionRef Is Nothing, "", "  ·  cert " & s.ExemptionRef)), 1, 1)
        _info.Controls.Add(InfoCell(If(s.IsVoided, "Void reason", "Refunded"),
                                    If(s.IsVoided, s.VoidReason, If(s.RefundTotal > 0D, UiHelpers.FormatPeso(s.RefundTotal), "–"))), 2, 1)
        _info.ResumeLayout(True)

        _grid.DataSource = s.Items
        _grid.ClearSelection()
        _totals.Text = "Subtotal " & UiHelpers.FormatPeso(s.Subtotal) &
                       If(s.DiscountTotal > 0D, "   ·   Discount -" & UiHelpers.FormatPeso(s.DiscountTotal), "") &
                       If(s.VatRemoved > 0D, "   ·   Less VAT -" & UiHelpers.FormatPeso(s.VatRemoved), "") &
                       If(s.VatType = SaleVatType.Regular,
                          "   ·   VATable " & UiHelpers.FormatPeso(s.VatableSales) & "   ·   VAT " & UiHelpers.FormatPeso(s.VatAmount),
                          "   ·   " & s.VatTypeText & " sales " & UiHelpers.FormatPeso(s.VatExemptSales + s.ZeroRatedSales)) &
                       Environment.NewLine &
                       If(s.PaymentMethod = PaymentMethod.Cash, "Cash " & UiHelpers.FormatPeso(s.AmountPaid) & "   ·   Change " & UiHelpers.FormatPeso(s.ChangeDue),
                          s.PaymentText & " " & UiHelpers.FormatPeso(s.AmountPaid))
        _totalBig.Text = UiHelpers.FormatPeso(s.Total)
        _totalBig.ForeColor = If(s.IsVoided, Theme.Muted, Theme.Current.Accent)
        _totalBig.Font = New Font(Theme.SemiboldFamilyName, 18.0F, If(s.IsVoided, FontStyle.Strikeout, FontStyle.Regular))

        Dim canReturn = Not s.IsVoided AndAlso s.Items.Any(Function(i) i.QtyReturnable > 0D)
        _btnVoid.Enabled = Not s.IsVoided AndAlso Not s.HasReturns
        _btnReturn.Enabled = canReturn
    End Sub

    ''' <summary>Reprint: prints and stays open.</summary>
    Protected Overrides Function PrepareSave() As Action
        Dim paper = If(_paper.SelectedIndex = 1, ReceiptPrinter.Paper58, ReceiptPrinter.Paper80)
        Try
            _service.LogReprint(_sale)
            Dim printed = ReceiptPrinter.Print(ReceiptPrinter.BuildSaleLines(_sale, reprint:=True), paper, "Receipt " & _sale.InvoiceNo, Me)
            ErrorText = ""
            If printed Then Subtitle = "Receipt sent to the printer (" & paper & " mm)."
        Catch ex As Exception
            UiHelpers.ShowFailure("The receipt could not be printed.", ex)
        End Try
        Return Nothing
    End Function

    Private Sub VoidSale()
        If _sale.IsVoided Then Return
        Using dlg As New frmVoidSale(_service, _sale)
            If dlg.ShowDialog(Me) <> DialogResult.OK OrElse dlg.VoidedSale Is Nothing Then Return
            Changed = True
            ShowSale(dlg.VoidedSale)
            UiHelpers.ShowInfo(_sale.InvoiceNo & " was voided. Every line went back to stock.")
        End Using
    End Sub

End Class
