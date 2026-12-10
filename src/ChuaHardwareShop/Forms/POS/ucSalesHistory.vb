Option Strict On
Option Explicit On

''' <summary>
''' Sales history (Plan.md 8.2): search by invoice, customer or payment reference, date range, cashier and status.
''' Details, reprint, void (Admin PIN), start a return, and the end-of-day summary per cashier.
''' </summary>
Public Class ucSalesHistory
    Inherits ListPageBase

    Private Shared ReadOnly RangeItems As String() = {"Today", "7 days", "30 days", "This month", "All"}
    Private Shared ReadOnly StatusItems As String() = {"All statuses", "Completed", "Voided"}
    Private Shared ReadOnly AllCashiers As New LookupItem(0, "All cashiers")

    Private ReadOnly _service As New SalesService()
    Private ReadOnly _search As ModernTextBox
    Private ReadOnly _range As New ChipGroup With {.Margin = New Padding(0, 9, 8, 0)}
    Private ReadOnly _cashier As ModernComboBox
    Private ReadOnly _status As ModernComboBox
    Private ReadOnly _btnEndOfDay As Button
    Private ReadOnly _btnReturn As Button
    Private ReadOnly _btnVoid As Button
    Private ReadOnly _btnReprint As Button
    Private ReadOnly _btnDetails As Button
    Private _cashiersLoaded As Boolean
    Private _selectId As Integer

    Public Sub New()
        _search = AddSearch("Invoice, customer or reference", 230)
        _cashier = AddFilter(165, AllCashiers)
        _status = AddFilter(135, StatusItems)
        ' The date range sits in the card header: the toolbar has no room for it at 1366 px.
        _range.Margin = New Padding(0, 4, 0, 0)
        _range.SetItems(RangeItems)
        _range.SelectedIndex = 0
        Card.Header.Actions.Controls.Add(_range)
        AddHandler _range.SelectedIndexChanged, Sub(s, e) ReloadData()

        _btnEndOfDay = AddButton("End of day", False, AddressOf ShowEndOfDay)
        _btnReturn = AddButton("Return", False, AddressOf ReturnSelected)
        _btnVoid = AddButton("Void", False, AddressOf VoidSelected)
        _btnReprint = AddButton("Reprint", False, AddressOf ReprintSelected)
        _btnDetails = AddButton("Details", True, AddressOf OpenSelected)

        Card.Title = "Sales"
        Card.BadgeColumn = "StatusText"
        Card.EmptyMessage = "No sales match these filters."
        Dim g = Card.Grid
        UiHelpers.AddColumn(g, "SaleDate", "Date", 120, "MMM d, h:mm tt")
        UiHelpers.AddColumn(g, "InvoiceNo", "Invoice", 150)
        UiHelpers.AddColumn(g, "CashierName", "Cashier", 115)
        UiHelpers.AddColumn(g, "CustomerName", "Customer", 105)
        UiHelpers.AddColumn(g, "ItemCount", "Lines", 45, alignRight:=True)
        UiHelpers.AddColumn(g, "PaymentText", "Paid by", 60)
        UiHelpers.AddColumn(g, "PaymentRef", "Reference", 105)
        UiHelpers.AddColumn(g, "Total", "Total", 85, "peso", alignRight:=True)
        UiHelpers.AddColumn(g, "StatusText", "Status", 125)
    End Sub

    Private Sub GetRange(ByRef fromDate As DateTime?, ByRef toDate As DateTime?)
        Dim today = DateTime.Today
        toDate = today.AddDays(1)
        Select Case _range.SelectedIndex
            Case 0 : fromDate = today
            Case 1 : fromDate = today.AddDays(-6)
            Case 2 : fromDate = today.AddDays(-29)
            Case 3 : fromDate = New DateTime(today.Year, today.Month, 1)
            Case Else
                fromDate = Nothing
                toDate = Nothing
        End Select
    End Sub

    Protected Overrides Function BeginLoad() As Func(Of Action)
        Dim f As New SaleFilter With {.Search = _search.Text}
        Dim fromDate As DateTime?, toDate As DateTime?
        GetRange(fromDate, toDate)
        f.FromDate = fromDate
        f.ToDate = toDate
        Dim cashier = TryCast(_cashier.SelectedItem, LookupItem)
        If cashier IsNot Nothing AndAlso cashier.Id <> 0 Then f.CashierId = cashier.Id
        If _status.SelectedIndex = 1 Then f.Status = SaleStatus.Completed
        If _status.SelectedIndex = 2 Then f.Status = SaleStatus.Voided
        Dim needCashiers = Not _cashiersLoaded
        Dim current = SelectedItem(Of Sale)()
        Dim keep = If(_selectId <> 0, _selectId, If(current Is Nothing, 0, current.SaleId))
        _selectId = 0
        Dim rangeText = If(_range.SelectedIndex = 4, "All dates", If(_range.SelectedIndex = 0, "Today", If(_range.SelectedIndex = 3, "This month", "Last " & _range.SelectedItem)))

        Return Function()
                   Dim cashiers = If(needCashiers, _service.GetCashierLookups(), Nothing)
                   Dim list = _service.GetSales(f)
                   Return Sub()
                              If cashiers IsNot Nothing Then LoadCashiers(cashiers)
                              Card.SetList(list)
                              Dim done = list.Where(Function(s) Not s.IsVoided).ToList()
                              Dim voided = list.Count - done.Count
                              Card.Subtitle = rangeText & " · " & list.Count & " sale(s)" & If(list.Count >= 2000, " (first 2,000)", "") &
                                              " · completed " & UiHelpers.FormatPeso(done.Sum(Function(s) s.Total)) &
                                              If(voided > 0, " · " & voided & " voided", "")
                              If keep <> 0 Then SelectWhere(Of Sale)(Function(s) s.SaleId = keep)
                          End Sub
               End Function
    End Function

    Private Sub LoadCashiers(items As List(Of LookupItem))
        _cashiersLoaded = True
        Dim all As New List(Of Object) From {AllCashiers}
        all.AddRange(items)
        WithoutReload(Sub() _cashier.SetItems(all))
    End Sub

    Protected Overrides Sub OnSelectionChanged()
        Dim s = SelectedItem(Of Sale)()
        Dim has = s IsNot Nothing
        _btnDetails.Enabled = has
        _btnReprint.Enabled = has
        _btnVoid.Enabled = has AndAlso Not s.IsVoided AndAlso s.RefundTotal = 0D
        _btnReturn.Enabled = has AndAlso Not s.IsVoided AndAlso s.RefundTotal < s.Total
    End Sub

    Protected Overrides Sub OnRowActivated()
        OpenSelected()
    End Sub

    Private Sub OpenSelected()
        Dim s = SelectedItem(Of Sale)()
        If s Is Nothing Then Return
        _selectId = s.SaleId
        If frmSaleDetails.ShowFor(OwnerWindow, s.SaleId) AndAlso Not IsDisposed Then ReloadData(quiet:=True)
    End Sub

    Private Async Sub ReprintSelected()
        Dim s = SelectedItem(Of Sale)()
        If s Is Nothing Then Return
        Dim sale As Sale
        UseWaitCursor = True
        Try
            sale = Await Task.Run(Function() _service.GetSale(s.SaleId))
        Catch ex As Exception
            UseWaitCursor = False
            UiHelpers.ShowFailure("The sale could not be loaded.", ex)
            Return
        End Try
        UseWaitCursor = False
        If IsDisposed OrElse sale Is Nothing Then Return
        Try
            _service.LogReprint(sale)
            If ReceiptPrinter.Print(ReceiptPrinter.BuildSaleLines(sale, reprint:=True), ReceiptPrinter.DefaultPaperMm,
                                    "Receipt " & sale.InvoiceNo, OwnerWindow) Then
                UiHelpers.ShowInfo("The receipt of " & sale.InvoiceNo & " was sent to the printer.")
            End If
        Catch ex As Exception
            UiHelpers.ShowFailure("The receipt could not be printed.", ex)
        End Try
    End Sub

    Private Async Sub VoidSelected()
        Dim s = SelectedItem(Of Sale)()
        If s Is Nothing OrElse s.IsVoided Then Return
        Dim sale As Sale
        UseWaitCursor = True
        Try
            sale = Await Task.Run(Function() _service.GetSale(s.SaleId))
        Catch ex As Exception
            UseWaitCursor = False
            UiHelpers.ShowFailure("The sale could not be loaded.", ex)
            Return
        End Try
        UseWaitCursor = False
        If IsDisposed OrElse sale Is Nothing Then Return
        Using dlg As New frmVoidSale(_service, sale)
            If dlg.ShowDialog(OwnerWindow) <> DialogResult.OK Then Return
        End Using
        UiHelpers.ShowInfo(sale.InvoiceNo & " was voided. Every line went back to stock.")
        _selectId = sale.SaleId
        ReloadData(quiet:=True)
    End Sub

    Private Sub ReturnSelected()
        Dim s = SelectedItem(Of Sale)()
        If s Is Nothing Then Return
        ucReturns.RequestedInvoice = s.InvoiceNo
        If Not TryNavigate("pos.returns") Then ucReturns.RequestedInvoice = Nothing
    End Sub

    Private Sub ShowEndOfDay()
        Using dlg As New frmEndOfDay(_service)
            dlg.ShowDialog(OwnerWindow)
        End Using
    End Sub

End Class
