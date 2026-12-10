Option Strict On
Option Explicit On

''' <summary>
''' Void a sale (Plan.md section 5, link 2): needs an Admin PIN and a reason. Every line goes back to stock
''' (VOID movement). A wrong PIN is shown here; too many wrong PINs lock PIN checks for a minute.
''' </summary>
Public Class frmVoidSale
    Inherits DialogBase

    Private ReadOnly _service As SalesService
    Private ReadOnly _sale As Sale
    Private ReadOnly _txtPin As ModernTextBox = NewTextBox("Admin PIN", 12)
    Private ReadOnly _txtReason As ModernTextBox = NewTextBox("e.g. Wrong items punched, customer cancelled", 200)

    ''' <summary>The voided sale (after OK).</summary>
    Public Property VoidedSale As Sale

    Public Sub New(service As SalesService, sale As Sale)
        MyBase.New("Void " & sale.InvoiceNo, sale.SaleDate.ToString("MMM d, yyyy h:mm tt", Globalization.CultureInfo.InvariantCulture) &
                   "  ·  " & sale.CashierName & "  ·  " & UiHelpers.FormatPeso(sale.Total), New Size(560, 400), "Void sale")
        _service = service
        _sale = sale
        EnterKey = DialogEnterKey.Custom   ' PIN -> reason -> void (EnterNext)
        _txtPin.IsPassword = True
        Dim grid = AddFieldGrid(1, 2)
        AddField(grid, "Admin PIN", _txtPin, 0, 0)
        AddField(grid, "Reason", _txtReason, 0, 1)
        Dim lines = sale.Items.Count
        AddNote("All " & lines & If(lines = 1, " line goes", " lines go") & " back to stock and the sale is marked Voided. " &
                "This cannot be undone. An Admin must type their PIN to approve.", 52)
        AddHandler _txtPin.KeyDown, AddressOf EnterNext
        AddHandler _txtReason.KeyDown, AddressOf EnterNext
    End Sub

    Protected Overrides Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        _txtPin.Focus()
    End Sub

    Private Sub EnterNext(sender As Object, e As KeyEventArgs)
        If e.KeyCode <> Keys.Enter Then Return
        e.SuppressKeyPress = True
        If sender Is _txtPin AndAlso _txtReason.Text.Trim().Length = 0 Then
            _txtReason.Focus()
        Else
            SaveButton.PerformClick()
        End If
    End Sub

    Protected Overrides Function PrepareSave() As Action
        Dim pin = _txtPin.Text
        Dim reason = _txtReason.Text.Trim()
        If pin.Trim().Length = 0 Then
            ErrorText = "Enter the Admin PIN."
            _txtPin.Focus()
            Return Nothing
        End If
        If reason.Length = 0 Then
            ErrorText = "Enter why the sale is voided."
            _txtReason.Focus()
            Return Nothing
        End If
        Dim id = _sale.SaleId
        Return Sub() VoidedSale = _service.VoidSale(id, pin, reason)
    End Function

    Protected Overrides Sub OnFormClosed(e As FormClosedEventArgs)
        _txtPin.Text = ""
        MyBase.OnFormClosed(e)
    End Sub

End Class
