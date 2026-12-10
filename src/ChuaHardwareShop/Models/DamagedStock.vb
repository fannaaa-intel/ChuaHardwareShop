Option Strict On
Option Explicit On

''' <summary>damaged_stock.source.</summary>
Public Enum DamageSource
    ''' <summary>Found damaged on the shelf: the units leave sellable stock (DAMAGED movement).</summary>
    Storage = 0
    ''' <summary>Damaged on arrival (receiving): the units never entered stock.</summary>
    Delivery = 1
    ''' <summary>Returned by a customer as defective (POS return): the units never went back to stock.</summary>
    CustomerReturn = 2
End Enum

''' <summary>damaged_stock.status.</summary>
Public Enum DamageStatus
    Reported = 0
    ReturnedToSupplier = 1
    WrittenOff = 2
End Enum

''' <summary>A row of damaged_stock with product and user names.</summary>
Public Class DamagedStock

    Public Property DamageId As Integer
    Public Property ProductId As Integer
    Public Property ProductName As String = ""
    Public Property Sku As String = ""
    Public Property Unit As String = ""
    Public Property Qty As Decimal
    Public Property Source As DamageSource
    Public Property Reason As String
    Public Property Status As DamageStatus
    Public Property ReferenceId As Integer?
    Public Property ReportedBy As Integer
    Public Property ReportedByName As String = ""
    Public Property CreatedAt As DateTime
    Public Property CostPrice As Decimal
    Public Property PreferredSupplierId As Integer?

    ''' <summary>SRET number when the units went back to the supplier.</summary>
    Public Property SupplierReturnNo As String

    Public ReadOnly Property IsOpen As Boolean
        Get
            Return Status = DamageStatus.Reported
        End Get
    End Property

    ''' <summary>"Reported", "Returned to supplier", "Written off" (StatusBadge colors).</summary>
    Public ReadOnly Property StatusText As String
        Get
            Return StatusDisplayName(Status)
        End Get
    End Property

    Public ReadOnly Property SourceText As String
        Get
            Return SourceDisplayName(Source)
        End Get
    End Property

    ''' <summary>Value of the damaged units at cost.</summary>
    Public ReadOnly Property LossValue As Decimal
        Get
            Return Qty * CostPrice
        End Get
    End Property

    Public Shared Function StatusDisplayName(s As DamageStatus) As String
        Select Case s
            Case DamageStatus.ReturnedToSupplier : Return "Returned to supplier"
            Case DamageStatus.WrittenOff : Return "Written off"
            Case Else : Return "Reported"
        End Select
    End Function

    Public Shared Function SourceDisplayName(s As DamageSource) As String
        Select Case s
            Case DamageSource.Delivery : Return "Delivery"
            Case DamageSource.CustomerReturn : Return "Customer return"
            Case Else : Return "Storage"
        End Select
    End Function

End Class
