Option Strict On
Option Explicit On

''' <summary>Add or rename a category.</summary>
Public Class frmCategoryEdit
    Inherits DialogBase

    Private ReadOnly _service As InventoryService
    Private ReadOnly _categoryId As Integer
    Private ReadOnly _txtName As ModernTextBox = NewTextBox("e.g. Roofing", 100)

    ''' <summary>The id of the saved category (after OK).</summary>
    Public Property SavedId As Integer

    Public Sub New(service As InventoryService, Optional category As Category = Nothing)
        MyBase.New(If(category Is Nothing, "Add category", "Rename category"),
                   If(category Is Nothing, "Group products so they are easy to find and report on.", "Products keep their category; only the name changes."),
                   New Size(460, 280), If(category Is Nothing, "Add category", "Save"))
        _service = service
        _categoryId = If(category Is Nothing, 0, category.CategoryId)
        Dim grid = AddFieldGrid(1, 1)
        AddField(grid, "Category name", _txtName, 0, 0)
        If category IsNot Nothing Then _txtName.Text = category.Name
        AcceptButton = SaveButton
    End Sub

    Protected Overrides Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        _txtName.Focus()
        _txtName.TextBox.SelectAll()
    End Sub

    Protected Overrides Function PrepareSave() As Action
        Dim name = _txtName.Text.Trim()
        If name.Length = 0 Then
            ErrorText = "Enter the category name."
            _txtName.Focus()
            Return Nothing
        End If
        Return Sub() SavedId = _service.SaveCategory(_categoryId, name)
    End Function

End Class
