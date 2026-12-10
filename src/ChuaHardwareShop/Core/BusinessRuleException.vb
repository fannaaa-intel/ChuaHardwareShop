Option Strict On
Option Explicit On

''' <summary>
''' A rule of the shop was broken (duplicate SKU, not enough stock, wrong status ...).
''' The message is written for the shop staff: screens show it as a warning, not as an error.
''' </summary>
<Serializable>
Public Class BusinessRuleException
    Inherits InvalidOperationException

    Public Sub New()
    End Sub

    Public Sub New(message As String)
        MyBase.New(message)
    End Sub

    Public Sub New(message As String, inner As Exception)
        MyBase.New(message, inner)
    End Sub

    Protected Sub New(info As Runtime.Serialization.SerializationInfo, context As Runtime.Serialization.StreamingContext)
        MyBase.New(info, context)
    End Sub

End Class

''' <summary>
''' Thrown by <see cref="StockService"/> when a change would take stock (or damaged stock) below zero
''' and the allow_negative_stock setting is off. The whole transaction rolls back.
''' </summary>
<Serializable>
Public Class InsufficientStockException
    Inherits BusinessRuleException

    Public Sub New()
    End Sub

    Public Sub New(message As String)
        MyBase.New(message)
    End Sub

    Public Sub New(message As String, inner As Exception)
        MyBase.New(message, inner)
    End Sub

    Public Sub New(productId As Integer, productName As String, available As Decimal, requested As Decimal)
        MyBase.New("Not enough stock for """ & productName & """: " & UiHelpers.FormatQty(available) &
                   " on hand, " & UiHelpers.FormatQty(requested) & " needed.")
        Me.ProductId = productId
        Me.Available = available
        Me.Requested = requested
    End Sub

    Protected Sub New(info As Runtime.Serialization.SerializationInfo, context As Runtime.Serialization.StreamingContext)
        MyBase.New(info, context)
    End Sub

    Public ReadOnly Property ProductId As Integer
    Public ReadOnly Property Available As Decimal
    Public ReadOnly Property Requested As Decimal

End Class
