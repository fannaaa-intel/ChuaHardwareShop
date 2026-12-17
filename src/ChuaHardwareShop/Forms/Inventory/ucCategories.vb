Option Strict On
Option Explicit On

''' <summary>Categories (Plan.md 8.3): add, rename, deactivate / activate. Categories are never deleted.</summary>
Public Class ucCategories
    Inherits ListPageBase

    Private ReadOnly _service As New InventoryService()
    Private ReadOnly _search As ModernTextBox
    Private ReadOnly _show As ModernComboBox
    Private ReadOnly _btnToggle As Button
    Private ReadOnly _btnRename As Button
    Private ReadOnly _btnAdd As Button
    Private _selectId As Integer

    Public Sub New()
        _search = AddSearch("Search categories")
        _show = AddFilter(180, "Active only", "Include inactive")
        _btnToggle = AddButton("Deactivate", False, AddressOf ToggleActive)
        _btnRename = AddButton("Rename", False, AddressOf RenameSelected)
        _btnAdd = AddButton("Add category", True, AddressOf AddNew)

        Card.Title = "Categories"
        Card.BadgeColumn = "StatusText"
        Card.EmptyMessage = "No categories match. Add one with ""Add category""."
        Dim g = Card.Grid
        UiHelpers.AddColumn(g, "Name", "Category", 300)
        UiHelpers.AddColumn(g, "ProductCount", "Active products", 120, "#,##0", alignRight:=True)
        UiHelpers.AddColumn(g, "StatusText", "Status", 110)
        Card.Preview.Icon = Icons.Tag
        Card.Preview.Actions.Add(New PreviewAction("Rename", Sub(o) RenameSelected(), primary:=True, isAvailable:=Function(o) Not ReadOnlyMode))
    End Sub

    Protected Overrides Sub OnLoad(e As EventArgs)
        If ReadOnlyMode Then
            For Each b In {_btnToggle, _btnRename, _btnAdd}
                b.Visible = False
            Next
        End If
        MyBase.OnLoad(e)
    End Sub

    Protected Overrides Function BeginLoad() As Func(Of Action)
        Dim search = _search.Text
        Dim all = _show.SelectedIndex = 1
        Dim keep = If(_selectId <> 0, _selectId, If(SelectedItem(Of Category)() Is Nothing, 0, SelectedItem(Of Category)().CategoryId))
        _selectId = 0
        Return Function()
                   Dim list = _service.GetCategories(all, search)
                   Return Sub()
                              Card.SetList(list)
                              Card.Subtitle = list.Count & " categor" & If(list.Count = 1, "y", "ies") & " · " &
                                              list.Sum(Function(c) c.ProductCount) & " active products"
                              If keep <> 0 Then SelectWhere(Of Category)(Function(c) c.CategoryId = keep)
                          End Sub
               End Function
    End Function

    Protected Overrides Sub OnSelectionChanged()
        Dim c = SelectedItem(Of Category)()
        _btnRename.Enabled = c IsNot Nothing
        _btnToggle.Enabled = c IsNot Nothing
        _btnToggle.Text = If(c IsNot Nothing AndAlso Not c.IsActive, "Activate", "Deactivate")
    End Sub

    Private Sub AddNew()
        Using dlg As New frmCategoryEdit(_service)
            If dlg.ShowDialog(OwnerWindow) = DialogResult.OK Then
                _selectId = dlg.SavedId
                ReloadData(quiet:=True)
            End If
        End Using
    End Sub

    Private Sub RenameSelected()
        Dim c = SelectedItem(Of Category)()
        If c Is Nothing Then Return
        Using dlg As New frmCategoryEdit(_service, c)
            If dlg.ShowDialog(OwnerWindow) = DialogResult.OK Then
                _selectId = c.CategoryId
                ReloadData(quiet:=True)
            End If
        End Using
    End Sub

    Private Async Sub ToggleActive()
        Dim c = SelectedItem(Of Category)()
        If c Is Nothing Then Return
        Dim activate = Not c.IsActive
        If Not activate AndAlso Not UiHelpers.Confirm("Deactivate the category """ & c.Name & """?" & Environment.NewLine &
                                                      "It will no longer be offered for new products.") Then Return
        _selectId = c.CategoryId
        Await RunWriteAsync(Sub() _service.SetCategoryActive(c.CategoryId, activate), "The category was not changed.")
    End Sub

End Class
