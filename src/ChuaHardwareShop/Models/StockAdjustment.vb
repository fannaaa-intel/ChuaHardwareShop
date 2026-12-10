Option Strict On
Option Explicit On

''' <summary>A row of stock_adjustments with product and user names.</summary>
Public Class StockAdjustment

    Public Const StatusPending As String = "Pending"
    Public Const StatusApproved As String = "Approved"
    Public Const StatusRejected As String = "Rejected"

    Public Property AdjustmentId As Integer
    Public Property ProductId As Integer
    Public Property ProductName As String = ""
    Public Property Sku As String = ""
    Public Property Unit As String = ""

    ''' <summary>Signed: + adds stock (ADJUST_IN), - removes it (ADJUST_OUT).</summary>
    Public Property QtyChange As Decimal

    Public Property Reason As String = ""
    Public Property Status As String = StatusPending
    Public Property RequestedBy As Integer
    Public Property RequestedByName As String = ""
    Public Property ApprovedBy As Integer?
    Public Property ApprovedByName As String
    ''' <summary>The Admin's approval / rejection remarks.</summary>
    Public Property Remarks As String
    Public Property CreatedAt As DateTime

    ''' <summary>The product's stock now (not when the adjustment was requested).</summary>
    Public Property CurrentStock As Decimal

    Public ReadOnly Property IsPending As Boolean
        Get
            Return String.Equals(Status, StatusPending, StringComparison.OrdinalIgnoreCase)
        End Get
    End Property

    Public ReadOnly Property QtyText As String
        Get
            Return UiHelpers.FormatQtySigned(QtyChange)
        End Get
    End Property

    ''' <summary>Stock after approval, if it were approved now.</summary>
    Public ReadOnly Property StockAfter As Decimal
        Get
            Return CurrentStock + QtyChange
        End Get
    End Property

End Class
