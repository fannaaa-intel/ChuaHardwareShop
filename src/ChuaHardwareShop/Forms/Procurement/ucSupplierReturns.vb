Option Strict On
Option Explicit On

''' <summary>
''' Supplier returns (Plan.md 8.4 and section 5, link 7): damaged stock (damaged on arrival, in storage or returned by a
''' customer) goes back to the supplier. Each return gets an SRET number, the units leave the damaged count and the
''' damage record becomes "Returned to supplier".
''' </summary>
Public Class ucSupplierReturns
    Inherits ListPageBase

    Private Shared ReadOnly RangeFilters As String() = {"Last 30 days", "Last 90 days", "This year", "All"}

    Private ReadOnly _service As New ProcurementService()
    Private ReadOnly _search As ModernTextBox
    Private ReadOnly _range As ModernComboBox
    Private ReadOnly _btnNew As Button
    Private _selectId As Integer

    Public Sub New()
        _search = AddSearch("Search SRET no., product, supplier or reason", 300)
        _range = AddFilter(160, RangeFilters)
        _btnNew = AddButton("Return damaged stock", True, AddressOf NewReturn)

        Card.Title = "Supplier returns"
        Card.BadgeColumn = "StatusText"
        Card.BadgeKindResolver = AddressOf ProcurementStatus.BadgeKindFor
        Card.EmptyMessage = "No supplier returns in this period."
        Dim g = Card.Grid
        UiHelpers.CompactGrid(g)
        UiHelpers.AddColumn(g, "SretNo", "Return", 125)
        UiHelpers.AddColumn(g, "CreatedAt", "Date", 95, "MMM d, yyyy")
        UiHelpers.AddColumn(g, "SupplierName", "Supplier", 165)
        UiHelpers.AddColumn(g, "ProductName", "Product", 180)
        UiHelpers.AddColumn(g, "QtyText", "Qty", 65, alignRight:=True)
        UiHelpers.AddColumn(g, "Value", "Value (cost)", 88, "peso", alignRight:=True)
        UiHelpers.AddColumn(g, "DamageText", "Damage record", 115)
        UiHelpers.AddColumn(g, "Reason", "Reason", 145)
        UiHelpers.AddColumn(g, "StatusText", "Status", 92)
    End Sub

    Protected Overrides Sub OnLoad(e As EventArgs)
        If ReadOnlyMode Then _btnNew.Visible = False
        MyBase.OnLoad(e)
    End Sub

    Private Function FromDate() As DateTime?
        Select Case _range.SelectedIndex
            Case 0 : Return DateTime.Today.AddDays(-29)
            Case 1 : Return DateTime.Today.AddDays(-89)
            Case 2 : Return New DateTime(DateTime.Today.Year, 1, 1)
            Case Else : Return Nothing
        End Select
    End Function

    Protected Overrides Function BeginLoad() As Func(Of Action)
        Dim search = _search.Text
        Dim from = FromDate()
        Dim current = SelectedItem(Of SupplierReturnRow)()
        Dim keep = If(_selectId <> 0, _selectId, If(current Is Nothing, 0, current.SretId))
        _selectId = 0
        Return Function()
                   Dim list = _service.GetSupplierReturns(search, from)
                   Dim open = _service.GetReturnableDamage()
                   Return Sub()
                              Card.SetList(list)
                              Card.Subtitle = list.Count & " return(s) · " & UiHelpers.FormatPeso(list.Sum(Function(r) r.Value)) & " at cost" &
                                              If(open.Count > 0, " · " & open.Count & " damage record(s) can still be returned (" &
                                                                 UiHelpers.FormatPeso(open.Sum(Function(d) d.LossValue)) & ")", "")
                              _btnNew.Enabled = open.Count > 0
                              If keep <> 0 Then SelectWhere(Of SupplierReturnRow)(Function(r) r.SretId = keep)
                          End Sub
               End Function
    End Function

    Protected Overrides Sub OnRowActivated()
        Dim r = SelectedItem(Of SupplierReturnRow)()
        If r Is Nothing Then Return
        UiHelpers.ShowInfo(r.SretNo & "  ·  " & r.CreatedAt.ToString("MMM d, yyyy h:mm tt", Globalization.CultureInfo.InvariantCulture) & " by " & r.CreatedByName &
                           Environment.NewLine & Environment.NewLine & "Supplier: " & r.SupplierName & Environment.NewLine &
                           "Product: " & r.ProductName & " · " & UiHelpers.FormatQty(r.Qty) & " " & r.Unit & " (" & UiHelpers.FormatPeso(r.Value) & " at cost)" &
                           Environment.NewLine & "Damage record: " & If(r.DamageText.Length = 0, "–", r.DamageText) &
                           Environment.NewLine & "Reason: " & If(r.Reason, "–"))
    End Sub

    Private Async Sub NewReturn()
        Dim damage As List(Of ReturnableDamage) = Nothing
        Dim suppliers As List(Of LookupItem) = Nothing
        UseWaitCursor = True
        Try
            Await Task.Run(Sub()
                               damage = _service.GetReturnableDamage()
                               suppliers = _service.GetSupplierLookups()
                           End Sub)
        Catch ex As Exception
            UseWaitCursor = False
            UiHelpers.ShowFailure("The damaged stock could not be loaded.", ex)
            Return
        End Try
        UseWaitCursor = False
        If IsDisposed Then Return
        If damage.Count = 0 Then
            UiHelpers.ShowInfo("There is no open damaged stock to return.")
            Return
        End If
        Using dlg As New frmSupplierReturnPick(_service, damage, suppliers)
            If dlg.ShowDialog(OwnerWindow) <> DialogResult.OK Then Return
            UiHelpers.ShowInfo("Supplier return " & dlg.SavedNo & " was created." & Environment.NewLine &
                               "The damage record is now ""Returned to supplier"".")
            ReloadData(quiet:=True)
        End Using
    End Sub

End Class
