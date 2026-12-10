Option Strict On
Option Explicit On

Imports System.Globalization
Imports MySqlConnector

''' <summary>The outcome of "Create purchase request" on the Low stock page.</summary>
Public NotInheritable Class PurchaseRequestResult
    Public Property PrId As Integer
    Public Property PrNo As String = ""
    Public Property ItemCount As Integer
    ''' <summary>Products left out, with the reason: "Teflon Tape (already on PR-2026-0006)".</summary>
    Public Property Skipped As List(Of String) = New List(Of String)
End Class

''' <summary>
''' Inventory business rules (Plan.md 8.3): categories, products and variations, stock adjustments with
''' Admin approval, physical counts, damaged stock, the stock ledger and purchase requests from low stock.
'''
''' Every write runs in one transaction together with its audit_logs row. Stock itself only ever changes
''' through <see cref="StockService"/>.
''' </summary>
Public Class InventoryService

    Private Const MaxReason As Integer = 255
    Private Const MaxMoney As Decimal = 9999999999.99D        ' DECIMAL(12,2)
    Private Const MaxQty As Decimal = 999999999.999D          ' DECIMAL(12,3)

    Private ReadOnly _categories As New CategoryRepository()
    Private ReadOnly _products As New ProductRepository()
    Private ReadOnly _suppliers As New SupplierRepository()
    Private ReadOnly _movements As New StockMovementRepository()
    Private ReadOnly _adjustments As New StockAdjustmentRepository()
    Private ReadOnly _damaged As New DamagedStockRepository()
    Private ReadOnly _requests As New PurchaseRequestRepository()
    Private ReadOnly _images As New ProductImageRepository()

#Region "Permissions"

    ''' <summary>Inventory Clerk and Admin may change Inventory; the Procurement Officer only looks.</summary>
    Private Shared Sub RequireEdit()
        If Not Session.CanEdit(AppModule.Inventory) Then
            Throw New UnauthorizedAccessException("Your role can view Inventory but not change it.")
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
        AuditLogger.Log(AppModule.Inventory, action, details, tx)
    End Sub

#End Region

#Region "Categories"

    Public Function GetCategories(includeInactive As Boolean, Optional search As String = Nothing) As List(Of Category)
        Return _categories.GetAll(includeInactive, search)
    End Function

    Public Function GetCategoryLookups() As List(Of LookupItem)
        Return _categories.GetLookups()
    End Function

    ''' <summary>Adds (categoryId = 0) or renames a category. Returns its id.</summary>
    Public Function SaveCategory(categoryId As Integer, name As String) As Integer
        RequireEdit()
        Dim cleanName = If(name, "").Trim()
        If cleanName.Length = 0 Then Throw New BusinessRuleException("Enter the category name.")
        If cleanName.Length > 100 Then Throw New BusinessRuleException("The category name can be at most 100 characters.")

        Return Db.RunInTransaction(
            Function(cn, tx)
                If _categories.NameExists(cn, tx, cleanName, categoryId) Then
                    Throw New BusinessRuleException("A category named """ & cleanName & """ already exists.")
                End If
                If categoryId = 0 Then
                    Dim newId = _categories.Insert(cn, tx, cleanName)
                    Audit("Add Category", "Category #" & newId & ": " & cleanName, tx)
                    Return newId
                End If
                Dim existing = _categories.GetById(cn, tx, categoryId)
                If existing Is Nothing Then Throw New BusinessRuleException("This category no longer exists.")
                _categories.Rename(cn, tx, categoryId, cleanName)
                Audit("Edit Category", "Category #" & categoryId & ": " & existing.Name & " -> " & cleanName, tx)
                Return categoryId
            End Function)
    End Function

    ''' <summary>Categories are never deleted. One with active products cannot be deactivated.</summary>
    Public Sub SetCategoryActive(categoryId As Integer, active As Boolean)
        RequireEdit()
        Db.RunInTransaction(
            Sub(cn, tx)
                Dim c = _categories.GetById(cn, tx, categoryId)
                If c Is Nothing Then Throw New BusinessRuleException("This category no longer exists.")
                If c.IsActive = active Then Return
                If Not active AndAlso c.ProductCount > 0 Then
                    Throw New BusinessRuleException("""" & c.Name & """ still has " & c.ProductCount & " active product(s). " &
                                                    "Move them to another category or deactivate them first.")
                End If
                _categories.SetActive(cn, tx, categoryId, active)
                Audit(If(active, "Activate Category", "Deactivate Category"), "Category #" & categoryId & ": " & c.Name, tx)
            End Sub)
    End Sub

