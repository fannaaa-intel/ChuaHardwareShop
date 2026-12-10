Option Strict On
Option Explicit On

Imports System.Globalization

''' <summary>
''' Status words of the Procurement documents (purchase_requests.status, purchase_orders.status) and the
''' badge colors the Procurement pages use for them (Phase 5): Pending / For approval = Warning,
''' Approved = Info, Received = Success, Rejected / Cancelled = Danger.
''' </summary>
Public Module ProcurementStatus

    ' purchase_requests.status
    Public Const PrDraft As String = "Draft"
    Public Const PrPending As String = "Pending"
    Public Const PrApproved As String = "Approved"
    Public Const PrRejected As String = "Rejected"
    Public Const PrConverted As String = "Converted"

    ' purchase_orders.status
    Public Const PoDraft As String = "Draft"
    Public Const PoForApproval As String = "ForApproval"
    Public Const PoApproved As String = "Approved"
    Public Const PoPartiallyReceived As String = "PartiallyReceived"
    Public Const PoReceived As String = "Received"
    Public Const PoCancelled As String = "Cancelled"

    ' purchase_requests.source
    Public Const SourceManual As String = "Manual"
    Public Const SourceLowStock As String = "LowStock"

    ''' <summary>POs that are still in play (not Received, not Cancelled).</summary>
    Public ReadOnly OpenPoStatuses As String() = {PoDraft, PoForApproval, PoApproved, PoPartiallyReceived}

    ''' <summary>POs that can take a delivery.</summary>
    Public ReadOnly ReceivablePoStatuses As String() = {PoApproved, PoPartiallyReceived}

    ''' <summary>"ForApproval" -> "For approval", "PartiallyReceived" -> "Partially received", "LowStock" -> "Low stock".</summary>
    Public Function DisplayText(dbValue As String) As String
        Select Case If(dbValue, "")
            Case PoForApproval : Return "For approval"
            Case PoPartiallyReceived : Return "Partially received"
            Case SourceLowStock : Return "Low stock"
            Case Else : Return If(dbValue, "")
        End Select
    End Function

    ''' <summary>Badge tint for a Procurement status (display text or database value).</summary>
    Public Function BadgeKindFor(text As String) As BadgeKind
        Select Case If(text, "").Trim().ToLowerInvariant()
            Case "pending", "for approval", "forapproval", "partially received", "partiallyreceived", "low stock", "lowstock", "overdue soon"
                Return BadgeKind.Warning
            Case "approved", "returned", "returned to supplier", "in transit"
                Return BadgeKind.Info
            Case "received", "converted", "active"
                Return BadgeKind.Success
            Case "rejected", "cancelled", "canceled", "inactive", "overdue"
                Return BadgeKind.Danger
            Case "draft", "manual"
                Return BadgeKind.Neutral
        End Select
        Return StatusBadge.KindFromStatus(text)
    End Function

End Module

''' <summary>A row of the suppliers table, with purchase totals for the Suppliers page.</summary>
Public Class Supplier

    Public Property SupplierId As Integer
    Public Property Name As String = ""
    Public Property ContactPerson As String
    Public Property Phone As String
    Public Property Email As String
    Public Property Address As String
    Public Property Terms As String
    Public Property IsActive As Boolean = True

    ''' <summary>POs that are not Received or Cancelled.</summary>
    Public Property OpenPoCount As Integer
    Public Property PoCount As Integer
    ''' <summary>Value of the good units received from this supplier (all time).</summary>
    Public Property TotalPurchased As Decimal
    Public Property LastOrderDate As DateTime?

    Public ReadOnly Property StatusText As String
        Get
            Return If(IsActive, "Active", "Inactive")
        End Get
    End Property

    Public Overrides Function ToString() As String
        Return Name
    End Function

End Class

