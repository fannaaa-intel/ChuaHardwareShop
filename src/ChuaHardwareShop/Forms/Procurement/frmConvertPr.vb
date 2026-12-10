Option Strict On
Option Explicit On

''' <summary>
''' Convert an approved PR into purchase orders (Plan.md section 5, link 5): shows how the lines split by preferred
''' supplier and the cost each will be ordered at; lines without an (active) preferred supplier go to the supplier
''' picked here. One PO is created per supplier and the PR becomes Converted.
''' </summary>
Public Class frmConvertPr
    Inherits DialogBase

    Private ReadOnly _service As ProcurementService
    Private ReadOnly _pr As PurchaseRequest
    Private ReadOnly _grid As New DataGridView With {.Dock = DockStyle.Fill, .ReadOnly = True}
    Private ReadOnly _cboFallback As New ModernComboBox With {.Searchable = True}
    Private ReadOnly _dtExpected As New DateTimePicker With {.Format = DateTimePickerFormat.Custom, .CustomFormat = "MMM d, yyyy", .ShowCheckBox = True,
                                                             .Font = Theme.FontInput, .Height = 44}
    Private ReadOnly _chkSubmit As New CheckBox With {.Text = "Send the new POs for Admin approval now", .Checked = True, .AutoSize = True,
                                                      .Font = Theme.FontBody, .ForeColor = Theme.Ink, .Margin = New Padding(0, 14, 0, 0)}
    Private ReadOnly _summary As New Label With {.Dock = DockStyle.Bottom, .Height = 40, .Font = Theme.FontBody, .ForeColor = Theme.TextSecondary,
                                                .UseMnemonic = False, .TextAlign = ContentAlignment.MiddleLeft, .AutoEllipsis = True}
    Private _preview As List(Of ConvertPreviewLine)
    Private _previewVersion As Integer

    ''' <summary>The POs that were created (after OK).</summary>
    Public Property Result As ConvertResult

    Public Sub New(service As ProcurementService, pr As PurchaseRequest, preview As List(Of ConvertPreviewLine), suppliers As List(Of LookupItem))
        MyBase.New("Convert " & pr.PrNo & " to purchase orders",
                   "One PO per supplier. Costs: the last delivered cost from that supplier, else the product cost. Review them on each PO.",
                   New Size(940, 640), "Create purchase orders")
        _service = service
        _pr = pr
        _preview = preview

        Dim grid = AddFieldGrid(3, 1)
        AddField(grid, "Supplier for lines without one", _cboFallback, 0, 0)
        AddField(grid, "Expected delivery (optional)", _dtExpected, 1, 0)
        Dim submitCell As New Panel With {.Dock = DockStyle.Fill, .BackColor = Theme.Card, .Padding = New Padding(8, 20, 0, 0)}
        submitCell.Controls.Add(_chkSubmit)
        grid.Controls.Add(submitCell, 2, 0)

        Dim host As New Panel With {.Dock = DockStyle.Fill, .BackColor = Theme.Card, .Padding = New Padding(4, 4, 4, 0)}
        host.Controls.Add(_grid)
        host.Controls.Add(_summary)
        Body.Controls.Add(host)
        host.BringToFront()

        UiHelpers.StyleGrid(_grid, AppModule.Procurement)
        _grid.AutoGenerateColumns = False
        UiHelpers.CompactGrid(_grid)
        UiHelpers.AddColumn(_grid, "SupplierText", "Supplier (PO)", 190)
        UiHelpers.AddColumn(_grid, "ProductName", "Product", 220)
        UiHelpers.AddColumn(_grid, "Qty", "Qty", 60, "qty", alignRight:=True)
        UiHelpers.AddColumn(_grid, "Unit", "Unit", 45)
        UiHelpers.AddColumn(_grid, "UnitCost", "Unit cost", 80, "peso", alignRight:=True)
        UiHelpers.AddColumn(_grid, "LineTotal", "Amount", 90, "peso", alignRight:=True)
        UiHelpers.AddColumn(_grid, "CostSource", "Cost from", 150)
        AddHandler _grid.CellFormatting,
            Sub(s, e)
                If e.RowIndex < 0 OrElse e.RowIndex >= _preview.Count Then Return
                If Not _preview(e.RowIndex).SupplierId.HasValue Then
                    e.CellStyle.ForeColor = Theme.Danger
                    e.CellStyle.SelectionForeColor = Theme.Danger
                End If
            End Sub

        Dim items As New List(Of LookupItem) From {New LookupItem(0, "(none)")}
        items.AddRange(suppliers)
        _cboFallback.SetItems(items, 0)
        _dtExpected.Value = DateTime.Today.AddDays(3)
        _dtExpected.MinDate = DateTime.Today
        _dtExpected.Checked = False
        AddHandler _cboFallback.SelectedIndexChanged, Sub(s, e) RefreshPreview()
        ShowPreview()
    End Sub

    Private ReadOnly Property FallbackId As Integer?
        Get
            Dim item = TryCast(_cboFallback.SelectedItem, LookupItem)
            Return If(item Is Nothing OrElse item.Id = 0, CType(Nothing, Integer?), item.Id)
        End Get
    End Property

    Private Async Sub RefreshPreview()
        _previewVersion += 1
        Dim version = _previewVersion
        Dim fallback = FallbackId
        Try
            Dim lines = Await Task.Run(Function() _service.PreviewConversion(_pr.PrId, fallback))
            If IsDisposed OrElse version <> _previewVersion Then Return
            _preview = lines
            ShowPreview()
        Catch ex As Exception
            If IsDisposed Then Return
            ErrorText = If(TypeOf ex Is BusinessRuleException, ex.Message, "The preview could not be refreshed: " & ex.Message)
        End Try
    End Sub

    Private Sub ShowPreview()
        _grid.DataSource = Nothing
        _grid.DataSource = _preview
        _grid.ClearSelection()
        Dim missing = _preview.Where(Function(l) Not l.SupplierId.HasValue).Count()
        Dim groups = _preview.Where(Function(l) l.SupplierId.HasValue).Select(Function(l) l.SupplierId.Value).Distinct().Count()
        _summary.ForeColor = If(missing > 0, Theme.Danger, Theme.TextSecondary)
        _summary.Text = If(missing > 0,
                           missing & " line(s) have no active preferred supplier (red). Pick a supplier for them above.",
                           groups & " purchase order(s) will be created  ·  total " & UiHelpers.FormatPeso(_preview.Sum(Function(l) l.LineTotal)))
        SaveButton.Enabled = missing = 0
    End Sub

    Protected Overrides Function PrepareSave() As Action
        If _preview.Any(Function(l) Not l.SupplierId.HasValue) Then
            ErrorText = "Pick a supplier for the lines without one."
            _cboFallback.Focus()
            Return Nothing
        End If
        Dim prId = _pr.PrId
        Dim fallback = FallbackId
        Dim expected As DateTime? = If(_dtExpected.Checked, _dtExpected.Value.Date, CType(Nothing, DateTime?))
        Dim submit = _chkSubmit.Checked
        Return Sub() Result = _service.ConvertToPurchaseOrders(prId, fallback, expected, submit)
    End Function

End Class
