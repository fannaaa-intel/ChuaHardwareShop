Option Strict On
Option Explicit On

Imports System.Drawing.Printing
Imports System.Globalization

''' <summary>
''' Prints a purchase order on A4 (Plan.md 8.4 "print PO"): store header, PO number and dates, supplier block, the lines
''' (SKU, description, qty, unit, unit cost, amount), the total and signature lines. Long orders continue on more pages.
''' The print preview opens first; it prints from there (or shows the page when no printer is installed).
''' </summary>
Public NotInheritable Class PurchaseOrderPrinter

    Private Sub New()
    End Sub

    ''' <summary>Opens the print preview of <paramref name="po"/> (with its lines loaded).</summary>
    Public Shared Sub ShowPreview(po As PurchaseOrder, owner As IWin32Window)
        If po Is Nothing Then Throw New ArgumentNullException(NameOf(po))
        Using doc As New PurchaseOrderDocument(po)
            Using dlg As New PrintPreviewDialog With {.Document = doc, .Width = 900, .Height = 980, .ShowIcon = False,
                                                      .Text = po.PoNo & " – print preview", .UseAntiAlias = True}
                dlg.PrintPreviewControl.Zoom = 0.75
                dlg.ShowDialog(owner)
            End Using
        End Using
    End Sub

    ''' <summary>Renders page <paramref name="pageIndex"/> (0-based) at 96 dpi, for checks and screenshots.</summary>
    Public Shared Function RenderToBitmap(po As PurchaseOrder, Optional pageIndex As Integer = 0) As Bitmap
        Using doc As New PurchaseOrderDocument(po)
            Dim controller As New PreviewPrintController()
            doc.PrintController = controller
            doc.Print()
            Dim pages = controller.GetPreviewPageInfo()
            Dim img = pages(Math.Min(pageIndex, pages.Length - 1)).Image
            Dim bmp As New Bitmap(827, 1169)
            Using g = Graphics.FromImage(bmp)
                g.Clear(Color.White)
                g.DrawImage(img, 0, 0, 827, 1169)
            End Using
            For Each p In pages
                p.Image.Dispose()
            Next
            Return bmp
        End Using
    End Function

    ''' <summary>The A4 document. Lines that do not fit continue on the next page.</summary>
    Private NotInheritable Class PurchaseOrderDocument
        Inherits PrintDocument

        Private ReadOnly _po As PurchaseOrder
        Private _nextLine As Integer
        Private _page As Integer

        Private ReadOnly _fTitle As New Font("Segoe UI Semibold", 18.0F)
        Private ReadOnly _fStore As New Font("Segoe UI Semibold", 13.0F)
        Private ReadOnly _fBody As New Font("Segoe UI", 9.5F)
        Private ReadOnly _fBold As New Font("Segoe UI Semibold", 9.5F)
        Private ReadOnly _fSmall As New Font("Segoe UI", 8.0F)

        Public Sub New(po As PurchaseOrder)
            _po = po
            DocumentName = po.PoNo
            DefaultPageSettings.PaperSize = New PaperSize("A4", 827, 1169)
            DefaultPageSettings.Margins = New Margins(55, 55, 50, 50)
        End Sub

        Protected Overrides Sub OnBeginPrint(e As PrintEventArgs)
            MyBase.OnBeginPrint(e)
            _nextLine = 0
            _page = 0
        End Sub

        Private Shared Function Money(v As Decimal) As String
            Return v.ToString("#,##0.00", CultureInfo.InvariantCulture)
        End Function

        Protected Overrides Sub OnPrintPage(e As PrintPageEventArgs)
            MyBase.OnPrintPage(e)
            _page += 1
            Dim g = e.Graphics
            g.TextRenderingHint = Drawing.Text.TextRenderingHint.AntiAliasGridFit
            Dim m = e.MarginBounds
            Dim ink = Brushes.Black
            Dim muted As New SolidBrush(Color.FromArgb(90, 90, 90))
            Dim y As Single = m.Top
            Dim right As New StringFormat With {.Alignment = StringAlignment.Far}

            ' Header: logo mark and store on the left, title and number on the right.
            Dim markH = 56.0F
            BrandMark.Draw(g, New RectangleF(m.Left, y, markH * BrandMark.AspectRatio, markH), BrandMark.BrandColor)
            Dim textX = m.Left + markH * BrandMark.AspectRatio + 14.0F
            g.DrawString(AppSettings.StoreName, _fStore, ink, textX, y)
            g.DrawString("PURCHASE ORDER", _fTitle, ink, m.Right, y - 4, right)
            y += 26
            If Not String.IsNullOrWhiteSpace(AppSettings.StoreAddress) Then g.DrawString(AppSettings.StoreAddress, _fBody, muted, textX, y)
            g.DrawString(_po.PoNo, _fBold, ink, m.Right, y + 8, right)
            y += 18
            If Not String.IsNullOrWhiteSpace(AppSettings.Tin) Then g.DrawString("TIN: " & AppSettings.Tin, _fBody, muted, textX, y)
            y += 30

            If _page = 1 Then
                ' Supplier block and order details.
                Dim colW = m.Width / 2.0F
                Dim boxTop = y
                g.DrawString("SUPPLIER", _fSmall, muted, m.Left, y)
                g.DrawString("ORDER DETAILS", _fSmall, muted, m.Left + colW + 10, y)
                y += 16
                Dim supplierLines As New List(Of String) From {_po.SupplierName}
                If Not String.IsNullOrWhiteSpace(_po.SupplierAddress) Then supplierLines.Add(_po.SupplierAddress)
                If Not String.IsNullOrWhiteSpace(_po.SupplierContact) Then supplierLines.Add("Attn: " & _po.SupplierContact)
                If Not String.IsNullOrWhiteSpace(_po.SupplierPhone) Then supplierLines.Add("Tel: " & _po.SupplierPhone)
                Dim details As New List(Of String) From {
                    "Order date: " & _po.OrderDate.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture),
                    "Deliver by: " & If(_po.ExpectedDate.HasValue, _po.ExpectedDate.Value.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture), "—"),
                    "Terms: " & If(String.IsNullOrWhiteSpace(_po.SupplierTerms), "—", _po.SupplierTerms)
                }
                If Not String.IsNullOrEmpty(_po.PrNo) Then details.Add("Reference: " & _po.PrNo)
                Dim yl = y, yr = y
                For i = 0 To supplierLines.Count - 1
                    Dim f = If(i = 0, _fBold, _fBody)
                    Dim size = g.MeasureString(supplierLines(i), f, CInt(colW - 10))
                    g.DrawString(supplierLines(i), f, ink, New RectangleF(m.Left, yl, colW - 10, size.Height))
                    yl += size.Height + 1
                Next
                For Each d In details
                    g.DrawString(d, _fBody, ink, m.Left + colW + 10, yr)
                    yr += 17
                Next
                y = Math.Max(yl, yr) + 18
                g.DrawLine(Pens.LightGray, m.Left, boxTop - 6, m.Right, boxTop - 6)
            Else
                g.DrawString(_po.SupplierName & "  ·  continued (page " & _page & ")", _fBody, muted, m.Left, y)
                y += 24
            End If

            ' Lines table.
            ' Column boundaries: 7 columns need 8 edges.
            Dim cols = {m.Left, m.Left + 28, m.Left + 128, m.Right - 330, m.Right - 260, m.Right - 205, m.Right - 110, m.Right}
            Dim headers = {"#", "SKU", "Description", "Qty", "Unit", "Unit cost", "Amount"}
            Using headBrush As New SolidBrush(Color.FromArgb(255, 240, 229))
                g.FillRectangle(headBrush, m.Left, y, m.Width, 24)
            End Using
            For i = 0 To headers.Length - 1
                Dim alignRight = (i = 3 OrElse i = 5 OrElse i = 6)
                DrawCell(g, headers(i), _fBold, ink, cols, i, y + 4, alignRight)
            Next
            y += 28

            Dim footerSpace = If(_nextLine + RowsThatFit(m.Bottom - y - 170) >= _po.Items.Count, 170, 30)
            While _nextLine < _po.Items.Count AndAlso y + 22 <= m.Bottom - footerSpace
                Dim it = _po.Items(_nextLine)
                Dim values = {(_nextLine + 1).ToString(CultureInfo.InvariantCulture), it.Sku, it.ProductName, UiHelpers.FormatQty(it.QtyOrdered),
                              it.Unit, Money(it.UnitCost), Money(it.LineTotal)}
                For i = 0 To values.Length - 1
                    DrawCell(g, values(i), _fBody, ink, cols, i, y, i = 3 OrElse i = 5 OrElse i = 6)
                Next
                y += 20
                g.DrawLine(Pens.Gainsboro, m.Left, y, m.Right, y)
                y += 2
                _nextLine += 1
            End While

            If _nextLine < _po.Items.Count Then
                g.DrawString("Continued on the next page…", _fSmall, muted, m.Right, m.Bottom - 14, right)
                e.HasMorePages = True
                muted.Dispose()
                Return
            End If

            ' Total and signatures (last page).
            y += 8
            g.DrawString("TOTAL", _fBold, ink, cols(5), y)
            g.DrawString(UiHelpers.PesoSign & " " & Money(_po.TotalAmount), _fStore, ink, m.Right, y - 3, right)
            y += 30
            g.DrawString(_po.Items.Count & " line(s). Please deliver with your delivery receipt and quote " & _po.PoNo & ".", _fSmall, muted, m.Left, y)

            Dim sigY = m.Bottom - 70
            Dim sigW = (m.Width - 60) / 3.0F
            Dim labels = {"Prepared by", "Approved by", "Received by (supplier)"}
            Dim names = {_po.CreatedByName, If(_po.ApprovedByName, ""), ""}
            For i = 0 To 2
                Dim x = m.Left + i * (sigW + 30)
                g.DrawString(names(i), _fBody, ink, x, sigY - 18)
                g.DrawLine(Pens.Black, x, sigY, x + sigW, sigY)
                g.DrawString(labels(i), _fSmall, muted, x, sigY + 3)
            Next
            g.DrawString("Printed " & DateTime.Now.ToString("MMM d, yyyy h:mm tt", CultureInfo.InvariantCulture) & "  ·  page " & _page,
                         _fSmall, muted, m.Right, m.Bottom + 10, right)
            e.HasMorePages = False
            muted.Dispose()
        End Sub

        Private Shared Function RowsThatFit(height As Single) As Integer
            Return Math.Max(0, CInt(Math.Floor(height / 22.0F)))
        End Function

        Private Shared Sub DrawCell(g As Graphics, text As String, f As Font, b As Brush, cols As Integer(), i As Integer, y As Single, alignRight As Boolean)
            Dim rect As New RectangleF(cols(i) + 3, y, cols(i + 1) - cols(i) - 6, 20)
            Using fmt As New StringFormat With {.Trimming = StringTrimming.EllipsisCharacter, .FormatFlags = StringFormatFlags.NoWrap,
                                                .Alignment = If(alignRight, StringAlignment.Far, StringAlignment.Near)}
                g.DrawString(If(text, ""), f, b, rect, fmt)
            End Using
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then
                _fTitle.Dispose()
                _fStore.Dispose()
                _fBody.Dispose()
                _fBold.Dispose()
                _fSmall.Dispose()
            End If
            MyBase.Dispose(disposing)
        End Sub
    End Class

End Class