''' <summary>One line of a purchase request.</summary>
Public Class PurchaseRequestItem
    Public Property PrItemId As Integer
    Public Property ProductId As Integer
    Public Property ProductName As String = ""
    Public Property Sku As String = ""
    Public Property Unit As String = ""
    Public Property QtyRequested As Decimal
    ''' <summary>Stock when the line was requested.</summary>
    Public Property CurrentStockSnapshot As Decimal
    ''' <summary>Stock now.</summary>
    Public Property StockNow As Decimal
    Public Property CostPrice As Decimal
    Public Property PreferredSupplierId As Integer?
    Public Property PreferredSupplierName As String

    Public ReadOnly Property EstimatedValue As Decimal
        Get
            Return Math.Round(QtyRequested * CostPrice, 2)
        End Get
    End Property

    Public ReadOnly Property SupplierText As String
        Get
            Return If(PreferredSupplierName, "(no preferred supplier)")
        End Get
    End Property
End Class

''' <summary>A row of purchase_requests with names, counts and (when loaded) its lines.</summary>
Public Class PurchaseRequest

    Public Property PrId As Integer
    Public Property PrNo As String = ""
    Public Property RequestedBy As Integer
    Public Property RequestedByName As String = ""
    Public Property Source As String = ProcurementStatus.SourceManual
    Public Property Status As String = ProcurementStatus.PrDraft
    Public Property Remarks As String
    Public Property ApprovedBy As Integer?
    Public Property ApprovedByName As String
    Public Property ApprovedAt As DateTime?
    Public Property CreatedAt As DateTime
    Public Property ItemCount As Integer
    ''' <summary>Sum of qty × current cost price.</summary>
    Public Property EstimatedTotal As Decimal
    ''' <summary>PO numbers made from this PR ("PO-2026-0012, PO-2026-0013").</summary>
    Public Property PoNos As String
    Public Property Items As List(Of PurchaseRequestItem) = New List(Of PurchaseRequestItem)

    Public ReadOnly Property StatusText As String
        Get
            Return ProcurementStatus.DisplayText(Status)
        End Get
    End Property

    Public ReadOnly Property SourceText As String
        Get
            Return ProcurementStatus.DisplayText(Source)
        End Get
    End Property

    Public ReadOnly Property IsDraft As Boolean
        Get
            Return Status = ProcurementStatus.PrDraft
        End Get
    End Property

    Public ReadOnly Property IsPending As Boolean
        Get
            Return Status = ProcurementStatus.PrPending
        End Get
    End Property

    Public ReadOnly Property IsApproved As Boolean
        Get
            Return Status = ProcurementStatus.PrApproved
        End Get
    End Property

    ''' <summary>"Approved by" column: the Admin who approved or rejected it.</summary>
    Public ReadOnly Property DecidedText As String
        Get
            If ApprovedByName Is Nothing Then Return ""
            Return ApprovedByName & If(ApprovedAt.HasValue, " · " & ApprovedAt.Value.ToString("MMM d", CultureInfo.InvariantCulture), "")
        End Get
    End Property

End Class

''' <summary>One line of a purchase order.</summary>
Public Class PurchaseOrderItem
    Public Property PoItemId As Integer
    Public Property PoId As Integer
    Public Property ProductId As Integer
    Public Property ProductName As String = ""
    Public Property Sku As String = ""
    Public Property Unit As String = ""
    Public Property QtyOrdered As Decimal
    ''' <summary>Good units received so far (damaged units do not count).</summary>
    Public Property QtyReceived As Decimal
    ''' <summary>Units that arrived damaged on all receipts of this line.</summary>
    Public Property QtyDamaged As Decimal
    Public Property UnitCost As Decimal
    Public Property LineTotal As Decimal

    Public ReadOnly Property Remaining As Decimal
        Get
            Return Math.Max(0D, QtyOrdered - QtyReceived)
        End Get
    End Property
End Class

