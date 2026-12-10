Option Strict On
Option Explicit On

''' <summary>
''' One supplier's history: its purchase orders (with status badges), the last cost of every product it delivered
''' (price history) and the damaged units returned to it.
''' </summary>
Public Class frmSupplierHistory
    Inherits DialogBase

    Private ReadOnly _chips As New ChipGroup With {.Margin = New Padding(0, 6, 0, 0)}
    Private ReadOnly _orders As New DataGridView With {.Dock = DockStyle.Fill, .ReadOnly = True}
    Private ReadOnly _prices As New DataGridView With {.Dock = DockStyle.Fill, .ReadOnly = True, .Visible = False}
    Private ReadOnly _returns As New DataGridView With {.Dock = DockStyle.Fill, .ReadOnly = True, .Visible = False}

    Public Sub New(s As Supplier, orders As List(Of PurchaseOrder), prices As List(Of PriceHistoryRow), returns As List(Of SupplierReturnRow))
        MyBase.New(s.Name,
                   JoinParts(s.ContactPerson, s.Phone, s.Email, If(s.Terms Is Nothing, Nothing, "Terms: " & s.Terms)) &
                   If(s.IsActive, "", "  ·  INACTIVE"),
                   New Size(940, 640), "Close")
        CloseButton.Visible = False

        Dim summary As New Label With {
            .Dock = DockStyle.Top, .Height = 26, .Font = Theme.FontBody, .ForeColor = Theme.TextSecondary, .UseMnemonic = False,
            .Text = s.PoCount & " purchase order(s), " & s.OpenPoCount & " open  ·  " & UiHelpers.FormatPeso(s.TotalPurchased) &
                    " received in total" & If(s.LastOrderDate.HasValue, "  ·  last order " & s.LastOrderDate.Value.ToString("MMM d, yyyy", Globalization.CultureInfo.InvariantCulture), "") &
                    If(String.IsNullOrEmpty(s.Address), "", "  ·  " & s.Address),
            .AutoEllipsis = True, .Padding = New Padding(4, 0, 0, 0)
        }
        Dim chipRow As New FlowLayoutPanel With {.Dock = DockStyle.Top, .Height = 48, .BackColor = Theme.Card, .WrapContents = False}
        _chips.SetItems({"Purchase orders (" & orders.Count & ")", "Last costs (" & prices.Count & ")", "Returns (" & returns.Count & ")"})
        chipRow.Controls.Add(_chips)

        Dim host As New Panel With {.Dock = DockStyle.Fill, .BackColor = Theme.Card, .Padding = New Padding(4, 6, 4, 0)}
        host.Controls.Add(_orders)
        host.Controls.Add(_prices)
        host.Controls.Add(_returns)
        Body.Controls.Add(host)
        Body.Controls.Add(chipRow)
        Body.Controls.Add(summary)

        UiHelpers.StyleGrid(_orders, AppModule.Procurement)
        _orders.AutoGenerateColumns = False
        UiHelpers.CompactGrid(_orders)
        UiHelpers.AddColumn(_orders, "PoNo", "PO", 105)
        UiHelpers.AddColumn(_orders, "OrderDate", "Ordered", 95, "MMM d, yyyy")
        UiHelpers.AddColumn(_orders, "ExpectedDate", "Expected", 95, "MMM d, yyyy")
        UiHelpers.AddColumn(_orders, "PrNo", "From PR", 100)
        UiHelpers.AddColumn(_orders, "ItemCount", "Lines", 50, alignRight:=True)
        UiHelpers.AddColumn(_orders, "TotalAmount", "Total", 95, "peso", alignRight:=True)
        UiHelpers.AddColumn(_orders, "ReceivedText", "Received", 70, alignRight:=True)
        UiHelpers.AddColumn(_orders, "StatusText", "Status", 125)
        UiHelpers.UseBadgeColumn(_orders, "StatusText", AddressOf ProcurementStatus.BadgeKindFor)
        _orders.DataSource = orders

        UiHelpers.StyleGrid(_prices, AppModule.Procurement)
        _prices.AutoGenerateColumns = False
        UiHelpers.CompactGrid(_prices)
        UiHelpers.AddColumn(_prices, "ProductName", "Product", 220)
        UiHelpers.AddColumn(_prices, "Unit", "Unit", 45)
        UiHelpers.AddColumn(_prices, "LastCost", "Last cost", 85, "peso", alignRight:=True)
        UiHelpers.AddColumn(_prices, "ChangeText", "Change", 120, alignRight:=True)
        UiHelpers.AddColumn(_prices, "LastReceivedAt", "Last delivery", 100, "MMM d, yyyy")
        UiHelpers.AddColumn(_prices, "ReceiptCount", "Deliveries", 70, alignRight:=True)
        UiHelpers.AddColumn(_prices, "CurrentCost", "Cost now", 85, "peso", alignRight:=True)
        _prices.DataSource = prices
        ColorChange(_prices)

        UiHelpers.StyleGrid(_returns, AppModule.Procurement)
        _returns.AutoGenerateColumns = False
        UiHelpers.CompactGrid(_returns)
        UiHelpers.AddColumn(_returns, "SretNo", "Return", 110)
        UiHelpers.AddColumn(_returns, "CreatedAt", "Date", 95, "MMM d, yyyy")
        UiHelpers.AddColumn(_returns, "ProductName", "Product", 220)
        UiHelpers.AddColumn(_returns, "Qty", "Qty", 55, "qty", alignRight:=True)
        UiHelpers.AddColumn(_returns, "Unit", "Unit", 45)
        UiHelpers.AddColumn(_returns, "Value", "Value (cost)", 90, "peso", alignRight:=True)
        UiHelpers.AddColumn(_returns, "Reason", "Reason", 200)
        _returns.DataSource = returns

        AddHandler _chips.SelectedIndexChanged,
            Sub(sender, e)
                _orders.Visible = _chips.SelectedIndex = 0
                _prices.Visible = _chips.SelectedIndex = 1
                _returns.Visible = _chips.SelectedIndex = 2
            End Sub
        AddHandler Shown, Sub(sender, e)
                              _orders.ClearSelection()
                              _prices.ClearSelection()
                              _returns.ClearSelection()
                          End Sub
    End Sub

    ''' <summary>Cost went up: red; went down: green.</summary>
    Friend Shared Sub ColorChange(g As DataGridView)
        AddHandler g.CellFormatting,
            Sub(s, e)
                If e.RowIndex < 0 OrElse e.ColumnIndex < 0 OrElse g.Columns(e.ColumnIndex).Name <> "ChangeText" Then Return
                Dim text = Convert.ToString(e.Value, Globalization.CultureInfo.InvariantCulture)
                If String.IsNullOrEmpty(text) Then Return
                Dim c = If(text.StartsWith("+", StringComparison.Ordinal), Theme.FromHex("#B91C1C"), Theme.FromHex("#15803D"))
                e.CellStyle.ForeColor = c
                e.CellStyle.SelectionForeColor = c
            End Sub
    End Sub

    Private Shared Function JoinParts(ParamArray parts As String()) As String
        Return String.Join("  ·  ", parts.Where(Function(p) Not String.IsNullOrWhiteSpace(p)))
    End Function

    Protected Overrides Function PrepareSave() As Action
        Return Sub()
               End Sub
    End Function

End Class
