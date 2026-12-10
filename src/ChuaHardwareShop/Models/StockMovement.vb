Option Strict On
Option Explicit On

''' <summary>stock_movements.movement_type. Use <see cref="StockMovementTypes.MovementDbValue"/> for the database text.</summary>
Public Enum StockMovementType
    Opening = 0
    Sale = 1
    Void = 2
    [Return] = 3
    Receive = 4
    AdjustIn = 5
    AdjustOut = 6
    Damaged = 7
    SupplierReturn = 8
End Enum

''' <summary>Database text, display names and sign rules for <see cref="StockMovementType"/>.</summary>
Public Module StockMovementTypes

    Private ReadOnly DbValues As String() = {"OPENING", "SALE", "VOID", "RETURN", "RECEIVE", "ADJUST_IN", "ADJUST_OUT", "DAMAGED", "SUPPLIER_RETURN"}
    Private ReadOnly Names As String() = {"Opening", "Sale", "Void", "Customer return", "Received", "Adjust in", "Adjust out", "Damaged", "Supplier return"}

    ''' <summary>All types, in ledger-filter order.</summary>
    Public Function AllMovementTypes() As StockMovementType()
        Return CType([Enum].GetValues(GetType(StockMovementType)), StockMovementType())
    End Function

    ''' <summary>StockMovementType.AdjustIn -> "ADJUST_IN".</summary>
    Public Function MovementDbValue(t As StockMovementType) As String
        Return DbValues(CInt(t))
    End Function

    ''' <summary>"ADJUST_IN" -> StockMovementType.AdjustIn. Throws for an unknown value.</summary>
    Public Function ParseMovementType(value As String) As StockMovementType
        Dim i = Array.IndexOf(DbValues, If(value, "").Trim().ToUpperInvariant())
        If i < 0 Then Throw New FormatException("Unknown stock movement type """ & value & """.")
        Return CType(i, StockMovementType)
    End Function

    ''' <summary>"Adjust in", "Customer return" ...</summary>
    Public Function MovementTypeName(t As StockMovementType) As String
        Return Names(CInt(t))
    End Function

    ''' <summary>
    ''' True when the type adds stock (OPENING, VOID, RETURN, RECEIVE, ADJUST_IN);
    ''' False when it takes stock out (SALE, ADJUST_OUT, DAMAGED, SUPPLIER_RETURN).
    ''' </summary>
    Public Function IsInboundMovement(t As StockMovementType) As Boolean
        Select Case t
            Case StockMovementType.Opening, StockMovementType.Void, StockMovementType.Return,
                 StockMovementType.Receive, StockMovementType.AdjustIn
                Return True
            Case Else
                Return False
        End Select
    End Function

End Module

''' <summary>A row of the stock ledger (stock_movements) with product, user and document names.</summary>
Public Class StockMovement

    Public Property MovementId As Long
    Public Property ProductId As Integer
    Public Property ProductName As String = ""
    Public Property Sku As String = ""
    Public Property Unit As String = ""
    Public Property MovementType As StockMovementType

    ''' <summary>Signed: + in, - out.</summary>
    Public Property QtyChange As Decimal

    ''' <summary>Stock of the product right after this movement (the running balance).</summary>
    Public Property BalanceAfter As Decimal

    Public Property ReferenceType As String
    Public Property ReferenceId As Integer?

    ''' <summary>Document number when known: INV-…, GR-…, ADJ #4, DMG #2.</summary>
    Public Property ReferenceText As String

    Public Property Remarks As String
    Public Property UserName As String = ""
    Public Property CreatedAt As DateTime

    Public ReadOnly Property TypeText As String
        Get
            Return MovementTypeName(MovementType)
        End Get
    End Property

    ''' <summary>Quantity in (blank for an outbound row), for the ledger's In column.</summary>
    Public ReadOnly Property QtyIn As Decimal?
        Get
            Return If(QtyChange > 0, QtyChange, CType(Nothing, Decimal?))
        End Get
    End Property

    ''' <summary>Quantity out as a positive number (blank for an inbound row).</summary>
    Public ReadOnly Property QtyOut As Decimal?
        Get
            Return If(QtyChange < 0, -QtyChange, CType(Nothing, Decimal?))
        End Get
    End Property

    Public ReadOnly Property QtyText As String
        Get
            Return UiHelpers.FormatQtySigned(QtyChange)
        End Get
    End Property

End Class

''' <summary>Opening, in, out and closing of one product over a date range (ledger summary).</summary>
Public Class LedgerSummary
    Public Property OpeningBalance As Decimal
    Public Property TotalIn As Decimal
    Public Property TotalOut As Decimal
    Public Property ClosingBalance As Decimal
    Public Property Unit As String = ""
End Class