''' <summary>A row of purchase_orders with supplier and user names and (when loaded) its lines.</summary>
Public Class PurchaseOrder

    Public Property PoId As Integer
    Public Property PoNo As String = ""
    Public Property PrId As Integer?
    Public Property PrNo As String
    Public Property SupplierId As Integer
    Public Property SupplierName As String = ""
    Public Property SupplierContact As String
    Public Property SupplierPhone As String
    Public Property SupplierAddress As String
    Public Property SupplierTerms As String
    Public Property Status As String = ProcurementStatus.PoDraft
    Public Property OrderDate As DateTime
    Public Property ExpectedDate As DateTime?
    Public Property TotalAmount As Decimal
    Public Property CreatedBy As Integer
    Public Property CreatedByName As String = ""
    Public Property ApprovedBy As Integer?
    Public Property ApprovedByName As String
    ''' <summary>The Admin's approval remarks, or why the PO was returned to Draft.</summary>
    Public Property Remarks As String
    Public Property ItemCount As Integer
    Public Property QtyOrderedTotal As Decimal
    Public Property QtyReceivedTotal As Decimal
    ''' <summary>Lines with something still to receive.</summary>
    Public Property OpenLineCount As Integer
    Public Property Items As List(Of PurchaseOrderItem) = New List(Of PurchaseOrderItem)

    Public ReadOnly Property StatusText As String
        Get
            Return ProcurementStatus.DisplayText(Status)
        End Get
    End Property

    Public ReadOnly Property IsDraft As Boolean
        Get
            Return Status = ProcurementStatus.PoDraft
        End Get
    End Property

    Public ReadOnly Property IsForApproval As Boolean
        Get
            Return Status = ProcurementStatus.PoForApproval
        End Get
    End Property

    ''' <summary>Approved or partially received: a delivery can be posted.</summary>
    Public ReadOnly Property CanReceive As Boolean
        Get
            Return ProcurementStatus.ReceivablePoStatuses.Contains(Status)
        End Get
    End Property

    ''' <summary>Draft, For approval or Approved with nothing received yet.</summary>
    Public ReadOnly Property CanCancel As Boolean
        Get
            Return (Status = ProcurementStatus.PoDraft OrElse Status = ProcurementStatus.PoForApproval OrElse
                    Status = ProcurementStatus.PoApproved) AndAlso QtyReceivedTotal = 0D
        End Get
    End Property

    ''' <summary>Approved, partially received or received: the PO has gone (or may go) to the supplier.</summary>
    Public ReadOnly Property CanPrint As Boolean
        Get
            Return CanReceive OrElse Status = ProcurementStatus.PoReceived
        End Get
    End Property

    ''' <summary>"60 %" of the ordered quantity received.</summary>
    Public ReadOnly Property ReceivedText As String
        Get
            If QtyOrderedTotal <= 0D OrElse QtyReceivedTotal <= 0D Then Return ""
            Return Math.Min(100D, Math.Floor(QtyReceivedTotal * 100D / QtyOrderedTotal)).ToString("0", CultureInfo.InvariantCulture) & " %"
        End Get
    End Property

    Public ReadOnly Property IsOverdue As Boolean
        Get
            Return CanReceive AndAlso ExpectedDate.HasValue AndAlso ExpectedDate.Value.Date < DateTime.Today
        End Get
    End Property

    Public Overrides Function ToString() As String
        Return PoNo & "  ·  " & SupplierName
    End Function

End Class

''' <summary>One line to save on a purchase request.</summary>
Public Class PrLineRequest
    Public Property ProductId As Integer
    Public Property Qty As Decimal
End Class

''' <summary>One line to save on a purchase order.</summary>
Public Class PoLineRequest
    Public Property ProductId As Integer
    Public Property Qty As Decimal
    Public Property UnitCost As Decimal
End Class

''' <summary>One line of a delivery: good and damaged quantities and the cost on the supplier's invoice.</summary>
Public Class ReceiveLineRequest
    Public Property PoItemId As Integer
    Public Property QtyGood As Decimal
    Public Property QtyDamaged As Decimal
    Public Property UnitCost As Decimal
End Class

''' <summary>The outcome of posting a goods receipt.</summary>
Public NotInheritable Class ReceiveResult
    Public Property GrId As Integer
    Public Property GrNo As String = ""
    Public Property PoNo As String = ""
    ''' <summary>The PO's status after the receipt: PartiallyReceived or Received.</summary>
    Public Property PoStatus As String = ""
    Public Property LineCount As Integer
    Public Property GoodValue As Decimal
    Public Property DamagedLines As Integer
    ''' <summary>"Portland Cement: ₱225.60 -> ₱235.00".</summary>
    Public Property CostChanges As List(Of String) = New List(Of String)
End Class

''' <summary>One PO made from a purchase request.</summary>
Public NotInheritable Class ConvertedPo
    Public Property PoId As Integer
    Public Property PoNo As String = ""
    Public Property SupplierName As String = ""
    Public Property ItemCount As Integer
    Public Property Total As Decimal
End Class

