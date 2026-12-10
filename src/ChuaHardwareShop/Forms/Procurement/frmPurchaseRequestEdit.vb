Option Strict On
Option Explicit On

Imports System.Globalization

''' <summary>
''' A purchase request: new or Draft (editable: remarks and lines; "Save as draft" or "Submit for approval"),
''' or any other status (read-only view with who requested and who approved / rejected it).
''' </summary>
Public Class frmPurchaseRequestEdit
    Inherits DialogBase

    Private ReadOnly _service As ProcurementService
    Private ReadOnly _pr As PurchaseRequest
    Private ReadOnly _canEdit As Boolean
    Private ReadOnly _txtRemarks As ModernTextBox = NewTextBox("e.g. Restock for the Santos house project", 255)
    Private ReadOnly _lines As New DocumentLinesEditor(showCost:=False) With {.Dock = DockStyle.Fill}
    Private ReadOnly _total As New Label With {.Dock = DockStyle.Bottom, .Height = 26, .Font = Theme.FontBodySemibold, .ForeColor = Theme.TextSecondary,
                                              .UseMnemonic = False, .TextAlign = ContentAlignment.MiddleRight}
    Private _btnDraft As Button
    Private _submit As Boolean = True

    ''' <summary>The saved PR (after OK).</summary>
    Public Property Saved As PurchaseRequest

    Public Sub New(service As ProcurementService, pr As PurchaseRequest, products As IEnumerable(Of Product), canEdit As Boolean)
        MyBase.New(If(pr Is Nothing, "New purchase request", pr.PrNo),
                   Describe(pr), New Size(900, 640), If(canEdit, "Submit for approval", "Close"))
        _service = service
        _pr = pr
        _canEdit = canEdit

        Dim grid = AddFieldGrid(1, 1)
        AddField(grid, If(canEdit, "Remarks (why these items are needed)", "Remarks"), _txtRemarks, 0, 0)
        Dim host As New Panel With {.Dock = DockStyle.Fill, .BackColor = Theme.Card, .Padding = New Padding(4, 4, 4, 0)}
        host.Controls.Add(_lines)
        host.Controls.Add(_total)
        Body.Controls.Add(host)
        host.BringToFront()

        _lines.SetProducts(products)
        If pr IsNot Nothing Then
            _txtRemarks.Text = If(pr.Remarks, "")
            For Each i In pr.Items
                _lines.AddLine(New DocumentLine With {
                    .ProductId = i.ProductId, .ProductName = i.ProductName, .Sku = i.Sku, .Unit = i.Unit,
                    .StockQty = i.StockNow, .Qty = i.QtyRequested, .UnitCost = i.CostPrice
                })
            Next
        End If
        _lines.IsReadOnly = Not canEdit
        _txtRemarks.Enabled = canEdit
        If canEdit Then
            _btnDraft = AddFooterButton("Save as draft")
            AddHandler _btnDraft.Click, Sub(s, e)
                                            _submit = False
                                            SaveButton.PerformClick()
                                        End Sub
        Else
            CloseButton.Visible = False
        End If
        AddHandler _lines.LinesChanged, Sub(s, e) UpdateTotal()
        UpdateTotal()
    End Sub

    Private Shared Function Describe(pr As PurchaseRequest) As String
        If pr Is Nothing Then Return "Manual request. Submit it for Admin approval; approved requests become purchase orders."
        Dim text = pr.StatusText & "  ·  " & pr.SourceText & "  ·  requested by " & pr.RequestedByName & " on " &
                   pr.CreatedAt.ToString("MMM d, yyyy h:mm tt", CultureInfo.InvariantCulture)
        If pr.ApprovedByName IsNot Nothing Then text &= "  ·  " & If(pr.Status = ProcurementStatus.PrRejected, "rejected", "approved") & " by " & pr.ApprovedByName
        If pr.PoNos IsNot Nothing Then text &= "  ·  " & pr.PoNos
        Return text
    End Function

    Protected Overrides Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        If _canEdit Then _lines.FocusPicker()
    End Sub

    Private Sub UpdateTotal()
        Dim value = _lines.Lines.Sum(Function(l) l.LineTotal)
        _total.Text = _lines.Lines.Count & " item(s)  ·  estimated " & UiHelpers.FormatPeso(value) & " at current cost"
    End Sub

    Protected Overrides Function PrepareSave() As Action
        Dim submit = _submit
        _submit = True
        If Not _canEdit Then Return Sub()
                                    End Sub
        If Not _lines.CommitEdits() Then Return Nothing
        If _lines.Lines.Count = 0 Then
            ErrorText = "Add at least one product."
            _lines.FocusPicker()
            Return Nothing
        End If
        If submit AndAlso Not UiHelpers.Confirm("Submit this request (" & _lines.Lines.Count & " item(s)) for Admin approval?" & Environment.NewLine &
                                                "It can no longer be edited after that.") Then Return Nothing
        Dim prId = If(_pr Is Nothing, 0, _pr.PrId)
        Dim remarks = _txtRemarks.Text
        Dim requests = _lines.Lines.Select(Function(l) New PrLineRequest With {.ProductId = l.ProductId, .Qty = l.Qty}).ToList()
        Return Sub() Saved = _service.SavePurchaseRequest(prId, remarks, requests, submit)
    End Function

End Class
