Option Strict On
Option Explicit On

''' <summary>Add or edit a supplier: name, contact person, phone, e-mail, address and payment terms.</summary>
Public Class frmSupplierEdit
    Inherits DialogBase

    Private ReadOnly _service As ProcurementService
    Private ReadOnly _supplierId As Integer
    Private ReadOnly _txtName As ModernTextBox = NewTextBox("e.g. Cagayan Valley Builders Supply", 150)
    Private ReadOnly _txtContact As ModernTextBox = NewTextBox("Contact person", 100)
    Private ReadOnly _txtPhone As ModernTextBox = NewTextBox("0917 555 0101", 30)
    Private ReadOnly _txtEmail As ModernTextBox = NewTextBox("orders@supplier.com", 100)
    Private ReadOnly _txtAddress As ModernTextBox = NewTextBox("Street, town, province", 255)
    Private ReadOnly _cboTerms As New ModernComboBox With {.Searchable = True}

    ''' <summary>The saved supplier's id (after OK).</summary>
    Public Property SavedId As Integer

    Public Sub New(service As ProcurementService, supplier As Supplier)
        MyBase.New(If(supplier Is Nothing, "Add supplier", "Edit supplier"),
                   If(supplier Is Nothing, "Suppliers appear in purchase orders, receiving and supplier returns.", supplier.Name),
                   New Size(640, 520), "Save supplier")
        _service = service
        _supplierId = If(supplier Is Nothing, 0, supplier.SupplierId)

        Dim grid = AddFieldGrid(2, 4)
        AddField(grid, "Supplier name", _txtName, 0, 0, 2)
        AddField(grid, "Contact person", _txtContact, 0, 1)
        AddField(grid, "Phone", _txtPhone, 1, 1)
        AddField(grid, "E-mail", _txtEmail, 0, 2)
        AddField(grid, "Payment terms", _cboTerms, 1, 2)
        AddField(grid, "Address", _txtAddress, 0, 3, 2)
        AddNote("Terms are free text: pick one or type your own (e.g. ""45 days"").", 34)

        _cboTerms.SetItems(New String() {"COD", "7 days", "15 days", "30 days", "60 days"}, -1)
        If supplier IsNot Nothing Then
            _txtName.Text = supplier.Name
            _txtContact.Text = If(supplier.ContactPerson, "")
            _txtPhone.Text = If(supplier.Phone, "")
            _txtEmail.Text = If(supplier.Email, "")
            _txtAddress.Text = If(supplier.Address, "")
            _cboTerms.ComboBox.Text = If(supplier.Terms, "")
        End If
    End Sub

    Protected Overrides Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        _txtName.Focus()
    End Sub

    Protected Overrides Function PrepareSave() As Action
        If _txtName.Text.Trim().Length = 0 Then
            ErrorText = "Enter the supplier name."
            _txtName.Focus()
            Return Nothing
        End If
        Dim s As New Supplier With {
            .SupplierId = _supplierId,
            .Name = _txtName.Text,
            .ContactPerson = _txtContact.Text,
            .Phone = _txtPhone.Text,
            .Email = _txtEmail.Text,
            .Address = _txtAddress.Text,
            .Terms = _cboTerms.ComboBox.Text
        }
        Return Sub() SavedId = _service.SaveSupplier(s)
    End Function

End Class