''' <summary>The outcome of converting an approved PR: one PO per supplier.</summary>
Public NotInheritable Class ConvertResult
    Public Property PrNo As String = ""
    Public Property Orders As List(Of ConvertedPo) = New List(Of ConvertedPo)
End Class

''' <summary>A line of the "convert PR" preview: which supplier gets it and at what cost.</summary>
Public NotInheritable Class ConvertPreviewLine
    Public Property ProductId As Integer
    Public Property ProductName As String = ""
    Public Property Unit As String = ""
    Public Property Qty As Decimal
    Public Property SupplierId As Integer?
    Public Property SupplierName As String
    Public Property UnitCost As Decimal
    ''' <summary>Where the cost came from: "last cost from this supplier" or "product cost".</summary>
    Public Property CostSource As String = ""

    Public ReadOnly Property LineTotal As Decimal
        Get
            Return Math.Round(Qty * UnitCost, 2)
        End Get
    End Property

    Public ReadOnly Property SupplierText As String
        Get
            Return If(SupplierName, "(no preferred supplier)")
        End Get
    End Property
End Class

''' <summary>A goods receipt (GR) with its PO and totals, for the Receiving page.</summary>
Public Class GoodsReceipt
    Public Property GrId As Integer
    Public Property GrNo As String = ""
    Public Property PoId As Integer
    Public Property PoNo As String = ""
    Public Property SupplierName As String = ""
    Public Property SupplierDrNo As String
    Public Property ReceivedByName As String = ""
    Public Property ReceivedAt As DateTime
    Public Property Remarks As String
    Public Property LineCount As Integer
    Public Property GoodQty As Decimal
    Public Property DamagedQty As Decimal
    Public Property GoodValue As Decimal

    Public ReadOnly Property DamagedText As String
        Get
            Return If(DamagedQty > 0D, UiHelpers.FormatQty(DamagedQty), "")
        End Get
    End Property
End Class

''' <summary>A supplier_returns row with names.</summary>
Public Class SupplierReturnRow
    Public Property SretId As Integer
    Public Property SretNo As String = ""
    Public Property SupplierId As Integer
    Public Property SupplierName As String = ""
    Public Property DamageId As Integer?
    ''' <summary>damaged_stock.source of the returned record ("Delivery", "Storage", "CustomerReturn").</summary>
    Public Property DamageOrigin As String
    Public Property ProductId As Integer
    Public Property ProductName As String = ""
    Public Property Unit As String = ""
    Public Property Qty As Decimal
    Public Property CostPrice As Decimal
    Public Property Reason As String
    Public Property CreatedByName As String = ""
    Public Property CreatedAt As DateTime

    Public ReadOnly Property Value As Decimal
        Get
            Return Math.Round(Qty * CostPrice, 2)
        End Get
    End Property

    Public ReadOnly Property DamageText As String
        Get
            If Not DamageId.HasValue Then Return ""
            Dim origin As DamageSource
            Dim text = "#" & DamageId.Value.ToString(CultureInfo.InvariantCulture)
            If [Enum].TryParse(If(DamageOrigin, ""), True, origin) Then text &= " · " & DamagedStock.SourceDisplayName(origin)
            Return text
        End Get
    End Property

    ''' <summary>"2 bag".</summary>
    Public ReadOnly Property QtyText As String
        Get
            Return UiHelpers.FormatQty(Qty) & " " & Unit
        End Get
    End Property

    ''' <summary>Every supplier return closes its damage record as "Returned to supplier" (Info badge).</summary>
    Public ReadOnly Property StatusText As String
        Get
            Return "Returned"
        End Get
    End Property
End Class

