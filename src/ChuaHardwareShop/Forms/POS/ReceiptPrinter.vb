Option Strict On
Option Explicit On

Imports System.Drawing.Printing
Imports System.Globalization

''' <summary>How one receipt line is drawn.</summary>
Public Enum ReceiptStyle
    Normal
    Bold
    ''' <summary>Larger bold text (store name, TOTAL).</summary>
    Big
    Center
    CenterBold
    ''' <summary>A dashed rule across the paper.</summary>
    Divider
    Blank
    ''' <summary>Small Muted-size text (footer, fine print).</summary>
    Small
    ''' <summary>The Chua Hardware logo mark, centered (the line's text is ignored).</summary>
    Logo
End Enum

''' <summary>One line of a receipt: text on the left, an optional amount on the right.</summary>
Public NotInheritable Class ReceiptLine
    Public Sub New(left As String, Optional right As String = Nothing, Optional style As ReceiptStyle = ReceiptStyle.Normal,
                   Optional indent As Single = 0.0F)
        Me.Left = If(left, "")
        Me.Right = right
        Me.Style = style
        Me.Indent = indent
    End Sub
    Public ReadOnly Property Left As String
    Public ReadOnly Property Right As String
    Public ReadOnly Property Style As ReceiptStyle
    ''' <summary>Left indent in millimetres.</summary>
    Public ReadOnly Property Indent As Single

    Public Overrides Function ToString() As String
        Return Left & If(String.IsNullOrEmpty(Right), "", "  " & Right)
    End Function
End Class

''' <summary>
''' Thermal receipts (Plan.md 8.2): 58 mm or 80 mm paper, one long page sized to the content.
''' <see cref="BuildSaleLines"/> and <see cref="BuildEndOfDayLines"/> only build text (no printer needed, easy to check);
''' <see cref="Print"/> sends it to the default printer, or opens a preview when there is no printer.
''' </summary>
Public NotInheritable Class ReceiptPrinter

    Public Const Paper58 As Integer = 58
    Public Const Paper80 As Integer = 80

    Private Sub New()
    End Sub

    ''' <summary>The paper width from Settings (receipt_paper_mm): 58 or 80 (default).</summary>
    Public Shared ReadOnly Property DefaultPaperMm As Integer
        Get
            Return If(AppSettings.GetInteger("receipt_paper_mm", Paper80) = Paper58, Paper58, Paper80)
        End Get
    End Property

    Public Shared ReadOnly Property HasPrinter As Boolean
        Get
            Try
                Return PrinterSettings.InstalledPrinters.Count > 0 AndAlso New PrinterSettings().IsValid
            Catch ex As Exception When TypeOf ex Is InvalidPrinterException OrElse TypeOf ex Is ComponentModel.Win32Exception
                Return False
            End Try
        End Get
    End Property

#Region "Content"

    Private Shared Function Money(v As Decimal) As String
        Return v.ToString("#,##0.00", CultureInfo.InvariantCulture)
    End Function

    ''' <summary>Store header: name, address, TIN line.</summary>
    Private Shared Sub AddStoreHeader(lines As List(Of ReceiptLine))
        lines.Add(New ReceiptLine("", style:=ReceiptStyle.Logo))
        lines.Add(New ReceiptLine(AppSettings.StoreName, style:=ReceiptStyle.Big))
        If Not String.IsNullOrWhiteSpace(AppSettings.StoreAddress) Then lines.Add(New ReceiptLine(AppSettings.StoreAddress, style:=ReceiptStyle.Center))
        If Not String.IsNullOrWhiteSpace(AppSettings.Tin) Then
            lines.Add(New ReceiptLine(If(AppSettings.VatRegistered, "VAT REG TIN: ", "NON-VAT REG TIN: ") & AppSettings.Tin, style:=ReceiptStyle.Center))
        End If
    End Sub

    ''' <summary>The receipt of <paramref name="sale"/> as lines. <paramref name="reprint"/> adds a REPRINT banner.</summary>
    Public Shared Function BuildSaleLines(sale As Sale, reprint As Boolean) As List(Of ReceiptLine)
        If sale Is Nothing Then Throw New ArgumentNullException(NameOf(sale))
        Dim lines As New List(Of ReceiptLine)
        AddStoreHeader(lines)
        lines.Add(New ReceiptLine("", style:=ReceiptStyle.Blank))
        lines.Add(New ReceiptLine("SALES INVOICE", style:=ReceiptStyle.CenterBold))
        If reprint Then lines.Add(New ReceiptLine("*** REPRINT ***", style:=ReceiptStyle.CenterBold))
        If sale.IsVoided Then lines.Add(New ReceiptLine("*** VOIDED ***", style:=ReceiptStyle.CenterBold))
        lines.Add(New ReceiptLine("Invoice", sale.InvoiceNo, ReceiptStyle.Bold))
        lines.Add(New ReceiptLine("Date", sale.SaleDate.ToString("MMM d, yyyy h:mm tt", CultureInfo.InvariantCulture)))
        lines.Add(New ReceiptLine("Cashier", sale.CashierName))
        ' Buyer block (required on exempt / zero-rated invoices; shown for any business buyer with a TIN).
        If Not String.IsNullOrWhiteSpace(sale.CustomerName) Then lines.Add(New ReceiptLine("Sold to", sale.CustomerName))
        If Not String.IsNullOrWhiteSpace(sale.CustomerTin) Then lines.Add(New ReceiptLine("Buyer TIN", sale.CustomerTin))
        If Not String.IsNullOrWhiteSpace(sale.CustomerAddress) Then lines.Add(New ReceiptLine("Address: " & sale.CustomerAddress))
        If sale.VatType <> SaleVatType.Regular Then
            lines.Add(New ReceiptLine(sale.VatTypeText.ToUpperInvariant() & " SALE", style:=ReceiptStyle.CenterBold))
            If Not String.IsNullOrWhiteSpace(sale.ExemptionRef) Then lines.Add(New ReceiptLine("Certificate no.", sale.ExemptionRef))
        End If
        lines.Add(New ReceiptLine("", style:=ReceiptStyle.Divider))

        For Each i In sale.Items
            lines.Add(New ReceiptLine(i.ProductName))
            lines.Add(New ReceiptLine(UiHelpers.FormatQty(i.Qty) & " " & i.Unit & " x " & Money(i.UnitPrice), Money(i.Gross), indent:=3.0F))
            If i.Discount > 0D Then lines.Add(New ReceiptLine("Less discount", "-" & Money(i.Discount), indent:=3.0F))
        Next
        lines.Add(New ReceiptLine("", style:=ReceiptStyle.Divider))

        lines.Add(New ReceiptLine("Subtotal", Money(sale.Subtotal)))
        If sale.DiscountTotal > 0D Then lines.Add(New ReceiptLine("Discount", "-" & Money(sale.DiscountTotal)))
        If sale.VatRemoved > 0D Then
            lines.Add(New ReceiptLine("Less VAT (" & AppSettings.VatRate.ToString("0.##", CultureInfo.InvariantCulture) & "%)", "-" & Money(sale.VatRemoved)))
        End If
        lines.Add(New ReceiptLine("TOTAL", Money(sale.Total), ReceiptStyle.Big))
        If sale.PaymentMethod = PaymentMethod.Cash Then
            lines.Add(New ReceiptLine("Cash", Money(sale.AmountPaid)))
            lines.Add(New ReceiptLine("Change", Money(sale.ChangeDue), ReceiptStyle.Bold))
        Else
            lines.Add(New ReceiptLine(sale.PaymentText, Money(sale.AmountPaid)))
            lines.Add(New ReceiptLine("Ref no.", sale.PaymentRef))
        End If
        lines.Add(New ReceiptLine("", style:=ReceiptStyle.Divider))

        If sale.VatAmount > 0D OrElse AppSettings.VatRegistered Then
            lines.Add(New ReceiptLine("VATable Sales", Money(sale.VatableSales)))
            lines.Add(New ReceiptLine("VAT (" & AppSettings.VatRate.ToString("0.##", CultureInfo.InvariantCulture) & "%)", Money(sale.VatAmount)))
            lines.Add(New ReceiptLine("VAT-Exempt Sales", Money(sale.VatExemptSales)))
            lines.Add(New ReceiptLine("Zero-Rated Sales", Money(sale.ZeroRatedSales)))
        Else
            lines.Add(New ReceiptLine("VAT-Exempt Sales", Money(sale.Total)))
            lines.Add(New ReceiptLine("This document is not valid for claim of input tax.", style:=ReceiptStyle.Small))
        End If
        lines.Add(New ReceiptLine("", style:=ReceiptStyle.Divider))
        lines.Add(New ReceiptLine(sale.Items.Count & If(sale.Items.Count = 1, " item", " items") & ", qty " &
                                  UiHelpers.FormatQty(sale.Items.Sum(Function(i) i.Qty)), style:=ReceiptStyle.Center))
        If sale.IsVoided AndAlso Not String.IsNullOrEmpty(sale.VoidReason) Then
            lines.Add(New ReceiptLine("Voided: " & sale.VoidReason, style:=ReceiptStyle.Center))
        End If
        If Not String.IsNullOrWhiteSpace(AppSettings.ReceiptFooter) Then
            lines.Add(New ReceiptLine("", style:=ReceiptStyle.Blank))
            lines.Add(New ReceiptLine(AppSettings.ReceiptFooter, style:=ReceiptStyle.Center))
        End If
        If reprint Then
            lines.Add(New ReceiptLine("Reprinted " & DateTime.Now.ToString("MMM d, yyyy h:mm tt", CultureInfo.InvariantCulture), style:=ReceiptStyle.Small))
        End If
        Return lines
    End Function

    ''' <summary>End-of-day reading: the store total and, when there are several, each cashier.</summary>
    Public Shared Function BuildEndOfDayLines(summary As EndOfDaySummary) As List(Of ReceiptLine)
        If summary Is Nothing Then Throw New ArgumentNullException(NameOf(summary))
        Dim lines As New List(Of ReceiptLine)
        AddStoreHeader(lines)
        lines.Add(New ReceiptLine("", style:=ReceiptStyle.Blank))
        lines.Add(New ReceiptLine("END OF DAY SUMMARY", style:=ReceiptStyle.CenterBold))
        lines.Add(New ReceiptLine("Date", summary.Day.ToString("MMM d, yyyy", CultureInfo.InvariantCulture)))
        lines.Add(New ReceiptLine("Printed", summary.GeneratedAt.ToString("MMM d, h:mm tt", CultureInfo.InvariantCulture)))
        If Session.IsLoggedIn Then lines.Add(New ReceiptLine("By", Session.CurrentUser.FullName))

        AddDayBlock(lines, summary.Total)
        If summary.Cashiers.Count > 1 Then
            For Each c In summary.Cashiers
                AddDayBlock(lines, c)
            Next
        End If
        Return lines
    End Function

    Private Shared Sub AddDayBlock(lines As List(Of ReceiptLine), c As CashierDaySummary)
        lines.Add(New ReceiptLine("", style:=ReceiptStyle.Divider))
        lines.Add(New ReceiptLine(c.CashierName, style:=ReceiptStyle.Bold))
        If c.FirstInvoice IsNot Nothing Then
            lines.Add(New ReceiptLine("First invoice", c.FirstInvoice))
            lines.Add(New ReceiptLine("Last invoice", c.LastInvoice))
        End If
        lines.Add(New ReceiptLine("Transactions", c.Transactions.ToString(CultureInfo.InvariantCulture)))
        lines.Add(New ReceiptLine("Gross sales", Money(c.GrossSales)))
        lines.Add(New ReceiptLine("Discounts", "-" & Money(c.Discounts)))
        lines.Add(New ReceiptLine("Sales (after discount)", Money(c.SalesTotal)))
        lines.Add(New ReceiptLine("Returns (" & c.ReturnCount & ")", "-" & Money(c.RefundAmount)))
        lines.Add(New ReceiptLine("NET SALES", Money(c.NetSales), ReceiptStyle.Bold))
        lines.Add(New ReceiptLine("Voided (" & c.VoidCount & ")", Money(c.VoidAmount)))
        lines.Add(New ReceiptLine("VATable sales", Money(c.VatableSales)))
        lines.Add(New ReceiptLine("VAT", Money(c.VatAmount)))
        lines.Add(New ReceiptLine("VAT-exempt sales", Money(c.VatExemptSales)))
        lines.Add(New ReceiptLine("Zero-rated sales", Money(c.ZeroRatedSales)))
        lines.Add(New ReceiptLine("Cash", Money(c.CashSales), indent:=3.0F))
        lines.Add(New ReceiptLine("GCash", Money(c.GCashSales), indent:=3.0F))
        lines.Add(New ReceiptLine("Maya", Money(c.MayaSales), indent:=3.0F))
        lines.Add(New ReceiptLine("Card", Money(c.CardSales), indent:=3.0F))
        lines.Add(New ReceiptLine("Expected cash in drawer", Money(c.ExpectedCash), ReceiptStyle.Bold))
    End Sub

