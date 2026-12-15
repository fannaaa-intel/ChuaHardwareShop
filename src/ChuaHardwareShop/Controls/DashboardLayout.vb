Option Strict On
Option Explicit On

''' <summary>
''' Builds the Plan.md 7.1 dashboard grid on a page: greeting header, 4 KPI cards, main row
''' (65/35) and bottom row (60/40). Everything sits in percentage TableLayoutPanels, so the page
''' resizes cleanly from 1366×768 to 1920×1080; below 1000×640 the page scrolls.
''' </summary>
Public NotInheritable Class DashboardLayout

    Public ReadOnly Property Root As TableLayoutPanel
    Public ReadOnly Property Header As TableLayoutPanel
    Public ReadOnly Property GreetingLabel As Label
    Public ReadOnly Property DateLabel As Label
    Public ReadOnly Property RangeChips As ChipGroup
    Public ReadOnly Property RefreshButton As IconButton
    Public ReadOnly Property HeaderActions As FlowLayoutPanel
    Public ReadOnly Property KpiRow As TableLayoutPanel
    Public ReadOnly Property MainRow As TableLayoutPanel
    Public ReadOnly Property BottomRow As TableLayoutPanel

    Public Shared ReadOnly RangeItems As String() = {"Today", "7 days", "30 days", "This month"}

    Private Sub New(host As ScrollableControl)
        Root = NewGrid(1, 4)
        Root.Padding = New Padding(16, 20, 16, 13)
        Root.RowStyles.Add(New RowStyle(SizeType.Absolute, 60))
        Root.RowStyles.Add(New RowStyle(SizeType.Absolute, 122))
        Root.RowStyles.Add(New RowStyle(SizeType.Percent, 54))
        Root.RowStyles.Add(New RowStyle(SizeType.Percent, 46))
        Root.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))

        ' Header: greeting + date on the left, chips + refresh on the right.
        Header = NewGrid(2, 1)
        Header.Margin = New Padding(8, 0, 8, 6)
        Header.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        Header.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        Header.RowStyles.Add(New RowStyle(SizeType.Percent, 100))

        Dim greetingBox As New Panel With {.Dock = DockStyle.Fill, .BackColor = Color.Transparent, .Margin = Padding.Empty}
        GreetingLabel = New Label With {
            .AutoSize = False, .Dock = DockStyle.Top, .Height = 32, .Font = Theme.FontPageTitle,
            .ForeColor = Theme.Ink, .BackColor = Color.Transparent, .AutoEllipsis = True,
            .TextAlign = ContentAlignment.BottomLeft, .UseMnemonic = False
        }
        DateLabel = New Label With {
            .AutoSize = False, .Dock = DockStyle.Top, .Height = 20, .Font = Theme.FontLabel,
            .ForeColor = Theme.Muted, .BackColor = Color.Transparent, .UseMnemonic = False
        }
        greetingBox.Controls.Add(DateLabel)
        greetingBox.Controls.Add(GreetingLabel)

        HeaderActions = New FlowLayoutPanel With {
            .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .WrapContents = False,
            .BackColor = Color.Transparent, .Anchor = AnchorStyles.Right, .Margin = Padding.Empty, .Padding = Padding.Empty
        }
        RangeChips = New ChipGroup With {.Margin = New Padding(0, 2, 8, 0)}
        RangeChips.SetItems(RangeItems)
        RefreshButton = New IconButton With {
            .Glyph = Icons.Refresh, .ButtonStyle = IconButtonStyle.Outline, .Size = New Size(36, 36),
            .ToolTipText = "Refresh", .Margin = Padding.Empty
        }
        HeaderActions.Controls.Add(RangeChips)
        HeaderActions.Controls.Add(RefreshButton)
        Header.Controls.Add(greetingBox, 0, 0)
        Header.Controls.Add(HeaderActions, 1, 0)

        KpiRow = NewGrid(4, 1)
        For i = 1 To 4
            KpiRow.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 25))
        Next
        KpiRow.RowStyles.Add(New RowStyle(SizeType.Percent, 100))

        MainRow = NewGrid(2, 1)
        MainRow.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 65))
        MainRow.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 35))
        MainRow.RowStyles.Add(New RowStyle(SizeType.Percent, 100))

        BottomRow = NewGrid(2, 1)
        BottomRow.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 60))
        BottomRow.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 40))
        BottomRow.RowStyles.Add(New RowStyle(SizeType.Percent, 100))

        Root.Controls.Add(Header, 0, 0)
        Root.Controls.Add(KpiRow, 0, 1)
        Root.Controls.Add(MainRow, 0, 2)
        Root.Controls.Add(BottomRow, 0, 3)

        host.AutoScroll = True
        ModernScroll.Attach(host)
        host.AutoScrollMinSize = New Size(1000, 640)
        host.Controls.Add(Root)
    End Sub

    ''' <summary>Builds the dashboard grid inside <paramref name="host"/> (usually the page).</summary>
    Public Shared Function Build(host As ScrollableControl) As DashboardLayout
        If host Is Nothing Then Throw New ArgumentNullException(NameOf(host))
        Return New DashboardLayout(host)
    End Function

    Private Shared Function NewGrid(cols As Integer, rows As Integer) As TableLayoutPanel
        Dim t As New TableLayoutPanel With {
            .Dock = DockStyle.Fill, .ColumnCount = cols, .RowCount = rows,
            .BackColor = Color.Transparent, .Margin = Padding.Empty, .Padding = Padding.Empty
        }
        UiHelpers.EnableDoubleBuffer(t)
        Return t
    End Function

    Private Shared Sub Place(grid As TableLayoutPanel, c As Control, col As Integer)
        Dim old = grid.GetControlFromPosition(col, 0)
        If old IsNot Nothing AndAlso old IsNot c Then grid.Controls.Remove(old)
        If c Is Nothing Then Return
        c.Dock = DockStyle.Fill
        grid.Controls.Add(c, col, 0)
    End Sub

    ''' <summary>Puts up to four KPI cards in the KPI row.</summary>
    Public Sub SetKpis(ParamArray cards As Control())
        KpiRow.SuspendLayout()
        For i = 0 To 3
            Place(KpiRow, If(cards IsNot Nothing AndAlso i < cards.Length, cards(i), Nothing), i)
        Next
        KpiRow.ResumeLayout(True)
    End Sub

    Public Sub SetMainRow(mainCard As Control, sideCard As Control)
        MainRow.SuspendLayout()
        Place(MainRow, mainCard, 0)
        Place(MainRow, sideCard, 1)
        MainRow.ResumeLayout(True)
    End Sub

    Public Sub SetBottomRow(leftCard As Control, rightCard As Control)
        BottomRow.SuspendLayout()
        Place(BottomRow, leftCard, 0)
        Place(BottomRow, rightCard, 1)
        BottomRow.ResumeLayout(True)
    End Sub

    ''' <summary>"Good morning, Maria" and "Wednesday, December 9, 2026".</summary>
    Public Sub SetGreeting(firstName As String, today As DateTime)
        GreetingLabel.Text = GreetingFor(today) & If(String.IsNullOrEmpty(firstName), "", ", " & firstName)
        DateLabel.Text = today.ToString("dddd, MMMM d, yyyy", Globalization.CultureInfo.InvariantCulture)
    End Sub

    ''' <summary>Good morning (before 12), Good afternoon (before 18), Good evening.</summary>
    Public Shared Function GreetingFor(time As DateTime) As String
        If time.Hour < 12 Then Return "Good morning"
        If time.Hour < 18 Then Return "Good afternoon"
        Return "Good evening"
    End Function

End Class
