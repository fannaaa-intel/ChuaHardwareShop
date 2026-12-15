Option Strict On
Option Explicit On

Imports System.Globalization
Imports MySqlConnector

''' <summary>
''' POS business rules (Plan.md 8.2 and section 5, links 1–3 and 8): selling, voiding and customer returns.
'''
''' Every write runs in ONE transaction together with its audit_logs row, and stock only changes through
''' <see cref="StockService"/>: SALE −qty, VOID +qty, RETURN +qty. Defective returns become damaged stock
''' (<see cref="InventoryService.ReportDamage(MySqlConnection, MySqlTransaction, Integer, Decimal, DamageSource, String, Integer?)"/>,
''' which calls <see cref="StockService.ApplyDamaged"/>). Prices are always read live from products.
''' </summary>
Public Class SalesService

    Public Const MaxPinAttempts As Integer = 5
    Public Shared ReadOnly PinLockDuration As TimeSpan = TimeSpan.FromMinutes(1)
    Private Const MaxQty As Decimal = 999999999.999D
    Private Const MaxReason As Integer = 255
    Private Const SearchLimit As Integer = 12

    Private ReadOnly _sales As New SaleRepository()
    Private ReadOnly _inventory As New InventoryService()

    ' Wrong-PIN counter per signed-in user (in memory, like the login lockout).
    Private Shared ReadOnly PinLock As New Object()
    Private Shared ReadOnly PinFailures As New Dictionary(Of Integer, Tuple(Of Integer, DateTime))

#Region "Permissions and audit"

    Private Shared Sub RequirePos()
        If Not Session.HasAccess(AppModule.POS) Then Throw New UnauthorizedAccessException("Your role cannot use the POS.")
    End Sub

    Private Shared Sub Audit(action As String, details As String, tx As MySqlTransaction)
        AuditLogger.Log(AppModule.POS, action, details, tx)
    End Sub

#End Region

#Region "Look-ups"

    ''' <summary>Barcode scan or exact SKU: the active product, or Nothing.</summary>
    Public Function FindProductByCode(code As String) As Product
        RequirePos()
        Dim c = NullIfBlank(code)
        Return If(c Is Nothing, Nothing, _sales.FindByCode(c))
    End Function

    ''' <summary>Name / SKU / barcode search for the New sale drop-down.</summary>
    Public Function SearchProducts(text As String, Optional limit As Integer = SearchLimit) As List(Of Product)
        RequirePos()
        If String.IsNullOrWhiteSpace(text) Then Return New List(Of Product)()
        Return _sales.SearchProducts(text.Trim(), limit)
    End Function

    ''' <summary>Live price, stock and active flag of the products in the cart (checked again before payment).</summary>
    Public Function RefreshProducts(productIds As IEnumerable(Of Integer)) As List(Of Product)
        RequirePos()
        Return _sales.GetProductsByIds(If(productIds, Enumerable.Empty(Of Integer)()))
    End Function

    Public Function GetSale(saleId As Integer) As Sale
        RequirePos()
        Return _sales.GetSale(saleId)
    End Function

    ''' <summary>The sale with this invoice number (exact), or Nothing.</summary>
    Public Function FindSaleByInvoice(invoiceNo As String) As Sale
        RequirePos()
        Dim inv = NullIfBlank(invoiceNo)
        If inv Is Nothing Then Return Nothing
        Dim id = _sales.FindSaleId(inv.ToUpperInvariant())
        Return If(id.HasValue, _sales.GetSale(id.Value), Nothing)
    End Function

    Public Function GetSales(filter As SaleFilter) As List(Of Sale)
        RequirePos()
        Return _sales.GetList(filter)
    End Function

    Public Function GetCashierLookups() As List(Of LookupItem)
        RequirePos()
        Return _sales.GetCashierLookups()
    End Function

    Public Function GetReturns(fromDate As DateTime?) As List(Of SaleReturnRow)
        RequirePos()
        Return _sales.GetReturns(fromDate)
    End Function

#End Region

#Region "Validation shared with the New sale screen"

    ''' <summary>
    ''' Checks one cart line. Returns the problem in words the cashier can act on, or Nothing when it is fine.
    ''' Quantity must be above zero and whole except for kg / m; the discount is 0 … the line amount.
    ''' </summary>
    Public Shared Function CheckLine(line As CartLine) As String
        If line Is Nothing Then Return "Empty line."
        If line.Qty <= 0D Then Return """" & line.Name & """: the quantity must be more than zero."
        If line.Qty > MaxQty Then Return """" & line.Name & """: the quantity is too large."
        If Not line.AllowsDecimal AndAlso line.Qty <> Math.Truncate(line.Qty) Then
            Return """" & line.Name & """ is sold per " & line.Unit & ": enter a whole number."
        End If
        If line.Qty <> Math.Round(line.Qty, 3) Then Return """" & line.Name & """: use at most 3 decimals."
        If line.Discount < 0D Then Return """" & line.Name & """: the discount cannot be negative."
        If line.Discount <> Math.Round(line.Discount, 2) Then Return """" & line.Name & """: the discount has more than 2 decimals."
        If line.Discount > line.Gross Then
            Return """" & line.Name & """: the discount (" & UiHelpers.FormatPeso(line.Discount) & ") is more than the line amount (" &
                   UiHelpers.FormatPeso(line.Gross) & ")."
        End If
        Return Nothing
    End Function

    ''' <summary>Checks the payment against <paramref name="total"/>. Returns the problem, or Nothing.</summary>
    Public Shared Function CheckPayment(payment As PaymentInfo, total As Decimal) As String
        If payment Is Nothing Then Return "Choose how the customer pays."
        If payment.Method = PaymentMethod.Cash Then
            If payment.AmountPaid < total Then
                Return "The cash tendered (" & UiHelpers.FormatPeso(payment.AmountPaid) & ") is less than the total (" & UiHelpers.FormatPeso(total) & ")."
            End If
            If payment.AmountPaid > 9999999999.99D Then Return "The cash tendered is too large."
            If payment.AmountPaid <> Math.Round(payment.AmountPaid, 2) Then Return "The cash tendered can have at most 2 decimals (centavos)."
        Else
            Dim reference = NullIfBlank(payment.Reference)
            If reference Is Nothing Then Return "Enter the " & payment.Method.ToString() & " reference number."
            If reference.Length < 4 Then Return "The reference number looks too short."
            If reference.Length > 50 Then Return "The reference number can be at most 50 characters."
        End If
        If payment.CustomerName IsNot Nothing AndAlso payment.CustomerName.Trim().Length > 150 Then Return "The customer name can be at most 150 characters."
        If payment.CustomerAddress IsNot Nothing AndAlso payment.CustomerAddress.Trim().Length > 255 Then Return "The buyer's address can be at most 255 characters."
        Dim tin = NullIfBlank(payment.CustomerTin)
        If tin IsNot Nothing AndAlso Not IsValidTin(tin) Then Return "Enter the buyer's TIN as 9 to 14 digits, e.g. 123-456-789-00000."

        If payment.VatType <> SaleVatType.Regular Then
            Dim kind = If(payment.VatType = SaleVatType.ZeroRated, "zero-rated", "VAT-exempt")
            If Not AppSettings.VatRegistered Then Return "This store is not VAT-registered, so a sale cannot be " & kind & "."
            If NullIfBlank(payment.CustomerName) Is Nothing Then Return "A " & kind & " sale needs the buyer's registered name."
            If tin Is Nothing Then Return "A " & kind & " sale needs the buyer's TIN."
            Dim xref = NullIfBlank(payment.ExemptionRef)
            If xref Is Nothing Then Return "Enter the buyer's " & If(payment.VatType = SaleVatType.ZeroRated, "zero-rating", "VAT exemption") & " certificate number."
            If xref.Length > 50 Then Return "The certificate number can be at most 50 characters."
        End If
        Return Nothing
    End Function

    ''' <summary>A Philippine TIN: 9 digits, plus an optional 3–5 digit branch code (dashes and spaces allowed).</summary>
    Public Shared Function IsValidTin(tin As String) As Boolean
        Dim t = If(tin, "").Trim()
        If t.Length = 0 OrElse t.Length > 20 Then Return False
        If t.Any(Function(ch) Not (Char.IsDigit(ch) OrElse ch = "-"c OrElse ch = " "c)) Then Return False
        Dim digits = t.Count(Function(ch) Char.IsDigit(ch))
        Return digits >= 9 AndAlso digits <= 14
    End Function

#End Region

#Region "Complete sale"

    ''' <summary>
    ''' Saves the sale in one transaction (Plan.md section 5, link 1): INV number, sales + sale_items,
    ''' StockService SALE −qty per line, VAT split from settings (VAT-inclusive prices) and the audit row.
    ''' If any line lacks stock, or a price changed, or a product was deactivated, NOTHING is saved
    ''' and the message lists every problem line.
    ''' </summary>
    ''' <returns>The saved sale with its items, ready for the receipt.</returns>
    Public Function CompleteSale(lines As IList(Of CartLine), payment As PaymentInfo) As Sale
        RequirePos()
        Dim cart = If(lines, New List(Of CartLine)()).Where(Function(l) l IsNot Nothing).ToList()
        If cart.Count = 0 Then Throw New BusinessRuleException("The cart is empty.")
        For Each l In cart
            Dim problem = CheckLine(l)
            If problem IsNot Nothing Then Throw New BusinessRuleException(problem)
        Next

        If payment Is Nothing Then Throw New BusinessRuleException("Choose how the customer pays.")
        Dim totals = SaleTotals.Compute(cart, payment.VatType)
        If totals.Total <= 0D Then Throw New BusinessRuleException("The total must be more than zero.")
        Dim payProblem = CheckPayment(payment, totals.Total)
        If payProblem IsNot Nothing Then Throw New BusinessRuleException(payProblem)
        Dim lineTotals = totals.LineTotalsFor(cart)

        ' Non-cash payments are for the exact total; cash gives change.
        Dim pay As New PaymentInfo With {
            .Method = payment.Method,
            .AmountPaid = If(payment.Method = PaymentMethod.Cash, payment.AmountPaid, totals.Total),
            .Reference = If(payment.Method = PaymentMethod.Cash, Nothing, NullIfBlank(payment.Reference)),
            .CustomerName = NullIfBlank(payment.CustomerName),
            .CustomerTin = NullIfBlank(payment.CustomerTin),
            .CustomerAddress = NullIfBlank(payment.CustomerAddress),
            .VatType = totals.VatType,
            .ExemptionRef = If(totals.VatType = SaleVatType.Regular, Nothing, NullIfBlank(payment.ExemptionRef))
        }
        Dim change = pay.AmountPaid - totals.Total
        Dim cashierId = Session.UserId

        Return Db.RunInTransaction(
            Function(cn, tx)
                ' Prices and active flags are read live (link 8: POS always uses the current product data).
                Dim problems As New List(Of String)
                For Each l In cart
                    Dim p = _sales.GetProduct(cn, tx, l.ProductId)
                    If p Is Nothing OrElse Not p.IsActive Then
                        problems.Add("""" & l.Name & """ is no longer sold (inactive). Remove it from the cart.")
                    ElseIf p.SellingPrice <> l.UnitPrice Then
                        problems.Add("The price of """ & l.Name & """ changed from " & UiHelpers.FormatPeso(l.UnitPrice) & " to " &
                                     UiHelpers.FormatPeso(p.SellingPrice) & ".")
                    End If
                Next
                If problems.Count > 0 Then Throw New BusinessRuleException(Bullets("The sale was not saved:", problems))

                Dim invoiceNo = NumberSeries.NextNumber(NumberSeries.Invoice, cn, tx)
                Dim saleId = _sales.InsertSale(cn, tx, invoiceNo, cashierId, totals, pay, change)

                ' Lines in product order, so two tills never lock the same products in opposite order (no deadlock).
                Dim shortages As New List(Of String)
                For Each l In cart.OrderBy(Function(x) x.ProductId)
                    _sales.InsertItem(cn, tx, saleId, l, lineTotals(cart.IndexOf(l)))
                    Try
                        StockService.Apply(cn, tx, l.ProductId, -l.Qty, StockMovementType.Sale, "Sale", saleId, invoiceNo)
                    Catch ex As InsufficientStockException
                        ' Keep checking the other lines so the cashier sees every short item at once.
                        shortages.Add(ex.Message)
                    End Try
                Next
                If shortages.Count > 0 Then
                    Throw New InsufficientStockException(Bullets("The sale was not saved. Not enough stock:", shortages))
                End If

                Audit("Complete Sale", invoiceNo & " (sale #" & saleId & "): " & cart.Count & " line(s), total " & UiHelpers.FormatPeso(totals.Total) &
                      ", " & pay.Method.ToString() & If(pay.Reference Is Nothing, "", " ref " & pay.Reference) &
                      If(totals.DiscountTotal > 0D, ", discount " & UiHelpers.FormatPeso(totals.DiscountTotal), "") &
                      If(totals.VatType = SaleVatType.Regular, "",
                         ", " & Sale.VatTypeName(totals.VatType) & " (VAT " & UiHelpers.FormatPeso(totals.VatRemoved) & " removed, TIN " & pay.CustomerTin &
                         ", cert " & pay.ExemptionRef & ")"), tx)
                Return _sales.GetSale(cn, tx, saleId)
            End Function)
    End Function

#End Region

#Region "Void"

    ''' <summary>
    ''' Voids a completed sale (Plan.md section 5, link 2). Needs an Admin PIN. In one transaction every line goes
    ''' back to stock (StockService VOID +qty), the sale is marked Voided with the approving Admin and the reason,
    ''' and the audit row is written. A sale that already has returns cannot be voided (its stock was partly restored).
    ''' </summary>
    Public Function VoidSale(saleId As Integer, adminPin As String, reason As String) As Sale
        RequirePos()
        Dim why = CleanReason(reason, "Enter why the sale is voided.")
        Dim approver = VerifyAdminPin(adminPin, "void sale #" & saleId)

        Return Db.RunInTransaction(
            Function(cn, tx)
                Dim status = _sales.LockSaleStatus(cn, tx, saleId)
                If Not status.HasValue Then Throw New BusinessRuleException("This sale no longer exists.")
                Dim sale = _sales.GetSale(cn, tx, saleId)
                If status.Value = SaleStatus.Voided Then Throw New BusinessRuleException(sale.InvoiceNo & " is already voided.")
                Dim items = _sales.LockItems(cn, tx, saleId)
                If items.Any(Function(i) i.QtyReturned > 0D) Then
                    Throw New BusinessRuleException(sale.InvoiceNo & " has customer returns, so it cannot be voided. " &
                                                    "Return the remaining items instead.")
                End If

                For Each i In items.OrderBy(Function(x) x.ProductId)
                    StockService.Apply(cn, tx, i.ProductId, i.Qty, StockMovementType.Void, "Sale", saleId, "Void " & sale.InvoiceNo & ": " & why)
                Next
                _sales.MarkVoided(cn, tx, saleId, approver.UserId, why)
                Audit("Void Sale", sale.InvoiceNo & " (sale #" & saleId & ") voided, total " & UiHelpers.FormatPeso(sale.Total) &
                      ", approved by " & approver.FullName & " (Admin PIN): " & why, tx)
                Return _sales.GetSale(cn, tx, saleId)
            End Function)
    End Function

    ''' <summary>
    ''' Finds the active Admin whose PIN matches. After <see cref="MaxPinAttempts"/> wrong PINs the signed-in user
    ''' is locked out of PIN checks for <see cref="PinLockDuration"/>. Every failure is audited.
    ''' </summary>
    Private Function VerifyAdminPin(pin As String, what As String) As AdminPinCredential
        Dim userId = Session.UserId
        Dim left = PinLockRemaining(userId)
        If left > TimeSpan.Zero Then
            Throw New BusinessRuleException("Too many wrong PINs. Try again in " & CInt(Math.Ceiling(left.TotalSeconds)) & " seconds.")
        End If
        If String.IsNullOrWhiteSpace(pin) Then Throw New BusinessRuleException("Enter the Admin PIN.")

        Dim admins = _sales.GetAdminPins()
        If admins.Count = 0 Then
            Throw New BusinessRuleException("No Admin PIN is set yet. An Admin must set one in Admin > Users before sales can be voided.")
        End If
        Dim match = admins.FirstOrDefault(Function(a) PasswordHasher.Verify(pin.Trim(), a.PinHash))
        If match IsNot Nothing Then
            SyncLock PinLock
                PinFailures.Remove(userId)
            End SyncLock
            Return match
        End If

        Dim count As Integer
        Dim locked As Boolean
        SyncLock PinLock
            Dim prev As Tuple(Of Integer, DateTime) = Nothing
            count = If(PinFailures.TryGetValue(userId, prev), prev.Item1, 0) + 1
            locked = count >= MaxPinAttempts
            PinFailures(userId) = Tuple.Create(If(locked, 0, count), If(locked, DateTime.UtcNow.Add(PinLockDuration), DateTime.MinValue))
        End SyncLock
        AuditLogger.Log(AppModule.POS, "Admin PIN Failed", "Wrong Admin PIN to " & what & " (try " & count & " of " & MaxPinAttempts & ")")
        If locked Then
            Throw New BusinessRuleException("Wrong Admin PIN. Too many tries: PIN checks are locked for " & CInt(PinLockDuration.TotalSeconds) & " seconds.")
        End If
        Dim remaining = MaxPinAttempts - count
        Throw New BusinessRuleException("Wrong Admin PIN. " & remaining & If(remaining = 1, " try", " tries") & " left.")
    End Function

    Private Shared Function PinLockRemaining(userId As Integer) As TimeSpan
        SyncLock PinLock
            Dim info As Tuple(Of Integer, DateTime) = Nothing
            If Not PinFailures.TryGetValue(userId, info) Then Return TimeSpan.Zero
            Dim left = info.Item2 - DateTime.UtcNow
            Return If(left > TimeSpan.Zero, left, TimeSpan.Zero)
        End SyncLock
    End Function

#End Region

#Region "Returns"

    ''' <summary>
    ''' Customer return against one invoice (Plan.md section 5, link 3), in one transaction:
    ''' RET number, sale_returns + sale_return_items, qty_returned on each sale line, and per line either
    ''' StockService RETURN +qty (restock) or a damaged_stock record (source CustomerReturn, damaged_qty +qty).
    ''' Each line may return at most sold − already returned. The refund is the price actually paid.
    ''' </summary>
    Public Function ProcessReturn(saleId As Integer, lines As IEnumerable(Of ReturnLineRequest), reason As String) As ReturnResult
        RequirePos()
        Dim why = CleanReason(reason, "Enter the reason for the return.")
        Dim wanted = If(lines, Enumerable.Empty(Of ReturnLineRequest)()).Where(Function(l) l IsNot Nothing AndAlso l.Qty <> 0D).ToList()
        If wanted.Count = 0 Then Throw New BusinessRuleException("Enter the quantity to return for at least one item.")
        If wanted.Any(Function(l) l.Qty < 0D) Then Throw New BusinessRuleException("A return quantity cannot be negative.")
        If wanted.GroupBy(Function(l) l.SaleItemId).Any(Function(g) g.Count() > 1) Then
            Throw New BusinessRuleException("An item is listed twice. Enter one quantity per item.")
        End If

        Return Db.RunInTransaction(
            Function(cn, tx)
                Dim status = _sales.LockSaleStatus(cn, tx, saleId)
                If Not status.HasValue Then Throw New BusinessRuleException("This sale no longer exists.")
                Dim sale = _sales.GetSale(cn, tx, saleId)
                If status.Value = SaleStatus.Voided Then Throw New BusinessRuleException(sale.InvoiceNo & " was voided; there is nothing to return.")

                Dim items = _sales.LockItems(cn, tx, saleId).ToDictionary(Function(i) i.SaleItemId)
                Dim refund = 0D
                For Each l In wanted
                    Dim item As SaleItem = Nothing
                    If Not items.TryGetValue(l.SaleItemId, item) Then Throw New BusinessRuleException("An item does not belong to " & sale.InvoiceNo & ".")
                    If Not AllowsDecimalQty(item.Unit) AndAlso l.Qty <> Math.Truncate(l.Qty) Then
                        Throw New BusinessRuleException("""" & item.ProductName & """ is sold per " & item.Unit & ": return a whole number.")
                    End If
                    If l.Qty > item.QtyReturnable Then
                        Throw New BusinessRuleException("""" & item.ProductName & """: only " & UiHelpers.FormatQty(item.QtyReturnable) & " " & item.Unit &
                                                        " can still be returned (sold " & UiHelpers.FormatQty(item.Qty) & ", already returned " &
                                                        UiHelpers.FormatQty(item.QtyReturned) & ").")
                    End If
                    refund += item.RefundFor(l.Qty)
                Next

                Dim result As New ReturnResult With {.InvoiceNo = sale.InvoiceNo, .RefundAmount = refund}
                result.ReturnNo = NumberSeries.NextNumber(NumberSeries.SaleReturn, cn, tx)
                result.ReturnId = _sales.InsertReturn(cn, tx, result.ReturnNo, saleId, Session.UserId, why, refund)

                For Each l In wanted.OrderBy(Function(x) items(x.SaleItemId).ProductId)
                    Dim item = items(l.SaleItemId)
                    Dim returnItemId = _sales.InsertReturnItem(cn, tx, result.ReturnId, item.SaleItemId, item.ProductId, l.Qty, l.Restock)
                    _sales.AddReturnedQty(cn, tx, item.SaleItemId, l.Qty)
                    If l.Restock Then
                        StockService.Apply(cn, tx, item.ProductId, l.Qty, StockMovementType.Return, "SaleReturn", result.ReturnId,
                                           "Restocked: " & result.ReturnNo & " on " & sale.InvoiceNo)
                        result.RestockedLines += 1
                    Else
                        ' Defective: never goes back on the shelf. damaged_stock + damaged_qty (StockService.ApplyDamaged).
                        _inventory.ReportDamage(cn, tx, item.ProductId, l.Qty, DamageSource.CustomerReturn,
                                                result.ReturnNo & ": " & why, returnItemId)
                        result.DamagedLines += 1
                    End If
                Next

                Audit("Process Return", result.ReturnNo & " on " & sale.InvoiceNo & ": " &
                      String.Join(", ", wanted.Select(Function(l) UiHelpers.FormatQty(l.Qty) & " x product #" & items(l.SaleItemId).ProductId &
                                                                  If(l.Restock, "", " (damaged)"))) &
                      ", refund " & UiHelpers.FormatPeso(refund) & " (" & why & ")", tx)
                Return result
            End Function)
    End Function

#End Region

#Region "End of day"

    ''' <summary>
    ''' End-of-day (X/Z-style) reading for <paramref name="day"/>: one row per cashier and the store total.
    ''' A Cashier only sees their own figures; an Admin sees everybody (or one cashier).
    ''' </summary>
    Public Function GetEndOfDay(day As DateTime, cashierId As Integer?) As EndOfDaySummary
        RequirePos()
        If Not Session.IsAdmin Then cashierId = Session.UserId
        Dim summary As New EndOfDaySummary With {.Day = day.Date, .GeneratedAt = DateTime.Now}
        Dim byId As New Dictionary(Of Integer, CashierDaySummary)

        For Each r As DataRow In _sales.GetDaySales(day, cashierId).Rows
            Dim c As New CashierDaySummary With {
                .CashierId = r.Int("cashier_id"), .CashierName = r.Text("cashier_name"),
                .Transactions = r.Int("transactions"), .GrossSales = r.Dec("gross"), .Discounts = r.Dec("discounts"),
                .SalesTotal = r.Dec("sales_total"), .VatableSales = r.Dec("vatable"), .VatAmount = r.Dec("vat"),
                .VatExemptSales = r.Dec("vat_exempt"), .ZeroRatedSales = r.Dec("zero_rated"),
                .VoidCount = r.Int("void_count"), .VoidAmount = r.Dec("void_amount"),
                .CashSales = r.Dec("cash"), .GCashSales = r.Dec("gcash"), .MayaSales = r.Dec("maya"), .CardSales = r.Dec("card"),
                .FirstInvoice = r.Str("first_invoice"), .LastInvoice = r.Str("last_invoice")
            }
            byId(c.CashierId) = c
        Next
        For Each r As DataRow In _sales.GetDayReturns(day, cashierId).Rows
            Dim id = r.Int("cashier_id")
            Dim c As CashierDaySummary = Nothing
            If Not byId.TryGetValue(id, c) Then
                c = New CashierDaySummary With {.CashierId = id, .CashierName = r.Text("cashier_name")}
                byId(id) = c
            End If
            c.ReturnCount = r.Int("return_count")
            c.RefundAmount = r.Dec("refund_amount")
        Next

        summary.Cashiers = byId.Values.OrderBy(Function(c) c.CashierName, StringComparer.CurrentCultureIgnoreCase).ToList()
        Dim t = summary.Total
        For Each c In summary.Cashiers
            t.Transactions += c.Transactions
            t.GrossSales += c.GrossSales
            t.Discounts += c.Discounts
            t.SalesTotal += c.SalesTotal
            t.VatableSales += c.VatableSales
            t.VatAmount += c.VatAmount
            t.VatExemptSales += c.VatExemptSales
            t.ZeroRatedSales += c.ZeroRatedSales
            t.VoidCount += c.VoidCount
            t.VoidAmount += c.VoidAmount
            t.ReturnCount += c.ReturnCount
            t.RefundAmount += c.RefundAmount
            t.CashSales += c.CashSales
            t.GCashSales += c.GCashSales
            t.MayaSales += c.MayaSales
            t.CardSales += c.CardSales
        Next
        Dim invoices = summary.Cashiers.Where(Function(c) c.FirstInvoice IsNot Nothing).ToList()
        If invoices.Count > 0 Then
            t.FirstInvoice = invoices.Select(Function(c) c.FirstInvoice).OrderBy(Function(x) x, StringComparer.Ordinal).First()
            t.LastInvoice = invoices.Select(Function(c) c.LastInvoice).OrderByDescending(Function(x) x, StringComparer.Ordinal).First()
        End If
        If cashierId.HasValue AndAlso summary.Cashiers.Count = 1 Then t.CashierName = summary.Cashiers(0).CashierName

        Return summary
    End Function

    ''' <summary>Writes the "End of Day" audit row when the summary is printed.</summary>
    Public Sub LogEndOfDayPrinted(summary As EndOfDaySummary)
        If summary Is Nothing Then Return
        AuditLogger.Log(AppModule.POS, "End of Day",
                        "Printed for " & summary.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) & " (" & summary.Total.CashierName & "): " &
                        summary.Total.Transactions & " sale(s), net " & UiHelpers.FormatPeso(summary.Total.NetSales))
    End Sub

    ''' <summary>Writes the "Reprint Receipt" audit row.</summary>
    Public Sub LogReprint(sale As Sale)
        If sale Is Nothing Then Return
        AuditLogger.Log(AppModule.POS, "Reprint Receipt", sale.InvoiceNo & " (sale #" & sale.SaleId & ")")
    End Sub

#End Region

#Region "Helpers"

    Private Shared Function CleanReason(reason As String, emptyMessage As String) As String
        Dim why = NullIfBlank(reason)
        If why Is Nothing Then Throw New BusinessRuleException(emptyMessage)
        If why.Length > MaxReason - 30 Then Throw New BusinessRuleException("The reason can be at most " & (MaxReason - 30) & " characters.")
        Return why
    End Function

    Private Shared Function Bullets(title As String, items As IEnumerable(Of String)) As String
        Return title & Environment.NewLine & "• " & String.Join(Environment.NewLine & "• ", items)
    End Function

#End Region

End Class
