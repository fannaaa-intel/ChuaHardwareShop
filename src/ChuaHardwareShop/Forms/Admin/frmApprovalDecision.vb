Option Strict On
Option Explicit On

''' <summary>
''' Approve or reject one PR, PO or stock adjustment: shows its facts and lines, takes remarks (optional to approve,
''' required to reject) and runs the decision through <see cref="AdminService"/>. "Reject instead" / "Approve instead"
''' switches the decision without closing the dialog.
''' </summary>
Public Class frmApprovalDecision
    Inherits DialogBase

    Private ReadOnly _service As AdminService
    Private ReadOnly _details As ApprovalDetails
    Private ReadOnly _txtRemarks As ModernTextBox = NewTextBox("", 200)
    Private ReadOnly _remarksCaption As New Label With {
        .Dock = DockStyle.Top, .Height = 22, .Font = Theme.FontLabelSemibold, .ForeColor = Theme.TextSecondary,
        .UseMnemonic = False, .Padding = New Padding(6, 4, 0, 0), .BackColor = Theme.Card
    }
    Private ReadOnly _switch As Button
    Private _approve As Boolean

    ''' <summary>True when the item was approved (False = rejected); valid after DialogResult.OK.</summary>
    Public ReadOnly Property Approved As Boolean
        Get
            Return _approve
        End Get
    End Property

    Public Sub New(service As AdminService, details As ApprovalDetails, approve As Boolean)
        MyBase.New(If(approve, "Approve ", "Reject ") & details.Item.DocumentNo, details.Item.Subject, New Size(760, 600),
                   If(approve, "Approve", "Reject"))
        _service = service
        EnterKey = DialogEnterKey.Save
        _details = details

        ' Docked top to bottom: facts, warning, lines (fill), remarks. The first control added docks last.
        Dim facts = BuildFacts()
        Dim warning As New Label With {
            .Dock = DockStyle.Top, .Text = details.Warning, .Visible = details.Warning.Length > 0, .Height = 40,
            .Font = Theme.FontLabelSemibold, .ForeColor = Theme.Danger, .BackColor = Theme.Card, .UseMnemonic = False,
            .Padding = New Padding(6, 6, 6, 0)
        }
        Dim remarksPanel As New Panel With {.Dock = DockStyle.Bottom, .Height = 80, .BackColor = Theme.Card, .Padding = New Padding(4, 6, 4, 0)}
        _txtRemarks.Dock = DockStyle.Top
        remarksPanel.Controls.Add(_txtRemarks)
        remarksPanel.Controls.Add(_remarksCaption)

        If details.Lines.Count > 0 Then
            Body.Controls.Add(BuildLines())
        Else
            Body.Controls.Add(New Panel With {.Dock = DockStyle.Fill, .BackColor = Theme.Card})
        End If
        Body.Controls.Add(remarksPanel)
        Body.Controls.Add(warning)
        Body.Controls.Add(facts)

        _switch = AddFooterButton(If(approve, "Reject instead", "Approve instead"))
        AddHandler _switch.Click, Sub(s, e) SetMode(Not _approve)
        SetMode(approve)
    End Sub

    Private Function BuildFacts() As TableLayoutPanel
        Dim grid As New TableLayoutPanel With {
            .Dock = DockStyle.Top, .ColumnCount = 4, .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink,
            .BackColor = Theme.Card, .Padding = New Padding(4, 0, 4, 8)
        }
        grid.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 110))
        grid.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 50))
        grid.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 110))
        grid.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 50))
        Dim i = 0
        For Each f In _details.Facts
            Dim col = (i Mod 2) * 2
            Dim row = i \ 2
            Dim wide = f.Key = "Remarks" OrElse f.Key = "Reason" OrElse f.Key = "Product" OrElse f.Key = "Supplier"
            If wide AndAlso col = 2 Then
                i += 1
                col = 0
                row = i \ 2
            End If
            grid.Controls.Add(FactLabel(f.Key, Theme.Muted, Theme.FontLabel), col, row)
            Dim value = FactLabel(f.Value, Theme.Ink, Theme.FontBodySemibold)
            grid.Controls.Add(value, col + 1, row)
            If wide Then
                grid.SetColumnSpan(value, 3)
                i += 1
            End If
            i += 1
        Next
        Return grid
    End Function

    Private Shared Function FactLabel(text As String, color As Color, font As Font) As Label
        Return New Label With {
            .Text = text, .AutoSize = True, .MaximumSize = New Size(560, 0), .Font = font, .ForeColor = color,
            .UseMnemonic = False, .Margin = New Padding(2, 4, 6, 4), .BackColor = Theme.Card
        }
    End Function

    Private Function BuildLines() As Control
        Dim grid As New DataGridView With {.Dock = DockStyle.Fill, .AutoGenerateColumns = False, .ReadOnly = True}
        UiHelpers.StyleGrid(grid, AppModule.Admin)
        UiHelpers.CompactGrid(grid)
        grid.RowHeadersVisible = False
        grid.AllowUserToAddRows = False
        grid.AllowUserToResizeRows = False
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
        UiHelpers.AddColumn(grid, "Product", "Product", 230)
        UiHelpers.AddColumn(grid, "Qty", "Qty", 70, alignRight:=True)
        UiHelpers.AddColumn(grid, "Detail", "", 170)
        UiHelpers.AddColumn(grid, "Amount", "Amount", 90, alignRight:=True)
        grid.DataSource = _details.Lines
        Dim holder As New Panel With {.Dock = DockStyle.Fill, .BackColor = Theme.Card, .Padding = New Padding(4, 0, 4, 4)}
        holder.Controls.Add(grid)
        Return holder
    End Function

    Private Sub SetMode(approve As Boolean)
        _approve = approve
        Dim verb = If(approve, "Approve", "Reject")
        TitleText = verb & " " & _details.Item.DocumentNo
        SaveText = verb
        If approve Then UiHelpers.StyleAccentButton(SaveButton, AppModule.Admin) Else UiHelpers.StyleDangerButton(SaveButton)
        _switch.Text = If(approve, "Reject instead", "Approve instead")
        _remarksCaption.Text = If(approve, "Remarks (optional)", "Reason for rejecting (required)")
        _txtRemarks.PlaceholderText = If(approve, "e.g. ""OK, order before Friday""", RejectHint())
        ErrorText = ""
        SaveButton.Enabled = Not (approve AndAlso _details.Warning.Length > 0)
    End Sub

    Private Function RejectHint() As String
        Select Case _details.Item.Kind
            Case ApprovalKind.PurchaseOrder : Return "Why? The PO goes back to Draft for Procurement to fix."
            Case ApprovalKind.PurchaseRequest : Return "Why? The request is closed as Rejected."
            Case Else : Return "Why? Stock does not change."
        End Select
    End Function

    Protected Overrides Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        _txtRemarks.Focus()
    End Sub

    Protected Overrides Function PrepareSave() As Action
        Dim remarks = _txtRemarks.Text.Trim()
        Dim item = _details.Item
        If Not _approve AndAlso remarks.Length = 0 Then
            ErrorText = "Enter the reason for rejecting."
            _txtRemarks.Focus()
            Return Nothing
        End If
        If _approve Then Return Sub() _service.Approve(item.Kind, item.Id, remarks)
        Return Sub() _service.Reject(item.Kind, item.Id, remarks)
    End Function

End Class