#End Region

#Region "Products"

    Public Function GetProducts(filter As ProductFilter) As List(Of Product)
        Return _products.GetList(filter)
    End Function

    Public Function GetProduct(productId As Integer) As Product
        Return _products.GetById(productId)
    End Function

    ''' <summary>Active products for pickers (adjustments, damage reports, ledger).</summary>
    Public Function GetProductPicker() As List(Of Product)
        Return _products.GetActiveForPicker()
    End Function

    Public Function GetSupplierLookups() As List(Of LookupItem)
        Return _suppliers.GetLookups()
    End Function

    ''' <summary>
    ''' Data for the product dialog. <paramref name="productId"/> Nothing = a new product; with
    ''' <paramref name="parentId"/> the new product is a variation pre-filled from its parent.
    ''' </summary>
    Public Function GetProductEditData(productId As Integer?, Optional parentId As Integer? = Nothing) As ProductEditData
        Dim data As New ProductEditData()
        If productId.HasValue Then
            data.Product = _products.GetById(productId.Value)
            If data.Product Is Nothing Then Throw New BusinessRuleException("This product no longer exists.")
            data.Variations = _products.GetVariations(productId.Value)
        Else
            Dim p As New Product With {.ReorderLevel = AppSettings.DefaultReorderLevel, .Unit = "pc"}
            If parentId.HasValue Then
                Dim parent = _products.GetById(parentId.Value)
                If parent Is Nothing Then Throw New BusinessRuleException("The main product no longer exists.")
                If parent.IsVariation Then Throw New BusinessRuleException("""" & parent.Name & """ is itself a variation. Add the new variation to its main product.")
                p.ParentProductId = parent.ProductId
                p.ParentName = parent.Name
                p.Name = parent.Name
                p.Sku = parent.Sku & "-"
                p.CategoryId = parent.CategoryId
                p.Unit = parent.Unit
                p.CostPrice = parent.CostPrice
                p.SellingPrice = parent.SellingPrice
                p.ReorderLevel = parent.ReorderLevel
                p.ReorderQty = parent.ReorderQty
                p.PreferredSupplierId = parent.PreferredSupplierId
            End If
            data.Product = p
        End If

        Dim cur = data.Product
        data.Categories = _categories.GetLookups(If(cur.CategoryId > 0, cur.CategoryId, CType(Nothing, Integer?)))
        data.Suppliers = _suppliers.GetLookups(cur.PreferredSupplierId)
        data.ParentCandidates = _products.GetParentCandidates(cur.ProductId, cur.ParentProductId)
        Return data
    End Function

    ''' <summary>
    ''' Adds or edits a product. A new product's <paramref name="openingStock"/> is posted through
    ''' <see cref="StockService"/> as an OPENING movement in the same transaction. Editing never changes stock.
    ''' Returns the product id.
    ''' </summary>
    Public Function SaveProduct(p As Product, openingStock As Decimal, Optional photo As PhotoChange = Nothing) As Integer
        RequireEdit()
        If photo Is Nothing Then photo = PhotoChange.Unchanged
        If photo.Action = PhotoAction.Replace AndAlso (photo.Bytes Is Nothing OrElse photo.Bytes.Length = 0) Then
            Throw New BusinessRuleException("The photo is empty. Choose it again.")
        End If
        If p Is Nothing Then Throw New ArgumentNullException(NameOf(p))
        Normalize(p)
        Validate(p)
        Dim isNew = p.ProductId = 0
        If openingStock < 0D Then Throw New BusinessRuleException("Opening stock cannot be negative.")
        If openingStock > MaxQty Then Throw New BusinessRuleException("Opening stock is too large.")
        If Not isNew Then openingStock = 0D

        Return Db.RunInTransaction(
            Function(cn, tx)
                If _products.SkuExists(cn, tx, p.Sku, p.ProductId) Then
                    Throw New BusinessRuleException("SKU """ & p.Sku & """ is already used by another product.")
                End If
                If p.Barcode IsNot Nothing AndAlso _products.BarcodeExists(cn, tx, p.Barcode, p.ProductId) Then
                    Throw New BusinessRuleException("Barcode """ & p.Barcode & """ is already used by another product.")
                End If
                If p.ParentProductId.HasValue Then CheckParent(cn, tx, p)

                If isNew Then
                    Dim newId = _products.Insert(cn, tx, p)
                    Dim photoNote = ApplyPhoto(cn, tx, newId, photo)
                    Audit("Add Product", "Product #" & newId & ": " & p.Name & " (" & p.Sku & "), " & p.Unit &
                          ", price " & UiHelpers.FormatPeso(p.SellingPrice) &
                          If(p.ParentProductId.HasValue, ", variation """ & p.VariantLabel & """ of product #" & p.ParentProductId.Value, "") &
                          photoNote, tx)
                    If openingStock > 0D Then
                        StockService.Apply(cn, tx, newId, openingStock, StockMovementType.Opening, Nothing, Nothing, "Opening balance")
                        Audit("Opening Stock", "Product #" & newId & ": " & UiHelpers.FormatQty(openingStock) & " " & p.Unit, tx)
                    End If
                    Return newId
                End If

                Dim before = _products.GetById(cn, tx, p.ProductId)
                If before Is Nothing Then Throw New BusinessRuleException("This product no longer exists.")
                If p.ParentProductId.HasValue AndAlso before.VariationCount > 0 Then
                    Throw New BusinessRuleException("""" & before.Name & """ has variations of its own, so it cannot become a variation.")
                End If
                _products.Update(cn, tx, p)
                Dim changeNote = ApplyPhoto(cn, tx, p.ProductId, photo)
                Audit("Edit Product", "Product #" & p.ProductId & ": " & p.Name & " (" & p.Sku & ")" & DescribeChanges(before, p) & changeNote, tx)
                Return p.ProductId
            End Function)
    End Function

    ''' <summary>Stores or deletes the photo inside the save's transaction; returns the audit note (", photo updated").</summary>
    Private Function ApplyPhoto(cn As MySqlConnection, tx As MySqlTransaction, productId As Integer, photo As PhotoChange) As String
        Select Case photo.Action
            Case PhotoAction.Replace
                _images.Save(cn, tx, productId, photo.Bytes)
                Return ", photo updated"
            Case PhotoAction.Remove
                Return If(_images.Delete(cn, tx, productId), ", photo removed", "")
            Case Else
                Return ""
        End Select
    End Function

    ''' <summary>Products are deactivated, never deleted: their sales and ledger rows keep pointing at them.</summary>
    Public Sub SetProductActive(productId As Integer, active As Boolean)
        RequireEdit()
        Db.RunInTransaction(
            Sub(cn, tx)
                Dim p = _products.GetById(cn, tx, productId)
                If p Is Nothing Then Throw New BusinessRuleException("This product no longer exists.")
                If p.IsActive = active Then Return
                If Not active AndAlso _products.CountActiveVariations(cn, tx, productId) > 0 Then
                    Throw New BusinessRuleException("""" & p.Name & """ has active variations. Deactivate them first.")
                End If
                _products.SetActive(cn, tx, productId, active)
                Audit(If(active, "Activate Product", "Deactivate Product"),
                      "Product #" & productId & ": " & p.Name & " (" & p.Sku & "), stock " & UiHelpers.FormatQty(p.StockQty) & " " & p.Unit, tx)
            End Sub)
    End Sub

    Private Sub CheckParent(cn As MySqlConnection, tx As MySqlTransaction, p As Product)
        Dim parentId = p.ParentProductId.Value
        If parentId = p.ProductId Then Throw New BusinessRuleException("A product cannot be a variation of itself.")
        Dim parent = _products.GetById(cn, tx, parentId)
        If parent Is Nothing Then Throw New BusinessRuleException("The main product no longer exists.")
        If parent.IsVariation Then
            Throw New BusinessRuleException("""" & parent.Name & """ is itself a variation. Pick its main product instead.")
        End If
    End Sub

    Private Shared Sub Normalize(p As Product)
        p.Name = If(p.Name, "").Trim()
        p.Sku = If(p.Sku, "").Trim().ToUpperInvariant()
        p.Barcode = NullIfBlank(p.Barcode)
        p.VariantLabel = NullIfBlank(p.VariantLabel)
        p.Unit = If(p.Unit, "").Trim().ToLowerInvariant()
        If Not p.ParentProductId.HasValue Then p.VariantLabel = Nothing
    End Sub

    Private Shared Sub Validate(p As Product)
        If p.Name.Length = 0 Then Throw New BusinessRuleException("Enter the product name.")
        If p.Name.Length > 150 Then Throw New BusinessRuleException("The product name can be at most 150 characters.")
        If p.Sku.Length = 0 Then Throw New BusinessRuleException("Enter the SKU.")
        If p.Sku.Length > 30 OrElse p.Sku.EndsWith("-", StringComparison.Ordinal) Then
            Throw New BusinessRuleException("The SKU must be 1–30 characters and cannot end with ""-"".")
        End If
        If p.Barcode IsNot Nothing AndAlso p.Barcode.Length > 50 Then Throw New BusinessRuleException("The barcode can be at most 50 characters.")
        If p.CategoryId <= 0 Then Throw New BusinessRuleException("Choose a category.")
        If Not Product.Units.Contains(p.Unit) Then Throw New BusinessRuleException("Choose a unit: " & String.Join(", ", Product.Units) & ".")
        If p.ParentProductId.HasValue AndAlso p.VariantLabel Is Nothing Then
            Throw New BusinessRuleException("Enter the variant label (for example ""1/2 in"" or ""4 x 8 ft"").")
        End If
        If p.VariantLabel IsNot Nothing AndAlso p.VariantLabel.Length > 50 Then Throw New BusinessRuleException("The variant label can be at most 50 characters.")
        If p.CostPrice < 0D OrElse p.SellingPrice < 0D Then Throw New BusinessRuleException("Prices cannot be negative.")
        If p.CostPrice > MaxMoney OrElse p.SellingPrice > MaxMoney Then Throw New BusinessRuleException("A price is too large.")
        If p.ReorderLevel < 0D OrElse p.ReorderQty < 0D Then Throw New BusinessRuleException("Reorder level and reorder quantity cannot be negative.")
        If p.ReorderLevel > MaxQty OrElse p.ReorderQty > MaxQty Then Throw New BusinessRuleException("A reorder figure is too large.")
    End Sub

    Private Shared Function DescribeChanges(before As Product, after As Product) As String
        Dim parts As New List(Of String)
        If before.SellingPrice <> after.SellingPrice Then parts.Add("price " & UiHelpers.FormatPeso(before.SellingPrice) & " -> " & UiHelpers.FormatPeso(after.SellingPrice))
        If before.CostPrice <> after.CostPrice Then parts.Add("cost " & UiHelpers.FormatPeso(before.CostPrice) & " -> " & UiHelpers.FormatPeso(after.CostPrice))
        If before.ReorderLevel <> after.ReorderLevel Then parts.Add("reorder level " & UiHelpers.FormatQty(before.ReorderLevel) & " -> " & UiHelpers.FormatQty(after.ReorderLevel))
        If before.ReorderQty <> after.ReorderQty Then parts.Add("reorder qty " & UiHelpers.FormatQty(before.ReorderQty) & " -> " & UiHelpers.FormatQty(after.ReorderQty))
        If Not String.Equals(before.Sku, after.Sku, StringComparison.Ordinal) Then parts.Add("SKU " & before.Sku & " -> " & after.Sku)
        If Not String.Equals(before.Name, after.Name, StringComparison.Ordinal) Then parts.Add("name was """ & before.Name & """")
        If before.CategoryId <> after.CategoryId Then parts.Add("category #" & before.CategoryId & " -> #" & after.CategoryId)
        If Not Nullable.Equals(before.ParentProductId, after.ParentProductId) Then
            parts.Add("variation of " & If(after.ParentProductId.HasValue, "#" & after.ParentProductId.Value, "none"))
        End If
        Return If(parts.Count = 0, "", "; " & String.Join("; ", parts))
    End Function

#End Region

#Region "Stock adjustments"

    ''' <summary>Adjustments, Pending first. <paramref name="status"/>: "Pending", "Approved", "Rejected" or Nothing for all.</summary>
    Public Function GetAdjustments(status As String, Optional search As String = Nothing) As List(Of StockAdjustment)
        Return _adjustments.GetList(status, search)
    End Function

    ''' <summary>
    ''' Saves a stock adjustment as Pending. Stock does not change until an Admin approves it
    ''' (<see cref="ApproveAdjustment"/>). Returns the adjustment id.
    ''' </summary>
    Public Function RequestAdjustment(productId As Integer, qtyChange As Decimal, reason As String) As Integer
        RequireEdit()
        If qtyChange = 0D Then Throw New BusinessRuleException("Enter a quantity other than zero.")
        If Math.Abs(qtyChange) > MaxQty Then Throw New BusinessRuleException("The quantity is too large.")
        Dim why = CleanReason(reason)

        Return NotifyApprovals(Db.RunInTransaction(
            Function(cn, tx)
                Dim p = RequireActiveProduct(cn, tx, productId)
                If p.StockQty + qtyChange < 0D AndAlso Not AppSettings.AllowNegativeStock Then
                    Throw New InsufficientStockException(p.ProductId, p.Name, p.StockQty, -qtyChange)
                End If
                Dim id = _adjustments.Insert(cn, tx, productId, qtyChange, why, Session.UserId)
                Audit("Request Adjustment", "Adjustment #" & id & ": " & UiHelpers.FormatQty(qtyChange) & " x product #" & productId &
                      " (" & why & ")", tx)
                Return id
            End Function))
    End Function

    ''' <summary>
    ''' Physical count: the difference between <paramref name="countedQty"/> and the system stock is saved as a
    ''' Pending adjustment. Returns the adjustment id, or 0 when the count matches the system (nothing to adjust).
    ''' </summary>
    Public Function RequestPhysicalCount(productId As Integer, countedQty As Decimal, note As String) As Integer
        RequireEdit()
        If countedQty < 0D Then Throw New BusinessRuleException("The counted quantity cannot be negative.")
        If countedQty > MaxQty Then Throw New BusinessRuleException("The counted quantity is too large.")

        Return NotifyApprovals(Db.RunInTransaction(
            Function(cn, tx)
                Dim p = RequireActiveProduct(cn, tx, productId)
                Dim diff = countedQty - p.StockQty
                If diff = 0D Then Return 0
                Dim why = "Physical count: counted " & UiHelpers.FormatQty(countedQty) & ", system " & UiHelpers.FormatQty(p.StockQty)
                Dim extra = NullIfBlank(note)
                If extra IsNot Nothing Then why &= " - " & extra
                If why.Length > MaxReason Then why = why.Substring(0, MaxReason)
                Dim id = _adjustments.Insert(cn, tx, productId, diff, why, Session.UserId)
                Audit("Request Adjustment", "Adjustment #" & id & ": " & UiHelpers.FormatQty(diff) & " x product #" & productId &
                      " (physical count)", tx)
                Return id
            End Function))
    End Function

    ''' <summary>
    ''' Admin approval: posts the adjustment through <see cref="StockService"/> (ADJUST_IN or ADJUST_OUT)
    ''' and marks it Approved, in one transaction. Fails, and changes nothing, if stock would go negative.
    ''' </summary>
    ''' <returns>The product's stock after the adjustment.</returns>
    Public Function ApproveAdjustment(adjustmentId As Integer, Optional remarks As String = Nothing) As Decimal
        RequireAdmin("approve stock adjustments")
        Dim note = CleanRemarks(remarks)
        Return NotifyApprovals(Db.RunInTransaction(
            Function(cn, tx)
                Dim a = RequirePendingAdjustment(cn, tx, adjustmentId)
                Dim type = If(a.QtyChange > 0D, StockMovementType.AdjustIn, StockMovementType.AdjustOut)
                Dim balance = StockService.Apply(cn, tx, a.ProductId, a.QtyChange, type, "StockAdjustment", adjustmentId, a.Reason)
                _adjustments.SetStatus(cn, tx, adjustmentId, StockAdjustment.StatusApproved, Session.UserId, note)
                AuditLogger.Log(AppModule.Admin, "Approve Adjustment",
                                "Adjustment #" & adjustmentId & ": " & UiHelpers.FormatQty(a.QtyChange) & " x product #" & a.ProductId &
                                ", stock now " & UiHelpers.FormatQty(balance) & If(note Is Nothing, "", " (" & note & ")"), tx)
                Return balance
            End Function))
    End Function

    ''' <summary>Admin rejection: stock does not change. <paramref name="note"/> is stored as the adjustment's remarks.</summary>
    Public Sub RejectAdjustment(adjustmentId As Integer, Optional note As String = Nothing)
        RequireAdmin("reject stock adjustments")
        Dim extra = CleanRemarks(note)
        Db.RunInTransaction(
            Sub(cn, tx)
                Dim a = RequirePendingAdjustment(cn, tx, adjustmentId)
                _adjustments.SetStatus(cn, tx, adjustmentId, StockAdjustment.StatusRejected, Session.UserId, extra)
                AuditLogger.Log(AppModule.Admin, "Reject Adjustment",
                                "Adjustment #" & adjustmentId & ": " & UiHelpers.FormatQty(a.QtyChange) & " x product #" & a.ProductId &
                                If(extra Is Nothing, "", " (" & extra & ")"), tx)
            End Sub)
        ApprovalNotifier.Raise()
    End Sub

    Private Shared Function CleanRemarks(remarks As String) As String
        Dim r = NullIfBlank(remarks)
        If r IsNot Nothing AndAlso r.Length > MaxReason Then Throw New BusinessRuleException("The remarks can be at most " & MaxReason & " characters.")
        Return r
    End Function

    Private Function RequirePendingAdjustment(cn As MySqlConnection, tx As MySqlTransaction, adjustmentId As Integer) As StockAdjustment
        Dim a = _adjustments.LockById(cn, tx, adjustmentId)
        If a Is Nothing Then Throw New BusinessRuleException("This adjustment no longer exists.")
        If Not a.IsPending Then Throw New BusinessRuleException("Adjustment #" & adjustmentId & " is already " & a.Status.ToLowerInvariant() & ".")
        Return a
    End Function

#End Region

#Region "Damaged stock"

    ''' <summary>Damage records, open ones first. <paramref name="status"/> Nothing = all.</summary>
    Public Function GetDamaged(status As DamageStatus?, Optional search As String = Nothing) As List(Of DamagedStock)
        Return _damaged.GetList(status, search)
    End Function

    ''' <summary>Reports damage found in storage (Damaged stock page). Returns the damage id.</summary>
    Public Function ReportDamage(productId As Integer, qty As Decimal, reason As String) As Integer
        RequireEdit()
        Dim why = CleanReason(reason)
        Return Db.RunInTransaction(Function(cn, tx) ReportDamage(cn, tx, productId, qty, DamageSource.Storage, why, Nothing))
    End Function

    ''' <summary>
    ''' Records damaged units inside the caller's transaction (also used by POS returns and Procurement receiving).
    ''' <list type="bullet">
    ''' <item>Storage: the units leave sellable stock (DAMAGED movement, -qty) and damaged_qty goes up.</item>
    ''' <item>Delivery / CustomerReturn: the units never entered stock, so only damaged_qty goes up.</item>
    ''' </list>
    ''' </summary>
    Public Function ReportDamage(cn As MySqlConnection, tx As MySqlTransaction, productId As Integer, qty As Decimal,
                                 source As DamageSource, reason As String, referenceId As Integer?) As Integer
        If qty <= 0D Then Throw New BusinessRuleException("The damaged quantity must be more than zero.")
        If qty > MaxQty Then Throw New BusinessRuleException("The damaged quantity is too large.")
        Dim p = _products.GetById(cn, tx, productId)
        If p Is Nothing Then Throw New BusinessRuleException("This product no longer exists.")

        Dim why = NullIfBlank(reason)
        Dim damageId = _damaged.Insert(cn, tx, productId, qty, source, why, referenceId, Session.UserId)
        If source = DamageSource.Storage Then
            StockService.Apply(cn, tx, productId, -qty, StockMovementType.Damaged, "DamagedStock", damageId, If(why, "Damaged in storage"))
        End If
        StockService.ApplyDamaged(cn, tx, productId, qty)
        Audit("Report Damage", "Damage #" & damageId & ": " & UiHelpers.FormatQty(qty) & " x product #" & productId & " (" & source.ToString() & ")", tx)
        Return damageId
    End Function

    ''' <summary>The units are thrown away: damaged_qty goes down and the record is closed as WrittenOff.</summary>
    Public Sub WriteOffDamage(damageId As Integer, Optional note As String = Nothing)
        RequireEdit()
        Db.RunInTransaction(
            Sub(cn, tx)
                Dim d = RequireOpenDamage(cn, tx, damageId)
                StockService.ApplyDamaged(cn, tx, d.ProductId, -d.Qty)
                _damaged.SetStatus(cn, tx, damageId, DamageStatus.WrittenOff)
                Dim extra = NullIfBlank(note)
                Audit("Write Off Damage", "Damage #" & damageId & " written off: " & UiHelpers.FormatQty(d.Qty) & " x product #" & d.ProductId &
                      ", loss " & UiHelpers.FormatPeso(d.LossValue) & If(extra Is Nothing, "", " (" & extra & ")"), tx)
            End Sub)
    End Sub

    ''' <summary>
    ''' Sends the damaged units back to the supplier (Plan.md section 5, row 7): creates the supplier_returns
    ''' document (SRET number), lowers damaged_qty and closes the record as ReturnedToSupplier, in one transaction.
    ''' The work is shared with Procurement's Supplier returns page (<see cref="ProcurementService.ReturnDamage"/>).
    ''' Returns the SRET number.
    ''' </summary>
    Public Function ReturnDamageToSupplier(damageId As Integer, supplierId As Integer, reason As String) As String
        RequireEdit()
        Dim procurement As New ProcurementService()
        Return Db.RunInTransaction(Function(cn, tx) procurement.ReturnDamage(cn, tx, damageId, supplierId, reason, AppModule.Inventory))
    End Function

    Private Function RequireOpenDamage(cn As MySqlConnection, tx As MySqlTransaction, damageId As Integer) As DamagedStock
        Dim d = _damaged.LockById(cn, tx, damageId)
        If d Is Nothing Then Throw New BusinessRuleException("This damage record no longer exists.")
        If Not d.IsOpen Then Throw New BusinessRuleException("Damage #" & damageId & " is already " & d.StatusText.ToLowerInvariant() & ".")
        Return d
    End Function

#End Region

#Region "Stock ledger"

    ''' <summary>Movements in [<paramref name="fromDate"/>, <paramref name="toDate"/>). One product: oldest first (running balance).</summary>
    Public Function GetLedger(productId As Integer?, fromDate As DateTime?, toDate As DateTime?, movementType As StockMovementType?) As List(Of StockMovement)
        Return _movements.GetLedger(productId, fromDate, toDate, movementType)
    End Function

    ''' <summary>Opening balance before the range, totals in and out of <paramref name="rows"/>, and the closing balance.</summary>
    Public Function GetLedgerSummary(productId As Integer, fromDate As DateTime?, toDate As DateTime?,
                                     rows As IEnumerable(Of StockMovement), unit As String) As LedgerSummary
        Dim list = If(rows, Enumerable.Empty(Of StockMovement)()).ToList()
        Return New LedgerSummary With {
            .OpeningBalance = If(fromDate.HasValue, _movements.GetBalanceBefore(productId, fromDate.Value), 0D),
            .TotalIn = list.Where(Function(m) m.QtyChange > 0D).Sum(Function(m) m.QtyChange),
            .TotalOut = -list.Where(Function(m) m.QtyChange < 0D).Sum(Function(m) m.QtyChange),
            .ClosingBalance = _movements.GetBalanceBefore(productId, If(toDate, DateTime.Now.AddYears(100))),
            .Unit = If(unit, "")
        }
    End Function

#End Region

#Region "Low stock and purchase requests"

    Public Function GetLowStock(search As String, categoryId As Integer?, status As StockStatus?) As List(Of LowStockItem)
        Return _products.GetLowStock(search, categoryId, status)
    End Function

    ''' <summary>
    ''' "Create purchase request" (Plan.md section 5, row 4): one transaction creates a PR with
    ''' source = 'LowStock', status = 'Pending' and one line per product, qty = reorder_qty.
    ''' Products already on an open PR, inactive, or without a reorder qty are skipped and listed in the result.
    ''' </summary>
    Public Function CreateLowStockPurchaseRequest(productIds As IEnumerable(Of Integer)) As PurchaseRequestResult
        RequireEdit()
        Dim ids = If(productIds, Enumerable.Empty(Of Integer)()).Distinct().ToList()
        If ids.Count = 0 Then Throw New BusinessRuleException("Tick at least one product first.")

        Return NotifyApprovals(Db.RunInTransaction(
            Function(cn, tx)
                Dim result As New PurchaseRequestResult()
                Dim lines As New List(Of Product)
                For Each id In ids
                    Dim p = _products.GetById(cn, tx, id)
                    If p Is Nothing OrElse Not p.IsActive Then
                        result.Skipped.Add(If(p Is Nothing, "Product #" & id, p.Name) & " (inactive)")
                        Continue For
                    End If
                    If p.ReorderQty <= 0D Then
                        result.Skipped.Add(p.Name & " (no reorder qty set)")
                        Continue For
                    End If
                    Dim openPr = _requests.FindOpenPrNo(cn, tx, id)
                    If openPr IsNot Nothing Then
                        result.Skipped.Add(p.Name & " (already on " & openPr & ")")
                        Continue For
                    End If
                    lines.Add(p)
                Next
                If lines.Count = 0 Then
                    Throw New BusinessRuleException("No purchase request was created:" & Environment.NewLine & "• " &
                                                    String.Join(Environment.NewLine & "• ", result.Skipped))
                End If

                result.PrNo = NumberSeries.NextNumber(NumberSeries.PurchaseRequest, cn, tx)
                result.PrId = _requests.InsertHeader(cn, tx, result.PrNo, Session.UserId, "LowStock", "Pending",
                                                     "From Low stock: " & lines.Count & " item(s)")
                For Each p In lines
                    _requests.InsertItem(cn, tx, result.PrId, p.ProductId, p.ReorderQty, p.StockQty)
                Next
                result.ItemCount = lines.Count
                Audit("Create PR", result.PrNo & " from low stock: " &
                      String.Join(", ", lines.Select(Function(p) UiHelpers.FormatQty(p.ReorderQty) & " x product #" & p.ProductId)), tx)
                Return result
            End Function))
    End Function

#End Region

#Region "Helpers"

    Private Function RequireActiveProduct(cn As MySqlConnection, tx As MySqlTransaction, productId As Integer) As Product
        Dim p = _products.GetById(cn, tx, productId)
        If p Is Nothing Then Throw New BusinessRuleException("Choose a product.")
        If Not p.IsActive Then Throw New BusinessRuleException("""" & p.Name & """ is inactive. Activate it first.")
        Return p
    End Function

    Private Shared Function CleanReason(reason As String) As String
        Dim why = NullIfBlank(reason)
        If why Is Nothing Then Throw New BusinessRuleException("Enter the reason.")
        If why.Length > MaxReason Then Throw New BusinessRuleException("The reason can be at most " & MaxReason & " characters.")
        Return why
    End Function

#End Region

End Class