''' <summary>A damaged-stock record that can still go back to a supplier, with the supplier it came from.</summary>
Public Class ReturnableDamage
    Inherits DamagedStock

    ''' <summary>For damage on arrival: the PO's supplier, GR and PO numbers.</summary>
    Public Property DeliverySupplierId As Integer?
    Public Property DeliverySupplierName As String
    Public Property GrNo As String
    Public Property PoNo As String

    ''' <summary>The supplier to suggest: the delivering supplier, else the product's preferred supplier.</summary>
    Public ReadOnly Property SuggestedSupplierId As Integer?
        Get
            Return If(DeliverySupplierId.HasValue, DeliverySupplierId, PreferredSupplierId)
        End Get
    End Property

    Public ReadOnly Property OriginText As String
        Get
            If GrNo IsNot Nothing Then Return GrNo & " / " & PoNo & " · " & DeliverySupplierName
            Return SourceText
        End Get
    End Property
End Class

''' <summary>Last cost of one product from one supplier (price history).</summary>
Public Class PriceHistoryRow
    Public Property ProductId As Integer
    Public Property ProductName As String = ""
    Public Property Sku As String = ""
    Public Property Unit As String = ""
    Public Property SupplierId As Integer
    Public Property SupplierName As String = ""
    Public Property LastCost As Decimal
    Public Property LastReceivedAt As DateTime
    Public Property PreviousCost As Decimal?
    Public Property LowestCost As Decimal
    Public Property HighestCost As Decimal
    Public Property ReceiptCount As Integer
    ''' <summary>products.cost_price now.</summary>
    Public Property CurrentCost As Decimal

    ''' <summary>"₱201.60 – ₱210.00", or one price when it never changed.</summary>
    Public ReadOnly Property RangeText As String
        Get
            If LowestCost = HighestCost Then Return UiHelpers.FormatPeso(LowestCost)
            Return UiHelpers.FormatPeso(LowestCost) & " – " & UiHelpers.FormatPeso(HighestCost)
        End Get
    End Property

    ''' <summary>"+₱9.40 (+4.2 %)", "-₱5.00 (-2 %)" or "" when the cost did not change.</summary>
    Public ReadOnly Property ChangeText As String
        Get
            If Not PreviousCost.HasValue OrElse PreviousCost.Value = LastCost Then Return ""
            Dim diff = LastCost - PreviousCost.Value
            Dim pct = If(PreviousCost.Value = 0D, 0D, diff * 100D / PreviousCost.Value)
            Return If(diff > 0D, "+", "-") & UiHelpers.FormatPeso(Math.Abs(diff)) & " (" & If(diff > 0D, "+", "-") &
                   Math.Abs(pct).ToString("0.#", CultureInfo.InvariantCulture) & " %)"
        End Get
    End Property
End Class

''' <summary>One past receipt of a product (price history details).</summary>
Public Class PriceHistoryEntry
    Public Property ReceivedAt As DateTime
    Public Property GrNo As String = ""
    Public Property PoNo As String = ""
    Public Property SupplierName As String = ""
    Public Property Qty As Decimal
    Public Property UnitCost As Decimal
End Class

''' <summary>Ranked supplier on the Procurement dashboard.</summary>
Public Class TopSupplierRow
    Public Property SupplierId As Integer
    Public Property Name As String = ""
    Public Property Amount As Decimal
    Public Property Deliveries As Integer
End Class

''' <summary>Everything the Procurement dashboard shows (Plan.md 7.1, Procurement row), loaded in one call.</summary>
Public Class ProcurementDashboardData

    ' KPI row
    Public Property PendingPrCount As Integer
    Public Property PosForApprovalCount As Integer
    ''' <summary>Open POs expected by the end of this week (overdue ones included).</summary>
    Public Property DeliveriesThisWeek As Integer
    Public Property OverdueDeliveries As Integer
    Public Property PurchasesThisMonth As Decimal
    ''' <summary>Same days of last month, for the delta pill.</summary>
    Public Property PurchasesLastMonthToDate As Decimal
    ''' <summary>Last 7 days of purchases, for the sparkline.</summary>
    Public Property PurchasesLast7Days As List(Of Decimal) = New List(Of Decimal)

    ' Main chart: received value per month (last 12 months)
    Public Property MonthLabels As List(Of String) = New List(Of String)
    Public Property MonthValues As List(Of Decimal) = New List(Of Decimal)

    ' Side card
    Public Property TopSuppliers As List(Of TopSupplierRow) = New List(Of TopSupplierRow)
    Public Property TopSuppliersSubtitle As String = ""

    ' Bottom row
    Public Property OpenPurchaseOrders As List(Of PurchaseOrder) = New List(Of PurchaseOrder)
    Public Property ExpectedDeliveries As List(Of PurchaseOrder) = New List(Of PurchaseOrder)

    Public Property LoadedAt As DateTime

End Class
