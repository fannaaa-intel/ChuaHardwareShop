Option Strict On
Option Explicit On

''' <summary>Everything the Inventory dashboard shows (Plan.md 7.1, Inventory row), loaded in one call.</summary>
Public Class InventoryDashboardData

    ' KPI row
    Public Property TotalSkus As Integer
    Public Property StockValue As Decimal
    Public Property LowStockCount As Integer
    Public Property OutOfStockCount As Integer

    ' Main chart: stock in vs out per day (or per hour for "Today")
    Public Property FlowLabels As List(Of String) = New List(Of String)
    Public Property StockIn As List(Of Decimal) = New List(Of Decimal)
    Public Property StockOut As List(Of Decimal) = New List(Of Decimal)
    Public Property FlowSubtitle As String = ""

    ' Side card: stock value by category
    Public Property CategoryNames As List(Of String) = New List(Of String)
    Public Property CategoryValues As List(Of Decimal) = New List(Of Decimal)

    ' Bottom row
    Public Property RecentMovements As List(Of StockMovement) = New List(Of StockMovement)
    Public Property LowStockItems As List(Of LowStockItem) = New List(Of LowStockItem)

    Public Property LoadedAt As DateTime

End Class
