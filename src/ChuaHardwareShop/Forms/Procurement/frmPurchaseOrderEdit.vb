Option Strict On
Option Explicit On

Imports System.Globalization

''' <summary>
''' A purchase order. New or Draft: supplier, expected delivery and lines with unit costs ("Save as draft" or
''' "Submit for approval"); a new line's cost defaults to the last cost delivered by the supplier. Any other status:
''' read-only view with received and damaged quantities, and Print when the PO is approved.
''' </summary>
Public Class frmPurchaseOrderEdit
    Inherits DialogBase

    Private ReadOnly _service As ProcurementService
    Private ReadOnly _po As PurchaseOrder
    Private ReadOnly _canEdit As Boolean
    Private ReadOnly _cboSupplier As New ModernComboBox With {.Searchable = True}
    Private ReadOnly _dtExpected As New DateTimePicker With {.Format = DateTimePickerFormat.Custom, .CustomFormat = "MMM d, yyyy", .ShowCheckBox = True,
                                                             .Font = Theme.FontInput, .Height = 44}
    Private ReadOnly _lines As DocumentLinesEditor
    Private ReadOnly _total As New Label With {.Dock = DockStyle.Bottom, .Height = 30, .Font = New Font(Theme.SemiboldFamilyName, 12.0F),
                                              .UseMnemonic = False, .TextAlign = ContentAlignment.MiddleRight}
    Private _lastCosts As New Dictionary(Of Integer, Decimal)
    Private _costVersion As Integer
    Private _submit As Boolean = True

    ''' <summary>The saved PO (after OK).</summary>
    Public Property Saved As PurchaseOrder

    ''' <summary>True when something was changed from the view (reserved; printing changes nothing).</summary>
    Public Property Changed As Boolean

    Public Sub New(service As ProcurementService, po As PurchaseOrder, products As IEnumerable(Of Product), suppliers As IEnumerable(Of LookupItem),
                   canEdit As Boolean)
        MyBase.New(If(po Is Nothing, "New purchase order", po.PoNo), Describe(po), New Size(960, 680),
                   If(canEdit, "Submit for approval", "Close"))
        _service = service
        _po = po
        _canEdit = canEdit
        _lines = New DocumentLinesEditor(showCost:=True, showReceived:=Not canEdit AndAlso po IsNot Nothing) With {.Dock = DockStyle.Fill}

        Dim grid = AddFieldGrid(2, 1)
        AddField(grid, "Supplier", _cboSupplier, 0, 0)
        AddField(grid, "Expected delivery (optional)", _dtExpected, 1, 0)
        Dim host As New Panel With {.Dock = DockStyle.Fill, .BackColor = Theme.Card, .Padding = New Padding(4, 4, 4, 0)}
        host.Controls.Add(_lines)
        host.Controls.Add(_total)
        Body.Controls.Add(host)
        host.BringToFront()

        _cboSupplier.SetItems(If(suppliers, Enumerable.Empty(Of LookupItem)()).ToList(), -1)
        _lines.SetProducts(products)
        _lines.CostLookup = Function(p) If(_lastCosts.ContainsKey(p.ProductId), _lastCosts(p.ProductId), p.CostPrice)
        _dtExpected.Value = DateTime.Today.AddDays(3)
        _dtExpected.Checked = False

        If po IsNot Nothing Then
            _cboSupplier.SelectWhere(Function(o) DirectCast(o, LookupItem).Id = po.SupplierId)
            If po.ExpectedDate.HasValue Then
                If po.ExpectedDate.Value < _dtExpected.MinDate Then _dtExpected.MinDate = po.ExpectedDate.Value
                _dtExpected.Value = po.ExpectedDate.Value
                _dtExpected.Checked = True
            End If
            For Each i In po.Items
                _lines.AddLine(New DocumentLine With {
                    .ProductId = i.ProductId, .ProductName = i.ProductName, .Sku = i.Sku, .Unit = i.Unit,
                    .Qty = i.QtyOrdered, .UnitCost = i.UnitCost, .QtyReceived = i.QtyReceived, .QtyDamaged = i.QtyDamaged
                })
            Next
            ' Stock now, from the picker list (view and draft alike).
            Dim stock = If(products, Enumerable.Empty(Of Product)()).ToDictionary(Function(p) p.ProductId, Function(p) p.StockQty)
            For Each l In _lines.Lines
                If stock.ContainsKey(l.ProductId) Then l.StockQty = stock(l.ProductId)
            Next
        End If

        _lines.IsReadOnly = Not canEdit
        _cboSupplier.Enabled = canEdit
        _dtExpected.Enabled = canEdit
        If canEdit Then
            _dtExpected.MinDate = DateTime.Today
            Dim btnDraft = AddFooterButton("Save as draft")
            AddHandler btnDraft.Click, Sub(s, e)
                                           _submit = False
                                           SaveButton.PerformClick()
                                       End Sub
            AddHandler _cboSupplier.SelectedIndexChanged, Sub(s, e) LoadCosts(askToApply:=True)
            If po IsNot Nothing Then LoadCosts(askToApply:=False)
        Else
            CloseButton.Visible = False
            If po IsNot Nothing AndAlso po.CanPrint Then
                Dim btnPrint = AddFooterButton("Print PO")
                AddHandler btnPrint.Click, Sub(s, e) PrintPo()
            End If
        End If
        AddHandler _lines.LinesChanged, Sub(s, e) UpdateTotal()
        UpdateTotal()
    End Sub

    Private Shared Function Describe(po As PurchaseOrder) As String
        If po Is Nothing Then Return "Order directly from a supplier. An Admin approves it before it is printed and received."
        Dim text = po.StatusText & "  ·  ordered " & po.OrderDate.ToString("MMM d, yyyy", CultureInfo.InvariantCulture) & " by " & po.CreatedByName
        If po.ApprovedByName IsNot Nothing Then text &= "  ·  approved by " & po.ApprovedByName
        If po.PrNo IsNot Nothing Then text &= "  ·  from " & po.PrNo
        If po.SupplierTerms IsNot Nothing Then text &= "  ·  terms " & po.SupplierTerms
        Return text
    End Function

    Protected Overrides Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        If Not _canEdit Then Return
        If _cboSupplier.SelectedItem Is Nothing Then _cboSupplier.Focus() Else _lines.FocusPicker()
    End Sub

    Private ReadOnly Property SupplierId As Integer
        Get
            Dim item = TryCast(_cboSupplier.SelectedItem, LookupItem)
            Return If(item Is Nothing, 0, item.Id)
        End Get
    End Property

    ''' <summary>Loads the supplier's last delivered costs; offers to apply them to the lines already added.</summary>
    Private Async Sub LoadCosts(askToApply As Boolean)
        Dim id = SupplierId
        _costVersion += 1
        Dim version = _costVersion
        If id = 0 Then
            _lastCosts = New Dictionary(Of Integer, Decimal)
            Return
        End If
        Dim costs As Dictionary(Of Integer, Decimal)
        Try
            costs = Await Task.Run(Function() _service.GetLastCosts(id))
        Catch ex As Exception
            Return      ' defaults fall back to the product cost
        End Try
        If IsDisposed OrElse version <> _costVersion Then Return
        _lastCosts = costs
        Dim affected = _lines.Lines.Where(Function(l) costs.ContainsKey(l.ProductId) AndAlso costs(l.ProductId) <> l.UnitCost).ToList()
        If askToApply AndAlso affected.Count > 0 AndAlso
           UiHelpers.Confirm("Use this supplier's last delivered cost for " & affected.Count & " line(s) already on the order?") Then
            _lines.RefreshCosts(Function(pid) If(costs.ContainsKey(pid), costs(pid), CType(Nothing, Decimal?)))
        End If
    End Sub

    Private Sub UpdateTotal()
        Dim total = _lines.Lines.Sum(Function(l) l.LineTotal)
        _total.ForeColor = Theme.Current.Accent
        _total.Text = _lines.Lines.Count & " line(s)   ·   Total " & UiHelpers.FormatPeso(total)
    End Sub

    Private Sub PrintPo()
        Try
            _service.LogPrint(_po)
            PurchaseOrderPrinter.ShowPreview(_po, Me)
        Catch ex As Exception
            UiHelpers.ShowFailure("The purchase order could not be printed.", ex)
        End Try
    End Sub

    Protected Overrides Function PrepareSave() As Action
        Dim submit = _submit
        _submit = True
        If Not _canEdit Then Return Sub()
                                    End Sub
        If Not _lines.CommitEdits() Then Return Nothing
        Dim supplier = SupplierId
        If supplier = 0 Then
            ErrorText = "Pick the supplier from the list."
            _cboSupplier.Focus()
            Return Nothing
        End If
        If _lines.Lines.Count = 0 Then
            ErrorText = "Add at least one product."
            _lines.FocusPicker()
            Return Nothing
        End If
        Dim total = _lines.Lines.Sum(Function(l) l.LineTotal)
        If submit AndAlso Not UiHelpers.Confirm("Submit this order (" & _lines.Lines.Count & " line(s), " & UiHelpers.FormatPeso(total) & ") for Admin approval?" &
                                                Environment.NewLine & "It can no longer be edited after that.") Then Return Nothing
        Dim poId = If(_po Is Nothing, 0, _po.PoId)
        Dim expected As DateTime? = If(_dtExpected.Checked, _dtExpected.Value.Date, CType(Nothing, DateTime?))
        Dim requests = _lines.Lines.Select(Function(l) New PoLineRequest With {.ProductId = l.ProductId, .Qty = l.Qty, .UnitCost = l.UnitCost}).ToList()
        Return Sub() Saved = _service.SavePurchaseOrder(poId, supplier, expected, requests, submit)
    End Function

End Class