#End Region

#Region "Printing"

    ''' <summary>
    ''' Prints <paramref name="lines"/> on <paramref name="paperMm"/> paper. With <paramref name="preview"/>, or when
    ''' no printer is installed, a print preview opens instead (it can print from there).
    ''' Returns True when the receipt went to the printer, False when it was only previewed.
    ''' </summary>
    Public Shared Function Print(lines As IList(Of ReceiptLine), paperMm As Integer, documentName As String,
                                 owner As IWin32Window, Optional preview As Boolean = False) As Boolean
        Using doc As New ReceiptDocument(lines, If(paperMm = Paper58, Paper58, Paper80), documentName)
            If preview OrElse Not HasPrinter Then
                Using dlg As New PrintPreviewDialog With {.Document = doc, .Width = 520, .Height = 820, .ShowIcon = False,
                                                          .Text = documentName & " – preview", .UseAntiAlias = True}
                    dlg.PrintPreviewControl.Zoom = 1.0
                    dlg.ShowDialog(owner)
                End Using
                Return False
            End If
            doc.PrintController = New StandardPrintController()     ' no "Printing page 1" pop-up
            doc.Print()
            Return True
        End Using
    End Function

    ''' <summary>Renders the receipt to a bitmap (96 dpi), e.g. for checks and screenshots.</summary>
    Public Shared Function RenderToBitmap(lines As IList(Of ReceiptLine), paperMm As Integer) As Bitmap
        Using doc As New ReceiptDocument(lines, paperMm, "Receipt")
            Dim heightMm = doc.MeasureHeightMm()
            Dim bmp As New Bitmap(CInt(paperMm / 25.4 * 96), CInt(heightMm / 25.4 * 96) + 2)
            bmp.SetResolution(96, 96)
            Using g = Graphics.FromImage(bmp)
                g.Clear(Color.White)
                doc.Render(g, True)
            End Using
            Return bmp
        End Using
    End Function

    ''' <summary>The receipt page: monospace text laid out in millimetres, one page as long as the content.</summary>
    Private NotInheritable Class ReceiptDocument
        Inherits PrintDocument

        Private Const SideMarginMm As Single = 3.0F
        Private Const TopMarginMm As Single = 3.0F
        Private Const BottomMarginMm As Single = 10.0F     ' room for the cutter

        Private ReadOnly _lines As IList(Of ReceiptLine)
        Private ReadOnly _paperMm As Integer
        Private ReadOnly _font As Font
        Private ReadOnly _bold As Font
        Private ReadOnly _big As Font
        Private ReadOnly _small As Font

        Public Sub New(lines As IList(Of ReceiptLine), paperMm As Integer, name As String)
            _lines = If(lines, New List(Of ReceiptLine)())
            _paperMm = paperMm
            DocumentName = name
            Dim size = If(paperMm = Paper58, 7.0F, 8.5F)
            _font = New Font("Consolas", size, FontStyle.Regular, GraphicsUnit.Point)
            _bold = New Font("Consolas", size, FontStyle.Bold, GraphicsUnit.Point)
            _big = New Font("Consolas", size + 2.5F, FontStyle.Bold, GraphicsUnit.Point)
            _small = New Font("Consolas", size - 1.0F, FontStyle.Regular, GraphicsUnit.Point)
            OriginAtMargins = False
            DefaultPageSettings.Margins = New Margins(0, 0, 0, 0)
            DefaultPageSettings.PaperSize = New PaperSize("Receipt " & paperMm & " mm", Hundredths(paperMm), Hundredths(MeasureHeightMm()))
        End Sub

        Private Shared Function Hundredths(mm As Single) As Integer
            Return CInt(Math.Ceiling(mm / 25.4F * 100.0F))
        End Function

        Public Function MeasureHeightMm() As Single
            Using bmp As New Bitmap(1, 1)
                Using g = Graphics.FromImage(bmp)
                    Return Render(g, False) + BottomMarginMm
                End Using
            End Using
        End Function

        Protected Overrides Sub OnPrintPage(e As PrintPageEventArgs)
            MyBase.OnPrintPage(e)
            Render(e.Graphics, True)
            e.HasMorePages = False
        End Sub

        Private Function FontFor(style As ReceiptStyle) As Font
            Select Case style
                Case ReceiptStyle.Bold, ReceiptStyle.CenterBold : Return _bold
                Case ReceiptStyle.Big : Return _big
                Case ReceiptStyle.Small : Return _small
                Case Else : Return _font
            End Select
        End Function

        ''' <summary>Lays out (and with <paramref name="draw"/> paints) every line. Returns the height used, in mm.</summary>
        Public Function Render(g As Graphics, draw As Boolean) As Single
            Dim oldUnit = g.PageUnit
            g.PageUnit = GraphicsUnit.Millimeter
            g.TextRenderingHint = Drawing.Text.TextRenderingHint.AntiAliasGridFit
            Dim width = _paperMm - SideMarginMm * 2.0F
            Dim y = TopMarginMm
            Using fmt = CType(StringFormat.GenericTypographic.Clone(), StringFormat)
                fmt.FormatFlags = fmt.FormatFlags Or StringFormatFlags.MeasureTrailingSpaces
                For Each line In _lines
                    Dim f = FontFor(line.Style)
                    Dim lineH = f.GetHeight(g)
                    Select Case line.Style
                        Case ReceiptStyle.Blank
                            y += lineH * 0.6F
                        Case ReceiptStyle.Logo
                            ' Solid black: thermal printers have no grays.
                            Dim markH = If(_paperMm = Paper58, 8.0F, 10.0F)
                            If draw Then BrandMark.Draw(g, New RectangleF(SideMarginMm, y, width, markH), Color.Black)
                            y += markH + lineH * 0.4F
                        Case ReceiptStyle.Divider
                            y += lineH * 0.35F
                            If draw Then
                                Using pen As New Pen(Color.Black, 0.2F) With {.DashStyle = Drawing2D.DashStyle.Dash}
                                    g.DrawLine(pen, SideMarginMm, y, SideMarginMm + width, y)
                                End Using
                            End If
                            y += lineH * 0.45F
                        Case Else
                            Dim centered = line.Style = ReceiptStyle.Center OrElse line.Style = ReceiptStyle.CenterBold OrElse
                                           (line.Style = ReceiptStyle.Big AndAlso String.IsNullOrEmpty(line.Right)) OrElse
                                           line.Style = ReceiptStyle.Small
                            Dim x = SideMarginMm + line.Indent
                            Dim avail = width - line.Indent
                            Dim rightW = 0.0F
                            If Not String.IsNullOrEmpty(line.Right) Then
                                rightW = g.MeasureString(line.Right, f, PointF.Empty, fmt).Width
                                avail = Math.Max(avail * 0.35F, avail - rightW - 2.0F)
                            End If
                            Dim wrapped = Wrap(g, line.Left, f, avail, fmt)
                            For i = 0 To wrapped.Count - 1
                                If draw Then
                                    Dim text = wrapped(i)
                                    Dim tx = x
                                    If centered Then tx = SideMarginMm + (width - g.MeasureString(text, f, PointF.Empty, fmt).Width) / 2.0F
                                    g.DrawString(text, f, Brushes.Black, tx, y, fmt)
                                    If i = 0 AndAlso rightW > 0 Then g.DrawString(line.Right, f, Brushes.Black, SideMarginMm + width - rightW, y, fmt)
                                End If
                                y += lineH
                            Next
                    End Select
                Next
            End Using
            g.PageUnit = oldUnit
            Return y
        End Function

        ''' <summary>Word-wraps <paramref name="text"/> to <paramref name="width"/> mm (long words are cut).</summary>
        Private Shared Function Wrap(g As Graphics, text As String, f As Font, width As Single, fmt As StringFormat) As List(Of String)
            Dim result As New List(Of String)
            If String.IsNullOrEmpty(text) Then
                result.Add("")
                Return result
            End If
            Dim current = ""
            For Each word In text.Split(" "c)
                Dim candidate = If(current.Length = 0, word, current & " " & word)
                If g.MeasureString(candidate, f, PointF.Empty, fmt).Width <= width Then
                    current = candidate
                    Continue For
                End If
                If current.Length > 0 Then result.Add(current)
                current = word
                While current.Length > 1 AndAlso g.MeasureString(current, f, PointF.Empty, fmt).Width > width
                    Dim cut = current.Length - 1
                    While cut > 1 AndAlso g.MeasureString(current.Substring(0, cut), f, PointF.Empty, fmt).Width > width
                        cut -= 1
                    End While
                    result.Add(current.Substring(0, cut))
                    current = current.Substring(cut)
                End While
            Next
            If current.Length > 0 Then result.Add(current)
            Return result
        End Function

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then
                _font.Dispose()
                _bold.Dispose()
                _big.Dispose()
                _small.Dispose()
            End If
            MyBase.Dispose(disposing)
        End Sub
    End Class

#End Region

End Class
