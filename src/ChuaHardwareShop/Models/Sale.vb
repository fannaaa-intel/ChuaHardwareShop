Option Strict On
Option Explicit On

Imports System.ComponentModel

''' <summary>sales.payment_method.</summary>
Public Enum PaymentMethod
    Cash = 0
    GCash = 1
    Maya = 2
    Card = 3
End Enum

''' <summary>
''' sales.vat_type: how VAT applies to the whole invoice (BIR invoice breakdown).
''' Regular = shelf prices include 12 % VAT. VatExempt / ZeroRated (e.g. PEZA / BOI-registered or diplomatic
''' buyers with a certificate) = the VAT is taken out of the price and the sale is reported as exempt / zero-rated.
''' </summary>
Public Enum SaleVatType
    Regular = 0
    VatExempt = 1
    ZeroRated = 2
End Enum

''' <summary>sales.status.</summary>
Public Enum SaleStatus
    Completed = 0
    Voided = 1
End Enum

''' <summary>Units that may be sold in fractions (nails and wire by the kilo, rope by the meter).</summary>
Public Module SaleUnits

    Private ReadOnly DecimalUnits As String() = {"kg", "m"}

    Public Function AllowsDecimalQty(unit As String) As Boolean
        Return DecimalUnits.Contains(If(unit, "").Trim().ToLowerInvariant())
    End Function

End Module

''' <summary>
''' Totals of a sale with VAT-inclusive shelf prices (Plan.md 6.3), split the way a BIR sales invoice shows them:
''' <list type="bullet">
''' <item>Regular: total = subtotal − discounts; VATable = total / (1 + rate), VAT = total − VATable.</item>
''' <item>VAT-exempt / zero-rated: the VAT is taken out (total = net / (1 + rate), shown as "Less VAT");
''' the whole total is VAT-exempt or zero-rated sales and no VAT is charged.</item>
''' <item>A non-VAT store charges no VAT: its sales are reported as VAT-exempt.</item>
''' </list>
''' </summary>
Public NotInheritable Class SaleTotals
    Public Property Subtotal As Decimal
    Public Property DiscountTotal As Decimal
    ''' <summary>VAT taken out of an exempt / zero-rated sale (0 for a regular sale).</summary>
    Public Property VatRemoved As Decimal
    Public Property Total As Decimal
    Public Property VatableSales As Decimal
    Public Property VatAmount As Decimal
    Public Property VatExemptSales As Decimal
    Public Property ZeroRatedSales As Decimal
    Public Property VatType As SaleVatType
    Public Property VatRate As Decimal
    Public Property VatRegistered As Boolean
    Public Property ItemCount As Integer
    Public Property TotalQty As Decimal

    ''' <summary>Totals of <paramref name="lines"/> with the VAT settings of <see cref="AppSettings"/>.</summary>
    Public Shared Function Compute(lines As IEnumerable(Of CartLine), Optional vatType As SaleVatType = SaleVatType.Regular) As SaleTotals
        Return Compute(lines, AppSettings.VatRegistered, AppSettings.VatRate, vatType)
    End Function

    Public Shared Function Compute(lines As IEnumerable(Of CartLine), vatRegistered As Boolean, vatRate As Decimal,
                                   Optional vatType As SaleVatType = SaleVatType.Regular) As SaleTotals
        Dim list = If(lines, Enumerable.Empty(Of CartLine)()).ToList()
        Dim registered = vatRegistered AndAlso vatRate > 0D
        Dim t As New SaleTotals With {
            .Subtotal = list.Sum(Function(l) l.Gross),
            .DiscountTotal = list.Sum(Function(l) l.Discount),
            .ItemCount = list.Count,
            .TotalQty = list.Sum(Function(l) l.Qty),
            .VatRegistered = vatRegistered,
            .VatRate = vatRate,
            .VatType = If(registered, vatType, SaleVatType.Regular)
        }
        Dim net = t.Subtotal - t.DiscountTotal
        If Not registered Then
            t.Total = net
            t.VatExemptSales = net                 ' a non-VAT store's sales are VAT-exempt
        ElseIf t.VatType = SaleVatType.Regular Then
            t.Total = net
            SplitVat(net, True, vatRate, t.VatableSales, t.VatAmount)
        Else
            t.Total = RemoveVat(net, vatRate)
            t.VatRemoved = net - t.Total
            If t.VatType = SaleVatType.ZeroRated Then t.ZeroRatedSales = t.Total Else t.VatExemptSales = t.Total
        End If
        Return t
    End Function

    ''' <summary>A VAT-inclusive amount without its VAT: 1,120.00 at 12 % -> 1,000.00.</summary>
    Public Shared Function RemoveVat(amount As Decimal, vatRate As Decimal) As Decimal
        Return Math.Round(amount / (1D + vatRate / 100D), 2, MidpointRounding.AwayFromZero)
    End Function

    ''' <summary>
    ''' What each line really costs the customer (sale_items.line_total). Regular: the cart line total. Exempt /
    ''' zero-rated: the line without VAT; the last line takes the rounding so the lines add up to <see cref="Total"/>
    ''' (returns refund from these amounts).
    ''' </summary>
    Public Function LineTotalsFor(lines As IList(Of CartLine)) As List(Of Decimal)
        If VatRemoved = 0D Then Return lines.Select(Function(l) l.LineTotal).ToList()
        Dim result = lines.Select(Function(l) RemoveVat(l.LineTotal, VatRate)).ToList()
        If result.Count > 0 Then result(result.Count - 1) += Total - result.Sum()
        Return result
    End Function

    ''' <summary>VAT-inclusive split: 1,120.00 at 12 % -> vatable 1,000.00 + VAT 120.00.</summary>
    Public Shared Sub SplitVat(total As Decimal, vatRegistered As Boolean, vatRate As Decimal,
                               ByRef vatable As Decimal, ByRef vat As Decimal)
        If Not vatRegistered OrElse vatRate <= 0D Then
            vatable = 0D
            vat = 0D
            Return
        End If
        vatable = Math.Round(total / (1D + vatRate / 100D), 2, MidpointRounding.AwayFromZero)
        vat = total - vatable
    End Sub
End Class

''' <summary>One line of the cart on the New sale screen (bound to the cart grid).</summary>
Public Class CartLine
    Implements INotifyPropertyChanged

    Private _qty As Decimal
    Private _discount As Decimal
    Private _unitPrice As Decimal

    Public Event PropertyChanged As PropertyChangedEventHandler Implements INotifyPropertyChanged.PropertyChanged

    Public Property ProductId As Integer
    Public Property Sku As String = ""
    Public Property Barcode As String
    Public Property Name As String = ""
    Public Property Unit As String = "pc"

    ''' <summary>Stock on hand when the product was last read (for the live stock check).</summary>
    Public Property StockOnHand As Decimal

    Public Property UnitPrice As Decimal
        Get
            Return _unitPrice
        End Get
        Set(value As Decimal)
            _unitPrice = value
            Changed()
        End Set
    End Property

    Public Property Qty As Decimal
        Get
            Return _qty
        End Get
        Set(value As Decimal)
            _qty = value
            Changed()
        End Set
    End Property

    ''' <summary>Line discount in pesos (not percent).</summary>
    Public Property Discount As Decimal
        Get
            Return _discount
        End Get
        Set(value As Decimal)
            _discount = value
            Changed()
        End Set
    End Property

    Public ReadOnly Property AllowsDecimal As Boolean
        Get
            Return AllowsDecimalQty(Unit)
        End Get
    End Property

    ''' <summary>qty × price, rounded to centavos.</summary>
    Public ReadOnly Property Gross As Decimal
        Get
            Return Math.Round(_qty * _unitPrice, 2, MidpointRounding.AwayFromZero)
        End Get
    End Property

    Public ReadOnly Property LineTotal As Decimal
        Get
            Return Gross - _discount
        End Get
    End Property

    Public ReadOnly Property ProductText As String
        Get
            Return Name
        End Get
    End Property

    Public ReadOnly Property QtyText As String
        Get
            Return UiHelpers.FormatQty(_qty)
        End Get
    End Property

    Public ReadOnly Property StockAfter As Decimal
        Get
            Return StockOnHand - _qty
        End Get
    End Property

    Public Shared Function FromProduct(p As Product, qty As Decimal) As CartLine
        Return New CartLine With {
            .ProductId = p.ProductId, .Sku = p.Sku, .Barcode = p.Barcode, .Name = p.Name, .Unit = p.Unit,
            .StockOnHand = p.StockQty, .UnitPrice = p.SellingPrice, .Qty = qty
        }
    End Function

    Private Sub Changed()
        RaiseEvent PropertyChanged(Me, New PropertyChangedEventArgs(Nothing))
    End Sub
End Class

''' <summary>How the customer paid (from the payment dialog).</summary>
Public NotInheritable Class PaymentInfo
    Public Property Method As PaymentMethod = PaymentMethod.Cash
    ''' <summary>Cash tendered; for GCash / Maya / Card the exact total.</summary>
    Public Property AmountPaid As Decimal
    ''' <summary>GCash / Maya / Card reference or approval number. Nothing for cash.</summary>
    Public Property Reference As String
    Public Property CustomerName As String
    ''' <summary>Regular, VAT-exempt or zero-rated invoice.</summary>
    Public Property VatType As SaleVatType = SaleVatType.Regular
    ''' <summary>Buyer's TIN (business buyers; required for exempt / zero-rated sales).</summary>
    Public Property CustomerTin As String
    Public Property CustomerAddress As String
    ''' <summary>Exemption / zero-rating certificate number (required for exempt / zero-rated sales).</summary>
    Public Property ExemptionRef As String
End Class

''' <summary>A row of sale_items with the product's name.</summary>
Public Class SaleItem
    Public Property SaleItemId As Integer
    Public Property SaleId As Integer
    Public Property ProductId As Integer
    Public Property ProductName As String = ""
    Public Property Sku As String = ""
    Public Property Unit As String = ""
    Public Property Qty As Decimal
    Public Property UnitPrice As Decimal
    Public Property Discount As Decimal
    Public Property LineTotal As Decimal
    Public Property QtyReturned As Decimal

    ''' <summary>qty × shelf price (before the discount and, on an exempt / zero-rated sale, before VAT removal).</summary>
    Public ReadOnly Property Gross As Decimal
        Get
            Return Math.Round(Qty * UnitPrice, 2, MidpointRounding.AwayFromZero)
        End Get
    End Property

    ''' <summary>What can still be returned.</summary>
    Public ReadOnly Property QtyReturnable As Decimal
        Get
            Return Qty - QtyReturned
        End Get
    End Property

    ''' <summary>Refund for <paramref name="returnQty"/> units at the price actually paid (after the line discount).</summary>
    Public Function RefundFor(returnQty As Decimal) As Decimal
        If Qty <= 0D OrElse returnQty <= 0D Then Return 0D
        ' Cumulative: (refund of everything returned after this) − (refund of everything returned before). Rounding the
        ' running total, not each return, makes the refunds of a line always add up to exactly what was paid
        ' (₱10.00 for 3 units returned one by one: 3.33 + 3.34 + 3.33, not 3.33 × 3 = 9.99).
        Dim after = If(returnQty + QtyReturned >= Qty, LineTotal, Math.Round(LineTotal / Qty * (QtyReturned + returnQty), 2, MidpointRounding.AwayFromZero))
        Dim before = Math.Round(LineTotal / Qty * QtyReturned, 2, MidpointRounding.AwayFromZero)
        Return after - before
    End Function
End Class

''' <summary>A row of sales with its items and names.</summary>
Public Class Sale
    Public Property SaleId As Integer
    Public Property InvoiceNo As String = ""
    Public Property CashierId As Integer
    Public Property CashierName As String = ""
    Public Property SaleDate As DateTime
    Public Property Subtotal As Decimal
    Public Property DiscountTotal As Decimal
    Public Property VatableSales As Decimal
    Public Property VatAmount As Decimal
    Public Property Total As Decimal
    Public Property AmountPaid As Decimal
    Public Property ChangeDue As Decimal
    Public Property PaymentMethod As PaymentMethod
    Public Property PaymentRef As String
    Public Property CustomerName As String
    Public Property CustomerTin As String
    Public Property CustomerAddress As String
    Public Property VatType As SaleVatType
    Public Property VatExemptSales As Decimal
    Public Property ZeroRatedSales As Decimal
    Public Property ExemptionRef As String
    Public Property Status As SaleStatus
    Public Property VoidedBy As Integer?
    Public Property VoidedByName As String
    Public Property VoidReason As String
    Public Property ItemCount As Integer
    ''' <summary>Refunded so far through customer returns.</summary>
    Public Property RefundTotal As Decimal
    Public Property Items As List(Of SaleItem) = New List(Of SaleItem)

    Public ReadOnly Property IsVoided As Boolean
        Get
            Return Status = SaleStatus.Voided
        End Get
    End Property

    ''' <summary>"Completed", "Voided", or "Returned" / "Partly returned" (StatusBadge colors).</summary>
    Public ReadOnly Property StatusText As String
        Get
            If IsVoided Then Return "Voided"
            If RefundTotal > 0D Then Return If(RefundTotal >= Total, "Returned", "Partly returned")
            Return "Completed"
        End Get
    End Property

    Public ReadOnly Property PaymentText As String
        Get
            Return PaymentMethodName(PaymentMethod)
        End Get
    End Property

    ''' <summary>VAT taken out of an exempt / zero-rated sale (subtotal − discounts − total).</summary>
    Public ReadOnly Property VatRemoved As Decimal
        Get
            Return Math.Max(0D, Subtotal - DiscountTotal - Total)
        End Get
    End Property

    Public ReadOnly Property VatTypeText As String
        Get
            Return VatTypeName(VatType)
        End Get
    End Property

    Public Shared Function VatTypeName(t As SaleVatType) As String
        Select Case t
            Case SaleVatType.VatExempt : Return "VAT-exempt"
            Case SaleVatType.ZeroRated : Return "Zero-rated"
            Case Else : Return "Regular"
        End Select
    End Function

    Public ReadOnly Property HasReturns As Boolean
        Get
            Return RefundTotal > 0D OrElse Items.Any(Function(i) i.QtyReturned > 0D)
        End Get
    End Property

    Public Shared Function PaymentMethodName(m As PaymentMethod) As String
        Return m.ToString()
    End Function
End Class

''' <summary>Filters for Sales history.</summary>
Public NotInheritable Class SaleFilter
    ''' <summary>Invoice no., customer, payment reference (contains).</summary>
    Public Property Search As String
    Public Property FromDate As DateTime?
    Public Property ToDate As DateTime?
    Public Property CashierId As Integer?
    Public Property Status As SaleStatus?
End Class

''' <summary>One line of a customer return.</summary>
Public NotInheritable Class ReturnLineRequest
    Public Property SaleItemId As Integer
    Public Property Qty As Decimal
    ''' <summary>True: back on the shelf (RETURN movement). False: defective, recorded as damaged stock.</summary>
    Public Property Restock As Boolean = True
End Class

''' <summary>The outcome of a processed return.</summary>
Public NotInheritable Class ReturnResult
    Public Property ReturnId As Integer
    Public Property ReturnNo As String = ""
    Public Property InvoiceNo As String = ""
    Public Property RefundAmount As Decimal
    Public Property RestockedLines As Integer
    Public Property DamagedLines As Integer
End Class

''' <summary>A row of sale_returns, for the Returns page.</summary>
Public Class SaleReturnRow
    Public Property ReturnId As Integer
    Public Property ReturnNo As String = ""
    Public Property SaleId As Integer
    Public Property InvoiceNo As String = ""
    Public Property ProcessedByName As String = ""
    Public Property Reason As String
    Public Property RefundAmount As Decimal
    Public Property CreatedAt As DateTime
    Public Property ItemsText As String = ""
End Class

''' <summary>Everything the POS dashboard shows (Plan.md 7.1, POS row).</summary>
Public Class PosDashboardData
    Public Property MySalesToday As Decimal
    Public Property MySalesYesterday As Decimal
    Public Property MyTransactionsToday As Integer
    Public Property MyTransactionsYesterday As Integer
    Public Property ReturnsToday As Integer
    Public Property ReturnsYesterday As Integer
    Public Property RefundsToday As Decimal
    Public Property SalesLast7Days As List(Of Decimal) = New List(Of Decimal)

    Public ReadOnly Property AverageSaleToday As Decimal
        Get
            Return If(MyTransactionsToday = 0, 0D, Math.Round(MySalesToday / MyTransactionsToday, 2))
        End Get
    End Property

    Public ReadOnly Property AverageSaleYesterday As Decimal
        Get
            Return If(MyTransactionsYesterday = 0, 0D, Math.Round(MySalesYesterday / MyTransactionsYesterday, 2))
        End Get
    End Property

    Public Property HourLabels As List(Of String) = New List(Of String)
    Public Property HourValues As List(Of Decimal) = New List(Of Decimal)
    Public Property PaymentNames As List(Of String) = New List(Of String)
    Public Property PaymentValues As List(Of Decimal) = New List(Of Decimal)
    Public Property LastSales As List(Of Sale) = New List(Of Sale)
    Public Property TopProducts As List(Of TopProductRow) = New List(Of TopProductRow)
    Public Property LoadedAt As DateTime
End Class

Public NotInheritable Class TopProductRow
    Public Property ProductId As Integer
    Public Property Name As String = ""
    Public Property Unit As String = ""
    Public Property Qty As Decimal
    Public Property Amount As Decimal
End Class

''' <summary>One cashier's figures for one day (end-of-day X/Z-style reading).</summary>
Public Class CashierDaySummary
    Public Property CashierId As Integer
    Public Property CashierName As String = ""
    Public Property Transactions As Integer
    Public Property GrossSales As Decimal
    Public Property Discounts As Decimal
    ''' <summary>Completed sales total (after discounts).</summary>
    Public Property SalesTotal As Decimal
    Public Property VatableSales As Decimal
    Public Property VatAmount As Decimal
    Public Property VatExemptSales As Decimal
    Public Property ZeroRatedSales As Decimal
    Public Property VoidCount As Integer
    Public Property VoidAmount As Decimal
    Public Property ReturnCount As Integer
    Public Property RefundAmount As Decimal
    Public Property CashSales As Decimal
    Public Property GCashSales As Decimal
    Public Property MayaSales As Decimal
    Public Property CardSales As Decimal
    Public Property FirstInvoice As String
    Public Property LastInvoice As String

    Public ReadOnly Property NetSales As Decimal
        Get
            Return SalesTotal - RefundAmount
        End Get
    End Property

    ''' <summary>Cash that should be in the drawer: cash sales minus refunds (refunds are paid in cash).</summary>
    Public ReadOnly Property ExpectedCash As Decimal
        Get
            Return CashSales - RefundAmount
        End Get
    End Property
End Class

''' <summary>End-of-day summary: one row per cashier plus the store total.</summary>
Public Class EndOfDaySummary
    Public Property Day As DateTime
    Public Property Cashiers As List(Of CashierDaySummary) = New List(Of CashierDaySummary)
    Public Property Total As CashierDaySummary = New CashierDaySummary With {.CashierName = "All cashiers"}
    Public Property GeneratedAt As DateTime
End Class
