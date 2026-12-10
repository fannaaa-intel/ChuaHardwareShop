Option Strict On
Option Explicit On

''' <summary>Where a product's stock stands against its reorder level (Plan.md section 5, row 4).</summary>
Public Enum StockStatus
    InStock = 0
    Low = 1
    Out = 2
End Enum

''' <summary>A row of the products table with the names it refers to.</summary>
Public Class Product

    ''' <summary>Units allowed by the products.unit CHECK constraint.</summary>
    Public Shared ReadOnly Units As String() = {"pc", "kg", "m", "bag", "box", "sheet", "gal"}

    Public Property ProductId As Integer
    Public Property Sku As String = ""
    Public Property Barcode As String
    Public Property Name As String = ""
    Public Property ParentProductId As Integer?
    Public Property ParentName As String
    Public Property VariantLabel As String
    Public Property CategoryId As Integer
    Public Property CategoryName As String = ""
    Public Property Unit As String = "pc"
    Public Property CostPrice As Decimal
    Public Property SellingPrice As Decimal

    ''' <summary>Changed only by <see cref="StockService"/>; read-only everywhere else.</summary>
    Public Property StockQty As Decimal

    ''' <summary>Damaged units still on hand (damaged_stock rows with status Reported).</summary>
    Public Property DamagedQty As Decimal

    Public Property ReorderLevel As Decimal
    Public Property ReorderQty As Decimal
    Public Property PreferredSupplierId As Integer?
    Public Property SupplierName As String
    Public Property IsActive As Boolean = True
    Public Property CreatedAt As DateTime
    Public Property UpdatedAt As DateTime

    ''' <summary>How many products are variations of this one.</summary>
    Public Property VariationCount As Integer

    ''' <summary>When the product's photo was last changed; Nothing when it has no photo.</summary>
    Public Property ImageUpdatedAt As DateTime?

    Public ReadOnly Property HasImage As Boolean
        Get
            Return ImageUpdatedAt.HasValue
        End Get
    End Property

    Public ReadOnly Property IsVariation As Boolean
        Get
            Return ParentProductId.HasValue
        End Get
    End Property

    ''' <summary>Name for lists: variations are indented under their parent.</summary>
    Public ReadOnly Property ListName As String
        Get
            Return If(IsVariation, "    " & ChrW(&H2514) & " " & Name, Name)
        End Get
    End Property

    Public ReadOnly Property Status As StockStatus
        Get
            Return StatusOf(StockQty, ReorderLevel)
        End Get
    End Property

    ''' <summary>"In stock", "Low", "Out" (StatusBadge colors), or "Inactive".</summary>
    Public ReadOnly Property StatusText As String
        Get
            If Not IsActive Then Return "Inactive"
            Return StatusTextOf(Status)
        End Get
    End Property

    ''' <summary>Stock at cost.</summary>
    Public ReadOnly Property StockValue As Decimal
        Get
            Return If(StockQty > 0, StockQty * CostPrice, 0D)
        End Get
    End Property

    ''' <summary>"18 bags"-style stock text.</summary>
    Public ReadOnly Property StockText As String
        Get
            Return UiHelpers.FormatQty(StockQty) & " " & Unit
        End Get
    End Property

    ''' <summary>Out at 0 or below, Low at or below the reorder level, otherwise In stock.</summary>
    Public Shared Function StatusOf(stockQty As Decimal, reorderLevel As Decimal) As StockStatus
        If stockQty <= 0D Then Return StockStatus.Out
        If stockQty <= reorderLevel Then Return StockStatus.Low
        Return StockStatus.InStock
    End Function

    Public Shared Function StatusTextOf(status As StockStatus) As String
        Select Case status
            Case StockStatus.Out : Return "Out"
            Case StockStatus.Low : Return "Low"
            Case Else : Return "In stock"
        End Select
    End Function

    ''' <summary>Shown in product pickers: "Portland Cement Type 1 40 kg (CEM-PC40)".</summary>
    Public Overrides Function ToString() As String
        Return Name & " (" & Sku & ")"
    End Function

End Class

''' <summary>A product at or below its reorder level, with what is already on the way.</summary>
Public Class LowStockItem
    Inherits Product

    ''' <summary>Ticked in the Low stock grid for "Create purchase request".</summary>
    Public Property Selected As Boolean

    ''' <summary>The newest Draft / Pending / Approved PR that already asks for this product, or Nothing.</summary>
    Public Property OpenPrNo As String

    ''' <summary>Ordered on open POs but not yet received.</summary>
    Public Property OnOrderQty As Decimal

    ''' <summary>How far below the reorder level the stock is.</summary>
    Public ReadOnly Property Shortfall As Decimal
        Get
            Return Math.Max(0D, ReorderLevel - StockQty)
        End Get
    End Property

End Class

''' <summary>Everything the product dialog needs, loaded in one go.</summary>
Public Class ProductEditData
    ''' <summary>The product to edit, or a new one (ProductId = 0) with defaults.</summary>
    Public Property Product As Product
    Public Property Categories As List(Of LookupItem) = New List(Of LookupItem)
    Public Property Suppliers As List(Of LookupItem) = New List(Of LookupItem)
    ''' <summary>Products that can be a parent: active, not themselves a variation, not the product itself.</summary>
    Public Property ParentCandidates As List(Of LookupItem) = New List(Of LookupItem)
    ''' <summary>Variations of the product being edited.</summary>
    Public Property Variations As List(Of Product) = New List(Of Product)

    Public ReadOnly Property IsNew As Boolean
        Get
            Return Product Is Nothing OrElse Product.ProductId = 0
        End Get
    End Property
End Class
