Option Strict On
Option Explicit On

Imports System.Globalization
Imports MySqlConnector

''' <summary>
''' Procurement business rules (Plan.md 8.4 and section 5, links 4–7):
''' <list type="bullet">
''' <item>Suppliers: add, edit, deactivate (never deleted), purchase history and price history.</item>
''' <item>Purchase requests: Draft → Pending → Approved / Rejected (Admin) → Converted.</item>
''' <item>Purchase orders: from an approved PR (one PO per preferred supplier) or created directly;
''' Draft → ForApproval → Approved (Admin) → PartiallyReceived → Received; Cancelled before anything is received.</item>
''' <item>Receiving (GR): good units go into stock through <see cref="StockService"/> (RECEIVE), damaged-on-arrival units
''' become damaged_stock rows (source Delivery), the product cost becomes the latest delivered cost, over-receiving is refused.</item>
''' <item>Supplier returns (SRET): damaged units leave damaged_qty and the damage record closes as ReturnedToSupplier.</item>
''' </list>
''' Every write runs in one transaction together with its audit_logs row.
''' </summary>
Public Class ProcurementService

    Private Const MaxRemarks As Integer = 255
    Private Const MaxMoney As Decimal = 9999999999.99D        ' DECIMAL(12,2)
    Private Const MaxQty As Decimal = 999999999.999D          ' DECIMAL(12,3)

    Private ReadOnly _suppliers As New SupplierRepository()
    Private ReadOnly _requests As New PurchaseRequestRepository()
    Private ReadOnly _orders As New PurchaseOrderRepository()
    Private ReadOnly _receipts As New GoodsReceiptRepository()
    Private ReadOnly _supplierReturns As New SupplierReturnRepository()
    Private ReadOnly _products As New ProductRepository()
    Private ReadOnly _damaged As New DamagedStockRepository()

#Region "Permissions and helpers"

    ''' <summary>Procurement Officer and Admin may change Procurement records.</summary>
    Private Shared Sub RequireEdit()
        If Not Session.CanEdit(AppModule.Procurement) Then
            Throw New UnauthorizedAccessException("Your role cannot change Procurement records.")
        End If
    End Sub

    Private Shared Sub RequireAdmin(what As String)
        If Not Session.IsAdmin Then Throw New UnauthorizedAccessException("Only an Admin can " & what & ".")
    End Sub

    ''' <summary>Raises <see cref="ApprovalNotifier"/> (the pending-approvals badge) after a committed write and returns its result.</summary>
    Private Shared Function NotifyApprovals(Of T)(result As T) As T
        ApprovalNotifier.Raise()
        Return result
    End Function

    Private Shared Sub Audit(action As String, details As String, tx As MySqlTransaction)
        AuditLogger.Log(AppModule.Procurement, action, details, tx)
    End Sub

    Private Shared Function Clip(text As String, maxLength As Integer) As String
        Dim t = NullIfBlank(text)
        If t IsNot Nothing AndAlso t.Length > maxLength Then t = t.Substring(0, maxLength)
        Return t
    End Function

    Private Shared Function QtyText(qty As Decimal, unit As String) As String
        Return UiHelpers.FormatQty(qty) & " " & unit
    End Function

    ''' <summary>Units counted in whole pieces (pc, bag, box, sheet, gal) cannot take fractions.</summary>
    Private Shared Sub RequireWholeNumber(qty As Decimal, p As Product, what As String)
        If qty <> Math.Truncate(qty) AndAlso Not AllowsDecimalQty(p.Unit) Then
            Throw New BusinessRuleException(p.Name & " is " & what & " per " & p.Unit & ": use a whole number.")
        End If
    End Sub

    Private Function RequireActiveProduct(cn As MySqlConnection, tx As MySqlTransaction, productId As Integer) As Product
        Dim p = _products.GetById(cn, tx, productId)
        If p Is Nothing Then Throw New BusinessRuleException("Product #" & productId & " no longer exists.")
        If Not p.IsActive Then Throw New BusinessRuleException("""" & p.Name & """ is inactive. Activate it in Inventory first.")
        Return p
    End Function

#End Region

#Region "Lookups"

    Public Function GetProductPicker() As List(Of Product)
        Return _products.GetActiveForPicker()
    End Function

    Public Function GetSupplierLookups(Optional alsoId As Integer? = Nothing) As List(Of LookupItem)
        Return _suppliers.GetLookups(alsoId)
    End Function

#End Region

#Region "Suppliers"

    ''' <summary>Suppliers with purchase totals. <paramref name="active"/> Nothing = all.</summary>
    Public Function GetSuppliers(active As Boolean?, search As String) As List(Of Supplier)
        Return _suppliers.GetList(active, search)
    End Function

    Public Function GetSupplier(supplierId As Integer) As Supplier
        Return _suppliers.GetById(supplierId)
    End Function

    ''' <summary>Every PO of the supplier, newest first (supplier history).</summary>
    Public Function GetSupplierOrders(supplierId As Integer) As List(Of PurchaseOrder)
        Return _orders.GetList(Nothing, supplierId, Nothing)
    End Function

    ''' <summary>Adds (SupplierId = 0) or edits a supplier. Returns its id.</summary>
    Public Function SaveSupplier(s As Supplier) As Integer
        RequireEdit()
        If s Is Nothing Then Throw New ArgumentNullException(NameOf(s))
        s.Name = If(s.Name, "").Trim()
        s.ContactPerson = NullIfBlank(s.ContactPerson)
        s.Phone = NullIfBlank(s.Phone)
        s.Email = NullIfBlank(s.Email)
        s.Address = NullIfBlank(s.Address)
        s.Terms = NullIfBlank(s.Terms)
        If s.Name.Length = 0 Then Throw New BusinessRuleException("Enter the supplier name.")
        If s.Name.Length > 150 Then Throw New BusinessRuleException("The supplier name can be at most 150 characters.")
        If s.ContactPerson IsNot Nothing AndAlso s.ContactPerson.Length > 100 Then Throw New BusinessRuleException("The contact person can be at most 100 characters.")
        If s.Phone IsNot Nothing AndAlso s.Phone.Length > 30 Then Throw New BusinessRuleException("The phone number can be at most 30 characters.")
        If s.Email IsNot Nothing Then
            If s.Email.Length > 100 Then Throw New BusinessRuleException("The e-mail can be at most 100 characters.")
            Dim at = s.Email.IndexOf("@"c)
            If at <= 0 OrElse at = s.Email.Length - 1 OrElse s.Email.Contains(" ") Then Throw New BusinessRuleException("Enter a valid e-mail address, e.g. orders@supplier.com.")
        End If
        If s.Address IsNot Nothing AndAlso s.Address.Length > 255 Then Throw New BusinessRuleException("The address can be at most 255 characters.")
        If s.Terms IsNot Nothing AndAlso s.Terms.Length > 50 Then Throw New BusinessRuleException("The terms can be at most 50 characters.")

        Return Db.RunInTransaction(
            Function(cn, tx)
                If _suppliers.NameExists(cn, tx, s.Name, s.SupplierId) Then
                    Throw New BusinessRuleException("A supplier named """ & s.Name & """ already exists.")
                End If
                If s.SupplierId = 0 Then
                    Dim newId = _suppliers.Insert(cn, tx, s)
                    Audit("Add Supplier", "Supplier #" & newId & ": " & s.Name & If(s.Terms Is Nothing, "", ", terms " & s.Terms), tx)
                    Return newId
                End If
                Dim before = _suppliers.GetById(cn, tx, s.SupplierId)
                If before Is Nothing Then Throw New BusinessRuleException("This supplier no longer exists.")
                _suppliers.Update(cn, tx, s)
                Dim changes As New List(Of String)
                If Not String.Equals(before.Name, s.Name, StringComparison.Ordinal) Then changes.Add("name was """ & before.Name & """")
                If Not String.Equals(before.Terms, s.Terms, StringComparison.Ordinal) Then changes.Add("terms " & If(before.Terms, "-") & " -> " & If(s.Terms, "-"))
                If Not String.Equals(before.Phone, s.Phone, StringComparison.Ordinal) Then changes.Add("phone changed")
                If Not String.Equals(before.Email, s.Email, StringComparison.Ordinal) Then changes.Add("e-mail changed")
                If Not String.Equals(before.Address, s.Address, StringComparison.Ordinal) Then changes.Add("address changed")
                If Not String.Equals(before.ContactPerson, s.ContactPerson, StringComparison.Ordinal) Then changes.Add("contact changed")
                Audit("Edit Supplier", "Supplier #" & s.SupplierId & ": " & s.Name & If(changes.Count = 0, "", "; " & String.Join("; ", changes)), tx)
                Return s.SupplierId
            End Function)
    End Function

    ''' <summary>Suppliers are deactivated, never deleted. One with open POs cannot be deactivated.</summary>
    Public Sub SetSupplierActive(supplierId As Integer, active As Boolean)
        RequireEdit()
        Db.RunInTransaction(
            Sub(cn, tx)
                Dim s = _suppliers.GetById(cn, tx, supplierId)
                If s Is Nothing Then Throw New BusinessRuleException("This supplier no longer exists.")
                If s.IsActive = active Then Return
                If Not active AndAlso s.OpenPoCount > 0 Then
                    Throw New BusinessRuleException("""" & s.Name & """ still has " & s.OpenPoCount & " open purchase order(s). " &
                                                    "Receive or cancel them first.")
                End If
                _suppliers.SetActive(cn, tx, supplierId, active)
                Dim preferred = If(active, 0, _suppliers.CountPreferredProducts(cn, tx, supplierId))
                Audit(If(active, "Activate Supplier", "Deactivate Supplier"), "Supplier #" & supplierId & ": " & s.Name &
                      If(preferred > 0, "; still preferred supplier of " & preferred & " product(s)", ""), tx)
            End Sub)
    End Sub

    ''' <summary>Last cost per product and supplier (price history page). <paramref name="supplierId"/> Nothing = all suppliers.</summary>
    Public Function GetPriceHistory(search As String, supplierId As Integer?) As List(Of PriceHistoryRow)
        Return _receipts.GetPriceHistory(search, supplierId)
    End Function

    ''' <summary>Every delivered cost of one product (optionally from one supplier), newest first.</summary>
    Public Function GetPriceEntries(productId As Integer, supplierId As Integer?) As List(Of PriceHistoryEntry)
        Return _receipts.GetPriceEntries(productId, supplierId)
    End Function

#End Region

#Region "Purchase requests"

    ''' <summary>PRs, open ones first. <paramref name="statuses"/> Nothing or empty = all.</summary>
    Public Function GetPurchaseRequests(statuses As IList(Of String), search As String) As List(Of PurchaseRequest)
        Return _requests.GetList(statuses, search)
    End Function

    ''' <summary>One PR with its lines, or Nothing.</summary>
    Public Function GetPurchaseRequest(prId As Integer) As PurchaseRequest
        Return _requests.GetById(prId)
    End Function

    ''' <summary>
    ''' Creates (<paramref name="prId"/> = 0) or edits a Manual purchase request. <paramref name="submit"/> = False keeps it a
    ''' Draft; True makes it Pending (waiting for Admin approval). Only Drafts can be edited. Returns the saved PR.
    ''' </summary>
    Public Function SavePurchaseRequest(prId As Integer, remarks As String, lines As IEnumerable(Of PrLineRequest), submit As Boolean) As PurchaseRequest
        RequireEdit()
        Dim why = NullIfBlank(remarks)
        If why IsNot Nothing AndAlso why.Length > MaxRemarks Then Throw New BusinessRuleException("The remarks can be at most " & MaxRemarks & " characters.")
        Dim clean = If(lines, Enumerable.Empty(Of PrLineRequest)()).Where(Function(l) l IsNot Nothing).ToList()
        If clean.Count = 0 Then Throw New BusinessRuleException("Add at least one product to the request.")
        If clean.GroupBy(Function(l) l.ProductId).Any(Function(g) g.Count() > 1) Then
            Throw New BusinessRuleException("A product is listed twice. Put the whole quantity on one line.")
        End If
        For Each l In clean
            If l.Qty <= 0D Then Throw New BusinessRuleException("Every line needs a quantity above zero.")
            If l.Qty > MaxQty Then Throw New BusinessRuleException("A quantity is too large.")
        Next

        Return NotifyApprovals(Db.RunInTransaction(
            Function(cn, tx)
                Dim status = If(submit, ProcurementStatus.PrPending, ProcurementStatus.PrDraft)
                Dim prNo As String
                Dim isNew = prId = 0
                If isNew Then
                    prNo = NumberSeries.NextNumber(NumberSeries.PurchaseRequest, cn, tx)
                    prId = _requests.InsertHeader(cn, tx, prNo, Session.UserId, ProcurementStatus.SourceManual, status, why)
                Else
                    Dim existing = _requests.LockById(cn, tx, prId)
                    If existing Is Nothing Then Throw New BusinessRuleException("This purchase request no longer exists.")
                    If Not existing.IsDraft Then
                        Throw New BusinessRuleException(existing.PrNo & " is " & existing.StatusText.ToLowerInvariant() & ". Only drafts can be edited.")
                    End If
                    prNo = existing.PrNo
                    _requests.UpdateRemarks(cn, tx, prId, why)
                    _requests.DeleteItems(cn, tx, prId)
                    If submit Then _requests.SetStatus(cn, tx, prId, status)
                End If

                Dim parts As New List(Of String)
                For Each l In clean
                    Dim p = RequireActiveProduct(cn, tx, l.ProductId)
                    RequireWholeNumber(l.Qty, p, "requested")
                    Dim openPr = _requests.FindOpenPrNo(cn, tx, p.ProductId, prId)
                    If openPr IsNot Nothing Then
                        Throw New BusinessRuleException("""" & p.Name & """ is already on " & openPr & ". Remove it here or finish that request first.")
                    End If
                    _requests.InsertItem(cn, tx, prId, p.ProductId, l.Qty, p.StockQty)
                    parts.Add(QtyText(l.Qty, p.Unit) & " x product #" & p.ProductId)
                Next
                Audit(If(isNew, "Create PR", "Edit PR"), prNo & " (" & status & "): " & String.Join(", ", parts), tx)
                If submit Then Audit("Submit PR", prNo & " sent for Admin approval", tx)
                Return New PurchaseRequest With {.PrId = prId, .PrNo = prNo, .Status = status, .ItemCount = clean.Count}
            End Function))
    End Function

    ''' <summary>Draft → Pending.</summary>
    Public Sub SubmitPurchaseRequest(prId As Integer)
        RequireEdit()
        Db.RunInTransaction(
            Sub(cn, tx)
                Dim pr = RequirePr(cn, tx, prId, ProcurementStatus.PrDraft, "submitted")
                If pr.Items.Count = 0 Then Throw New BusinessRuleException(pr.PrNo & " has no lines. Add products first.")
                _requests.SetStatus(cn, tx, prId, ProcurementStatus.PrPending)
                Audit("Submit PR", pr.PrNo & " sent for Admin approval (" & pr.Items.Count & " item(s))", tx)
            End Sub)
        ApprovalNotifier.Raise()
    End Sub

    ''' <summary>
    ''' Admin: Pending → Approved. Procurement can then convert it to purchase orders. Optional <paramref name="remarks"/>
    ''' are added to the PR remarks ("Approved: …").
    ''' </summary>
    Public Sub ApprovePurchaseRequest(prId As Integer, Optional remarks As String = Nothing)
        RequireAdmin("approve purchase requests")
        Dim note = NullIfBlank(remarks)
        Db.RunInTransaction(
            Sub(cn, tx)
                Dim pr = RequirePr(cn, tx, prId, ProcurementStatus.PrPending, "approved")
                Dim newRemarks = If(note Is Nothing, pr.Remarks, Clip(If(pr.Remarks Is Nothing, "", pr.Remarks & " | ") & "Approved: " & note, MaxRemarks))
                _requests.SetDecision(cn, tx, prId, ProcurementStatus.PrApproved, Session.UserId, newRemarks)
                AuditLogger.Log(AppModule.Admin, "Approve PR", pr.PrNo & " (" & pr.SourceText & ", " & pr.Items.Count & " item(s), est. " &
                                UiHelpers.FormatPeso(pr.EstimatedTotal) & ")" & If(note Is Nothing, "", ": " & note), tx)
            End Sub)
        ApprovalNotifier.Raise()
    End Sub

    ''' <summary>Admin: Pending → Rejected. The reason is added to the remarks.</summary>
    Public Sub RejectPurchaseRequest(prId As Integer, reason As String)
        RequireAdmin("reject purchase requests")
        Dim why = NullIfBlank(reason)
        If why Is Nothing Then Throw New BusinessRuleException("Enter why the request is rejected.")
        Db.RunInTransaction(
            Sub(cn, tx)
                Dim pr = RequirePr(cn, tx, prId, ProcurementStatus.PrPending, "rejected")
                Dim remarks = If(pr.Remarks Is Nothing, "", pr.Remarks & " | ") & "Rejected: " & why
                _requests.SetDecision(cn, tx, prId, ProcurementStatus.PrRejected, Session.UserId, Clip(remarks, MaxRemarks))
                AuditLogger.Log(AppModule.Admin, "Reject PR", pr.PrNo & ": " & why, tx)
            End Sub)
        ApprovalNotifier.Raise()
    End Sub

    Private Function RequirePr(cn As MySqlConnection, tx As MySqlTransaction, prId As Integer, status As String, action As String) As PurchaseRequest
        Dim pr = _requests.LockById(cn, tx, prId)
        If pr Is Nothing Then Throw New BusinessRuleException("This purchase request no longer exists.")
        If pr.Status <> status Then
            Throw New BusinessRuleException(pr.PrNo & " is " & pr.StatusText.ToLowerInvariant() & "; only " &
                                            ProcurementStatus.DisplayText(status).ToLowerInvariant() & " requests can be " & action & ".")
        End If
        Return pr
    End Function

    ''' <summary>
    ''' What converting an approved PR would create: each line with its supplier (the product's preferred supplier when it is
    ''' active, else <paramref name="fallbackSupplierId"/>) and unit cost (the last cost from that supplier, else the product cost).
    ''' Changes nothing.
    ''' </summary>
    Public Function PreviewConversion(prId As Integer, fallbackSupplierId As Integer?) As List(Of ConvertPreviewLine)
        Return Db.RunInTransaction(
            Function(cn, tx)
                Dim pr = _requests.GetById(prId)
                If pr Is Nothing Then Throw New BusinessRuleException("This purchase request no longer exists.")
                Return BuildConversion(cn, tx, pr, fallbackSupplierId)
            End Function)
    End Function

    Private Function BuildConversion(cn As MySqlConnection, tx As MySqlTransaction, pr As PurchaseRequest,
                                     fallbackSupplierId As Integer?) As List(Of ConvertPreviewLine)
        Dim suppliers As New Dictionary(Of Integer, Supplier)
        Dim findSupplier = Function(id As Integer) As Supplier
                               If Not suppliers.ContainsKey(id) Then suppliers(id) = _suppliers.GetById(cn, tx, id)
                               Return suppliers(id)
                           End Function
        Dim fallback As Supplier = Nothing
        If fallbackSupplierId.HasValue AndAlso fallbackSupplierId.Value > 0 Then
            fallback = findSupplier(fallbackSupplierId.Value)
            If fallback Is Nothing OrElse Not fallback.IsActive Then Throw New BusinessRuleException("The chosen supplier is not active.")
        End If

        Dim result As New List(Of ConvertPreviewLine)
        For Each item In pr.Items
            Dim supplier As Supplier = Nothing
            If item.PreferredSupplierId.HasValue Then
                supplier = findSupplier(item.PreferredSupplierId.Value)
                If supplier IsNot Nothing AndAlso Not supplier.IsActive Then supplier = Nothing
            End If
            If supplier Is Nothing Then supplier = fallback
            Dim line As New ConvertPreviewLine With {
                .ProductId = item.ProductId, .ProductName = item.ProductName, .Unit = item.Unit, .Qty = item.QtyRequested,
                .UnitCost = item.CostPrice, .CostSource = "product cost"
            }
            If supplier IsNot Nothing Then
                line.SupplierId = supplier.SupplierId
                line.SupplierName = supplier.Name
                Dim last = _orders.GetLastCost(cn, tx, item.ProductId, supplier.SupplierId)
                If last.HasValue Then
                    line.UnitCost = last.Value
                    line.CostSource = "last cost from this supplier"
                End If
            End If
            result.Add(line)
        Next
        Return result
    End Function

    ''' <summary>
    ''' Converts an Approved PR into purchase orders, one per supplier (Plan.md section 5, link 5): each line goes to its
    ''' product's preferred supplier (or <paramref name="fallbackSupplierId"/> when it has none), at the last cost from that
    ''' supplier. The POs are Draft, or For approval when <paramref name="submit"/>; the PR becomes Converted.
    ''' </summary>
    Public Function ConvertToPurchaseOrders(prId As Integer, fallbackSupplierId As Integer?, expectedDate As DateTime?,
                                            submit As Boolean) As ConvertResult
        RequireEdit()
        If expectedDate.HasValue AndAlso expectedDate.Value.Date < DateTime.Today Then
            Throw New BusinessRuleException("The expected delivery date is in the past.")
        End If
        Return NotifyApprovals(Db.RunInTransaction(
            Function(cn, tx)
                Dim pr = RequirePr(cn, tx, prId, ProcurementStatus.PrApproved, "converted")
                If pr.Items.Count = 0 Then Throw New BusinessRuleException(pr.PrNo & " has no lines.")
                Dim lines = BuildConversion(cn, tx, pr, fallbackSupplierId)
                Dim missing = lines.Where(Function(l) Not l.SupplierId.HasValue).Select(Function(l) l.ProductName).ToList()
                If missing.Count > 0 Then
                    Throw New BusinessRuleException("These products have no active preferred supplier. Choose a supplier for them:" &
                                                    Environment.NewLine & "• " & String.Join(Environment.NewLine & "• ", missing))
                End If

                Dim status = If(submit, ProcurementStatus.PoForApproval, ProcurementStatus.PoDraft)
                Dim result As New ConvertResult With {.PrNo = pr.PrNo}
                For Each bySupplier In lines.GroupBy(Function(l) l.SupplierId.Value).OrderBy(Function(g) g.First().SupplierName)
                    Dim poNo = NumberSeries.NextNumber(NumberSeries.PurchaseOrder, cn, tx)
                    Dim newPoId = _orders.InsertHeader(cn, tx, poNo, pr.PrId, bySupplier.Key, status, expectedDate, Session.UserId)
                    For Each l In bySupplier
                        _orders.InsertItem(cn, tx, newPoId, l.ProductId, l.Qty, Math.Round(l.UnitCost, 2))
                    Next
                    Dim total = _orders.RecalculateTotal(cn, tx, newPoId)
                    result.Orders.Add(New ConvertedPo With {.PoId = newPoId, .PoNo = poNo, .SupplierName = bySupplier.First().SupplierName,
                                                            .ItemCount = bySupplier.Count(), .Total = total})
                    Audit("Create PO", poNo & " (" & status & ") from " & pr.PrNo & " for supplier #" & bySupplier.Key & ": " & bySupplier.Count() &
                          " item(s), " & UiHelpers.FormatPeso(total), tx)
                Next
                _requests.SetStatus(cn, tx, prId, ProcurementStatus.PrConverted)
                Audit("Convert PR", pr.PrNo & " -> " & String.Join(", ", result.Orders.Select(Function(o) o.PoNo)), tx)
                Return result
            End Function))
    End Function

#End Region

#Region "Purchase orders"

    ''' <summary>POs, open ones first. <paramref name="statuses"/> Nothing or empty = all.</summary>
    Public Function GetPurchaseOrders(statuses As IList(Of String), supplierId As Integer?, search As String) As List(Of PurchaseOrder)
        Return _orders.GetList(statuses, supplierId, search)
    End Function

    ''' <summary>One PO with its lines, or Nothing.</summary>
    Public Function GetPurchaseOrder(poId As Integer) As PurchaseOrder
        Return _orders.GetById(poId)
    End Function

    ''' <summary>Newest delivered cost per product from one supplier (defaults in the PO editor).</summary>
    Public Function GetLastCosts(supplierId As Integer) As Dictionary(Of Integer, Decimal)
        Return _orders.GetLastCosts(supplierId)
    End Function

    ''' <summary>
    ''' Creates a PO directly (<paramref name="poId"/> = 0) or edits a Draft PO. <paramref name="submit"/> = True sends it
    ''' for Admin approval (ForApproval). Returns the saved PO (id, number, status, total).
    ''' </summary>
    Public Function SavePurchaseOrder(poId As Integer, supplierId As Integer, expectedDate As DateTime?,
                                      lines As IEnumerable(Of PoLineRequest), submit As Boolean) As PurchaseOrder
        RequireEdit()
        If supplierId <= 0 Then Throw New BusinessRuleException("Choose the supplier.")
        If expectedDate.HasValue AndAlso expectedDate.Value.Date < DateTime.Today Then
            Throw New BusinessRuleException("The expected delivery date is in the past.")
        End If
        Dim clean = If(lines, Enumerable.Empty(Of PoLineRequest)()).Where(Function(l) l IsNot Nothing).ToList()
        If clean.Count = 0 Then Throw New BusinessRuleException("Add at least one product to the order.")
        If clean.GroupBy(Function(l) l.ProductId).Any(Function(g) g.Count() > 1) Then
            Throw New BusinessRuleException("A product is listed twice. Put the whole quantity on one line.")
        End If
        For Each l In clean
            If l.Qty <= 0D Then Throw New BusinessRuleException("Every line needs a quantity above zero.")
            If l.Qty > MaxQty Then Throw New BusinessRuleException("A quantity is too large.")
            If l.UnitCost < 0D Then Throw New BusinessRuleException("A unit cost cannot be negative.")
            If l.UnitCost > MaxMoney OrElse l.Qty * l.UnitCost > MaxMoney Then Throw New BusinessRuleException("A line amount is too large.")
        Next

        Return NotifyApprovals(Db.RunInTransaction(
            Function(cn, tx)
                Dim supplier = _suppliers.GetById(cn, tx, supplierId)
                If supplier Is Nothing Then Throw New BusinessRuleException("The supplier no longer exists.")
                If Not supplier.IsActive Then Throw New BusinessRuleException("""" & supplier.Name & """ is inactive. Activate the supplier or choose another.")

                Dim status = If(submit, ProcurementStatus.PoForApproval, ProcurementStatus.PoDraft)
                Dim isNew = poId = 0
                Dim poNo As String
                If isNew Then
                    poNo = NumberSeries.NextNumber(NumberSeries.PurchaseOrder, cn, tx)
                    poId = _orders.InsertHeader(cn, tx, poNo, Nothing, supplierId, status, expectedDate, Session.UserId)
                Else
                    Dim existing = _orders.LockById(cn, tx, poId)
                    If existing Is Nothing Then Throw New BusinessRuleException("This purchase order no longer exists.")
                    If Not existing.IsDraft Then
                        Throw New BusinessRuleException(existing.PoNo & " is " & existing.StatusText.ToLowerInvariant() & ". Only drafts can be edited.")
                    End If
                    poNo = existing.PoNo
                    _orders.UpdateHeader(cn, tx, poId, supplierId, expectedDate)
                    _orders.DeleteItems(cn, tx, poId)
                    If submit Then _orders.SetStatus(cn, tx, poId, status)
                End If

                Dim parts As New List(Of String)
                For Each l In clean
                    Dim p = RequireActiveProduct(cn, tx, l.ProductId)
                    RequireWholeNumber(l.Qty, p, "ordered")
                    _orders.InsertItem(cn, tx, poId, p.ProductId, l.Qty, Math.Round(l.UnitCost, 2))
                    parts.Add(QtyText(l.Qty, p.Unit) & " x product #" & p.ProductId & " @ " & UiHelpers.FormatPeso(l.UnitCost))
                Next
                Dim total = _orders.RecalculateTotal(cn, tx, poId)
                Audit(If(isNew, "Create PO", "Edit PO"), poNo & " (" & status & ") for supplier #" & supplierId & ", " &
                      UiHelpers.FormatPeso(total) & ": " & String.Join(", ", parts), tx)
                If submit Then Audit("Submit PO", poNo & " sent for Admin approval", tx)
                Return New PurchaseOrder With {.PoId = poId, .PoNo = poNo, .Status = status, .TotalAmount = total,
                                               .SupplierId = supplierId, .SupplierName = supplier.Name, .ItemCount = clean.Count}
            End Function))
    End Function

    ''' <summary>Draft → ForApproval.</summary>
    Public Sub SubmitPurchaseOrder(poId As Integer)
        RequireEdit()
        Db.RunInTransaction(
            Sub(cn, tx)
                Dim po = RequirePo(cn, tx, poId, {ProcurementStatus.PoDraft}, "submitted")
                If po.Items.Count = 0 Then Throw New BusinessRuleException(po.PoNo & " has no lines.")
                _orders.SetStatus(cn, tx, poId, ProcurementStatus.PoForApproval)
                Audit("Submit PO", po.PoNo & " sent for Admin approval (" & UiHelpers.FormatPeso(po.TotalAmount) & ")", tx)
            End Sub)
        ApprovalNotifier.Raise()
    End Sub

    ''' <summary>Admin: ForApproval → Approved, with optional remarks. The PO can then be printed and received.</summary>
    Public Sub ApprovePurchaseOrder(poId As Integer, Optional remarks As String = Nothing)
        RequireAdmin("approve purchase orders")
        Dim note = Clip(remarks, MaxRemarks)
        Db.RunInTransaction(
            Sub(cn, tx)
                Dim po = RequirePo(cn, tx, poId, {ProcurementStatus.PoForApproval}, "approved")
                _orders.SetApproved(cn, tx, poId, Session.UserId, note)
                AuditLogger.Log(AppModule.Admin, "Approve PO", po.PoNo & " for " & po.SupplierName & ", " & UiHelpers.FormatPeso(po.TotalAmount) &
                                If(note Is Nothing, "", ": " & note), tx)
            End Sub)
        ApprovalNotifier.Raise()
    End Sub

    ''' <summary>
    ''' Admin: rejects a PO waiting for approval. It goes back to Draft with "Returned: reason" in its remarks, so Procurement
    ''' can correct and resubmit it, or cancel it. Nothing else changes.
    ''' </summary>
    Public Sub RejectPurchaseOrder(poId As Integer, reason As String)
        RequireAdmin("reject purchase orders")
        Dim why = NullIfBlank(reason)
        If why Is Nothing Then Throw New BusinessRuleException("Enter why the purchase order is rejected.")
        Db.RunInTransaction(
            Sub(cn, tx)
                Dim po = RequirePo(cn, tx, poId, {ProcurementStatus.PoForApproval}, "rejected")
                _orders.ReturnToDraft(cn, tx, poId, Clip("Returned: " & why, MaxRemarks))
                AuditLogger.Log(AppModule.Admin, "Reject PO", po.PoNo & " for " & po.SupplierName & ", " & UiHelpers.FormatPeso(po.TotalAmount) &
                                " returned to Draft: " & why, tx)
            End Sub)
        ApprovalNotifier.Raise()
    End Sub

    ''' <summary>
    ''' Cancels a PO before anything is received: Draft and For approval by Procurement or Admin; an Approved PO
    ''' (it may already be with the supplier) only by an Admin. Stock is not touched.
    ''' </summary>
    Public Sub CancelPurchaseOrder(poId As Integer, reason As String)
        RequireEdit()
        Dim why = NullIfBlank(reason)
        If why Is Nothing Then Throw New BusinessRuleException("Enter why the purchase order is cancelled.")
        Db.RunInTransaction(
            Sub(cn, tx)
                Dim po = RequirePo(cn, tx, poId, {ProcurementStatus.PoDraft, ProcurementStatus.PoForApproval, ProcurementStatus.PoApproved}, "cancelled")
                If po.Items.Any(Function(i) i.QtyReceived > 0D OrElse i.QtyDamaged > 0D) Then
                    Throw New BusinessRuleException(po.PoNo & " already has deliveries, so it cannot be cancelled.")
                End If
                If po.Status = ProcurementStatus.PoApproved AndAlso Not Session.IsAdmin Then
                    Throw New UnauthorizedAccessException(po.PoNo & " is already approved. Only an Admin can cancel it.")
                End If
                _orders.SetStatus(cn, tx, poId, ProcurementStatus.PoCancelled)
                Audit("Cancel PO", po.PoNo & " (was " & po.StatusText & ", " & UiHelpers.FormatPeso(po.TotalAmount) & "): " & Clip(why, 200), tx)
            End Sub)
        ApprovalNotifier.Raise()
    End Sub

    ''' <summary>Audit row for a printed PO (approved or later only).</summary>
    Public Sub LogPrint(po As PurchaseOrder)
        If po Is Nothing Then Throw New ArgumentNullException(NameOf(po))
        If Not po.CanPrint Then Throw New BusinessRuleException(po.PoNo & " is " & po.StatusText.ToLowerInvariant() & ". Only approved POs can be printed.")
        AuditLogger.Log(AppModule.Procurement, "Print PO", po.PoNo & " for " & po.SupplierName)
    End Sub

    Private Function RequirePo(cn As MySqlConnection, tx As MySqlTransaction, poId As Integer, statuses As String(), action As String) As PurchaseOrder
        Dim po = _orders.LockById(cn, tx, poId)
        If po Is Nothing Then Throw New BusinessRuleException("This purchase order no longer exists.")
        If Not statuses.Contains(po.Status) Then
            Throw New BusinessRuleException(po.PoNo & " is " & po.StatusText.ToLowerInvariant() & ", so it cannot be " & action & ".")
        End If
        Return po
    End Function

#End Region

#Region "Receiving"

    ''' <summary>Approved and partially received POs (the Receiving picker).</summary>
    Public Function GetReceivablePurchaseOrders() As List(Of PurchaseOrder)
        Return _orders.GetReceivable()
    End Function

    ''' <summary>Goods receipts from <paramref name="fromDate"/> on, newest first.</summary>
    Public Function GetReceipts(fromDate As DateTime?, Optional poId As Integer? = Nothing) As List(Of GoodsReceipt)
        Return _receipts.GetList(fromDate, poId)
    End Function

    ''' <summary>
    ''' Posts a delivery against an approved PO (Plan.md section 5, link 6), in one transaction:
    ''' <list type="number">
    ''' <item>A goods receipt with the next GR number and the supplier's delivery receipt no.</item>
    ''' <item>Per line: good units raise purchase_order_items.qty_received and go into stock (StockService RECEIVE, +qty);
    ''' the product's cost_price becomes the line's unit cost (latest cost).</item>
    ''' <item>Damaged-on-arrival units do not enter stock: they become a damaged_stock row (source Delivery) and still count
    ''' as owed by the supplier (qty_received counts good units only).</item>
    ''' <item>The PO becomes PartiallyReceived, or Received when every line is complete.</item>
    ''' </list>
    ''' A line may not take more than is still to receive (good + damaged ≤ ordered − received).
    ''' </summary>
    Public Function ReceiveGoods(poId As Integer, supplierDrNo As String, remarks As String, damageReason As String,
                                 lines As IEnumerable(Of ReceiveLineRequest)) As ReceiveResult
        RequireEdit()
        Dim drNo = NullIfBlank(supplierDrNo)
        If drNo IsNot Nothing AndAlso drNo.Length > 50 Then Throw New BusinessRuleException("The supplier DR no. can be at most 50 characters.")
        Dim note = NullIfBlank(remarks)
        If note IsNot Nothing AndAlso note.Length > MaxRemarks Then Throw New BusinessRuleException("The remarks can be at most " & MaxRemarks & " characters.")
        Dim all = If(lines, Enumerable.Empty(Of ReceiveLineRequest)()).Where(Function(l) l IsNot Nothing).ToList()
        For Each l In all
            If l.QtyGood < 0D OrElse l.QtyDamaged < 0D Then Throw New BusinessRuleException("Received and damaged quantities cannot be negative.")
            If l.QtyGood > MaxQty OrElse l.QtyDamaged > MaxQty Then Throw New BusinessRuleException("A quantity is too large.")
            If l.UnitCost < 0D Then Throw New BusinessRuleException("A unit cost cannot be negative.")
            If l.UnitCost > MaxMoney Then Throw New BusinessRuleException("A unit cost is too large.")
        Next
        Dim posted = all.Where(Function(l) l.QtyGood + l.QtyDamaged > 0D).ToList()
        If posted.Count = 0 Then Throw New BusinessRuleException("Enter the quantity received on at least one line.")
        If posted.GroupBy(Function(l) l.PoItemId).Any(Function(g) g.Count() > 1) Then Throw New BusinessRuleException("A PO line is listed twice.")
        Dim why = If(Clip(damageReason, 200), "Damaged on arrival")

        Return Db.RunInTransaction(
            Function(cn, tx)
                Dim po = _orders.LockById(cn, tx, poId)
                If po Is Nothing Then Throw New BusinessRuleException("This purchase order no longer exists.")
                If Not po.CanReceive Then
                    Throw New BusinessRuleException(po.PoNo & " is " & po.StatusText.ToLowerInvariant() & ". Only approved purchase orders can be received.")
                End If
                Dim items = po.Items.ToDictionary(Function(i) i.PoItemId)

                ' Check every line before writing anything (over-receiving, whole units).
                Dim over As New List(Of String)
                For Each l In posted
                    Dim item As PurchaseOrderItem = Nothing
                    If Not items.TryGetValue(l.PoItemId, item) Then Throw New BusinessRuleException("A line does not belong to " & po.PoNo & ".")
                    Dim p = _products.GetById(cn, tx, item.ProductId)
                    RequireWholeNumber(l.QtyGood, p, "received")
                    RequireWholeNumber(l.QtyDamaged, p, "received")
                    If l.QtyGood + l.QtyDamaged > item.Remaining Then
                        over.Add(item.ProductName & ": " & QtyText(l.QtyGood + l.QtyDamaged, item.Unit) & " delivered, only " &
                                 QtyText(item.Remaining, item.Unit) & " still to receive (ordered " & UiHelpers.FormatQty(item.QtyOrdered) &
                                 ", received " & UiHelpers.FormatQty(item.QtyReceived) & ")")
                    End If
                Next
                If over.Count > 0 Then
                    Throw New BusinessRuleException("Over-receiving is not allowed. Nothing was posted:" & Environment.NewLine & "• " &
                                                    String.Join(Environment.NewLine & "• ", over))
                End If

                Dim result As New ReceiveResult With {.PoNo = po.PoNo}
                result.GrNo = NumberSeries.NextNumber(NumberSeries.GoodsReceipt, cn, tx)
                result.GrId = _receipts.InsertHeader(cn, tx, result.GrNo, poId, drNo, Session.UserId, note)
                Dim inventory As New InventoryService()
                Dim parts As New List(Of String)

                For Each l In posted
                    Dim item = items(l.PoItemId)
                    Dim cost = Math.Round(l.UnitCost, 2)
                    Dim grItemId = _receipts.InsertItem(cn, tx, result.GrId, item.PoItemId, item.ProductId, l.QtyGood, l.QtyDamaged, cost)

                    If l.QtyGood > 0D Then
                        _orders.AddReceived(cn, tx, item.PoItemId, l.QtyGood)
                        item.QtyReceived += l.QtyGood
                        StockService.Apply(cn, tx, item.ProductId, l.QtyGood, StockMovementType.Receive, "GoodsReceipt", result.GrId,
                                           result.GrNo & " / " & po.PoNo)
                        ' Latest cost: the product is locked by StockService now.
                        Dim p = _products.GetById(cn, tx, item.ProductId)
                        If p.CostPrice <> cost Then
                            _products.UpdateCostPrice(cn, tx, item.ProductId, cost)
                            result.CostChanges.Add(item.ProductName & ": " & UiHelpers.FormatPeso(p.CostPrice) & " -> " & UiHelpers.FormatPeso(cost))
                        End If
                        result.GoodValue += Math.Round(l.QtyGood * cost, 2)
                    End If

                    If l.QtyDamaged > 0D Then
                        inventory.ReportDamage(cn, tx, item.ProductId, l.QtyDamaged, DamageSource.Delivery,
                                               Clip(why & " (" & result.GrNo & ", " & po.PoNo & ")", MaxRemarks), grItemId)
                        result.DamagedLines += 1
                    End If
                    parts.Add(item.ProductName & " " & UiHelpers.FormatQty(l.QtyGood) & " good" &
                              If(l.QtyDamaged > 0D, " + " & UiHelpers.FormatQty(l.QtyDamaged) & " damaged", "") & " @ " & UiHelpers.FormatPeso(cost))
                Next
                result.LineCount = posted.Count

                Dim complete = items.Values.All(Function(i) i.QtyReceived >= i.QtyOrdered)
                result.PoStatus = If(complete, ProcurementStatus.PoReceived, ProcurementStatus.PoPartiallyReceived)
                _orders.SetStatus(cn, tx, poId, result.PoStatus)

                Audit("Receive Goods", result.GrNo & " for " & po.PoNo & If(drNo Is Nothing, "", " (DR " & drNo & ")") & ": " &
                      String.Join("; ", parts) & ". PO now " & ProcurementStatus.DisplayText(result.PoStatus) &
                      If(result.CostChanges.Count = 0, "", ". Cost updated: " & String.Join("; ", result.CostChanges)), tx)
                Return result
            End Function)
    End Function

#End Region

#Region "Supplier returns"

    ''' <summary>Supplier returns, newest first. <paramref name="fromDate"/> Nothing = all.</summary>
    Public Function GetSupplierReturns(search As String, fromDate As DateTime?, Optional supplierId As Integer? = Nothing) As List(Of SupplierReturnRow)
        Return _supplierReturns.GetList(search, fromDate, supplierId)
    End Function

    ''' <summary>Open damage records with the supplier that delivered them (damaged on arrival).</summary>
    Public Function GetReturnableDamage() As List(Of ReturnableDamage)
        Return _supplierReturns.GetReturnableDamage()
    End Function

    ''' <summary>
    ''' Returns a damage record's units to the supplier (Plan.md section 5, link 7). Returns the SRET number.
    ''' </summary>
    Public Function ReturnDamageToSupplier(damageId As Integer, supplierId As Integer, reason As String) As String
        RequireEdit()
        Return Db.RunInTransaction(Function(cn, tx) ReturnDamage(cn, tx, damageId, supplierId, reason, AppModule.Procurement))
    End Function

    ''' <summary>
    ''' The supplier return itself, inside the caller's transaction (Inventory's Damaged stock page uses it too):
    ''' a supplier_returns row with the next SRET number, the units leave damaged_qty (the SUPPLIER_RETURN of damaged
    ''' stock; sellable stock is not touched, the units never were in it) and the record closes as ReturnedToSupplier.
    ''' </summary>
    Friend Function ReturnDamage(cn As MySqlConnection, tx As MySqlTransaction, damageId As Integer, supplierId As Integer,
                                 reason As String, auditModule As AppModule) As String
        If supplierId <= 0 Then Throw New BusinessRuleException("Choose the supplier.")
        Dim d = _damaged.LockById(cn, tx, damageId)
        If d Is Nothing Then Throw New BusinessRuleException("This damage record no longer exists.")
        If Not d.IsOpen Then Throw New BusinessRuleException("Damage #" & damageId & " is already " & d.StatusText.ToLowerInvariant() & ".")
        Dim supplier = _suppliers.GetById(cn, tx, supplierId)
        If supplier Is Nothing Then Throw New BusinessRuleException("The supplier no longer exists.")

        Dim sretNo = NumberSeries.NextNumber(NumberSeries.SupplierReturn, cn, tx)
        _supplierReturns.Insert(cn, tx, sretNo, supplierId, damageId, d.ProductId, d.Qty, If(Clip(reason, MaxRemarks), d.Reason), Session.UserId)
        StockService.ApplyDamaged(cn, tx, d.ProductId, -d.Qty)
        _damaged.SetStatus(cn, tx, damageId, DamageStatus.ReturnedToSupplier)
        AuditLogger.Log(auditModule, "Supplier Return", sretNo & ": " & QtyText(d.Qty, d.Unit) & " x product #" & d.ProductId &
                        " to supplier #" & supplierId & " (" & supplier.Name & "), damage #" & damageId & " (" & d.SourceText & ")", tx)
        Return sretNo
    End Function

#End Region

End Class
