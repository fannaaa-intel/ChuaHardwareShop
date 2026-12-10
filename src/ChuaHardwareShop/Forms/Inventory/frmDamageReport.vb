Option Strict On
Option Explicit On

''' <summary>
''' Report damage found in storage (Plan.md 8.3). The units leave sellable stock at once
''' (DAMAGED movement) and wait under Damaged stock to be written off or returned to the supplier.
''' </summary>
Public Class frmDamageReport
    Inherits DialogBase

    Private ReadOnly _service As InventoryService
    Private ReadOnly _cboProduct As New ModernComboBox With {.Searchable = True}
    Private ReadOnly _txtQty As ModernTextBox = NewTextBox("0", 16)
    Private ReadOnly _txtStock As ModernTextBox = NewTextBox("", 30)
    Private ReadOnly _txtReason As ModernTextBox = NewTextBox("e.g. Bags torn by forklift, cement hardened", 255)
    Private ReadOnly _note As Label

    ''' <summary>The id of the saved damage record (after OK).</summary>
    Public Property SavedId As Integer

    Public Sub New(service As InventoryService, products As IEnumerable(Of Product))
        MyBase.New("Report damaged stock", "Damaged units leave sellable stock now. Write them off or return them to the supplier later.",
                   New Size(620, 470), "Report damage")
        _service = service

        Dim grid = AddFieldGrid(2, 3)
        AddField(grid, "Product", _cboProduct, 0, 0, 2)
        AddField(grid, "Damaged quantity", _txtQty, 0, 1)
        AddField(grid, "Sellable stock", _txtStock, 1, 1)
        AddField(grid, "Reason", _txtReason, 0, 2, 2)
        _txtStock.Enabled = False
        _note = AddNote("", 48)

        _cboProduct.SetItems(If(products, Enumerable.Empty(Of Product)()).ToList(), -1)
        AddHandler _cboProduct.SelectedIndexChanged, Sub(s, e) UpdatePreview()
        AddHandler _txtQty.TextChanged, Sub(s, e) UpdatePreview()
        UpdatePreview()
    End Sub

    Protected Overrides Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        _cboProduct.Focus()
    End Sub

    Private Sub UpdatePreview()
        Dim p = TryCast(_cboProduct.SelectedItem, Product)
        If p Is Nothing Then
            _txtStock.Text = ""
            _note.ForeColor = Theme.Muted
            _note.Text = "Pick a product to see its stock."
            Return
        End If
        _txtStock.Text = p.StockText
        Dim qty As Decimal
        Dim text = "Sellable stock: " & p.StockText & If(p.DamagedQty > 0D, "   ·   already damaged: " & UiHelpers.FormatQty(p.DamagedQty) & " " & p.Unit, "")
        If UiHelpers.TryParseDecimal(_txtQty.Text, qty) AndAlso qty > 0D Then
            Dim after = p.StockQty - qty
            text &= Environment.NewLine & "After this report: " & UiHelpers.FormatQty(after) & " " & p.Unit & " sellable" &
                    If(after < 0D, " (below zero)", "")
            _note.ForeColor = If(after < 0D, Theme.Danger, Theme.Muted)
        Else
            _note.ForeColor = Theme.Muted
        End If
        _note.Text = text
    End Sub

    Protected Overrides Function PrepareSave() As Action
        Dim p = TryCast(_cboProduct.SelectedItem, Product)
        If p Is Nothing Then Return Fail("Pick the product from the list.", _cboProduct)
        Dim qty As Decimal
        If Not ReadDecimal(_txtQty, "Damaged quantity", qty) Then Return Nothing
        If qty = 0D Then Return Fail("Enter the damaged quantity.", _txtQty)
        Dim reason = _txtReason.Text.Trim()
        If reason.Length = 0 Then Return Fail("Enter what happened to the items.", _txtReason)
        Dim productId = p.ProductId
        Return Sub() SavedId = _service.ReportDamage(productId, qty, reason)
    End Function

    Private Function Fail(message As String, focusTarget As Control) As Action
        ErrorText = message
        focusTarget.Focus()
        Return Nothing
    End Function

End Class
