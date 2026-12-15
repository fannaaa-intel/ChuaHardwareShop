Option Strict On
Option Explicit On

Imports System.Drawing.Drawing2D

''' <summary>
''' A Reports page (Plan.md section 9): the reports the user may open as cards, grouped by module, in a grid that reflows
''' with the window. Clicking a card (or Enter on it) opens it in a <see cref="ReportWorkspace"/> on the same page;
''' "All reports" or Esc comes back to the cards.
'''
''' Admin → Reports shows every module's reports (<see cref="ucReports"/>); each module's own Reports page shows its own.
''' </summary>
Public Class ucReportCenter
    Inherits PageBase

    Private Const MinCardWidth As Integer = 300
    Private Const CardHeight As Integer = 142
    Private Const Gap As Integer = 8
    Private Const SectionGap As Integer = 22

    Private ReadOnly _module As AppModule?
    Private ReadOnly _catalog As New Panel With {.Dock = DockStyle.Fill, .AutoScroll = True, .BackColor = Color.Transparent}
    Private ReadOnly _intro As New Label With {.AutoSize = False, .Font = Theme.FontLabel, .ForeColor = Theme.Muted, .UseMnemonic = False,
                                               .Text = "Pick a report, set its filters, then preview it, print it, or export it to PDF or CSV (Excel)."}
    Private ReadOnly _heading As New Label With {.AutoSize = False, .Font = Theme.FontSubheader, .ForeColor = Theme.Ink, .UseMnemonic = False}
    Private ReadOnly _sections As New List(Of Section)
    Private ReadOnly _empty As New EmptyState With {.Dock = DockStyle.Fill, .Visible = False, .Icon = Icons.Reports,
                                                    .Title = "No reports for your role",
                                                    .Message = "Ask an Admin if you need a report from another module."}
    Private _workspace As ReportWorkspace
    Private _arranging As Boolean
    Private _lastCard As ReportCard

    ''' <param name="m">The module whose reports to show, or Nothing for every module the user may open.</param>
    Public Sub New(m As AppModule?)
        _module = m
        SuspendLayout()
        _heading.Text = If(m.HasValue, ModuleDisplayName(m.Value) & " reports", "All reports")
        _catalog.Controls.Add(_heading)
        ModernScroll.Attach(_catalog)
        _catalog.Controls.Add(_intro)

        Dim reports = ReportService.Available(m)
        For Each group In reports.GroupBy(Function(r) r.Module)
            Dim s As New Section With {.Module = group.Key}
            ' One module: its name is already in the heading, so no section title.
            If Not m.HasValue Then
                s.Title = New SectionTitle(group.Key, group.Count())
                _catalog.Controls.Add(s.Title)
            End If
            For Each r In group
                Dim card As New ReportCard(r)
                AddHandler card.Click, Sub(sender, e) OpenReport(DirectCast(sender, ReportCard))
                s.Cards.Add(card)
                _catalog.Controls.Add(card)
            Next
            _sections.Add(s)
        Next
        _empty.Visible = reports.Count = 0
        _catalog.Visible = reports.Count > 0
        AddHandler _catalog.Layout, Sub(s, e) Arrange()

        Controls.Add(_catalog)
        Controls.Add(_empty)
        UiHelpers.EnableDoubleBuffer(_catalog)
        ResumeLayout(False)
    End Sub

    ''' <summary>Lays the cards out in as many columns as fit (each at least <see cref="MinCardWidth"/> wide).</summary>
    Private Sub Arrange()
        If _arranging OrElse _catalog.ClientSize.Width <= 0 Then Return
        _arranging = True
        Try
            Dim pad As New Padding(22, 18, 22, 22)
            Dim scroll = _catalog.AutoScrollPosition
            Dim avail = Math.Max(MinCardWidth, _catalog.ClientSize.Width - pad.Horizontal)
            Dim cols = Math.Max(1, (avail + Gap) \ (MinCardWidth + Gap))
            Dim cardWidth = (avail - Gap * (cols - 1)) \ cols
            Dim y = pad.Top

            _heading.SetBounds(pad.Left + 2 + scroll.X, y + scroll.Y, avail, 28)
            y += 30
            _intro.SetBounds(pad.Left + 2 + scroll.X, y + scroll.Y, avail, 20)
            y += 34

            For Each s In _sections
                If s.Title IsNot Nothing Then
                    s.Title.SetBounds(pad.Left + 2 + scroll.X, y + scroll.Y, avail, 26)
                    y += 30
                End If
                For i = 0 To s.Cards.Count - 1
                    Dim col = i Mod cols
                    Dim row = i \ cols
                    s.Cards(i).SetBounds(pad.Left + col * (cardWidth + Gap) + scroll.X, y + row * (CardHeight + Gap) + scroll.Y, cardWidth, CardHeight)
                Next
                Dim rows = (s.Cards.Count + cols - 1) \ cols
                y += rows * (CardHeight + Gap) + SectionGap - Gap
            Next
            _catalog.AutoScrollMinSize = New Size(0, y + pad.Bottom - SectionGap)
        Finally
            _arranging = False
        End Try
    End Sub

    Private Sub OpenReport(card As ReportCard)
        If _workspace IsNot Nothing Then Return
        _lastCard = card
        Dim ws As ReportWorkspace
        Try
            ws = New ReportWorkspace(card.Report) With {.Dock = DockStyle.Fill}
        Catch ex As Exception
            UiHelpers.ShowError("The report """ & card.Report.Title & """ could not be opened.", ex)
            Return
        End Try
        AddHandler ws.BackRequested, Sub(s, e) CloseReport()
        _workspace = ws
        SuspendLayout()
        _catalog.Visible = False
        Controls.Add(ws)
        ws.BringToFront()
        Theme.ApplyTo(ws)
        ResumeLayout(True)
        ws.Focus()
    End Sub

    Private Sub CloseReport()
        Dim ws = _workspace
        If ws Is Nothing Then Return
        _workspace = Nothing
        SuspendLayout()
        Controls.Remove(ws)
        _catalog.Visible = True
        ResumeLayout(True)
        ' Disposing the viewer can take a moment; do it after the cards are back on screen.
        BeginInvoke(New Action(Sub() ws.Dispose()))
        If _lastCard IsNot Nothing AndAlso Not _lastCard.IsDisposed Then _lastCard.Focus()
    End Sub

    Public Overrides Sub ApplyTheme(p As ModulePalette)
        MyBase.ApplyTheme(p)
        For Each s In _sections
            If s.Title IsNot Nothing Then s.Title.Invalidate()
        Next
    End Sub

    Private NotInheritable Class Section
        Public Property [Module] As AppModule
        Public Property Title As SectionTitle
        Public ReadOnly Property Cards As New List(Of ReportCard)
    End Class

    ''' <summary>"● POS   3 reports": a dot in the module accent, the module name and how many reports it has.</summary>
    Private NotInheritable Class SectionTitle
        Inherits Control

        Private ReadOnly _module As AppModule
        Private ReadOnly _count As Integer

        Public Sub New(m As AppModule, count As Integer)
            _module = m
            _count = count
            SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or ControlStyles.UserPaint Or
                     ControlStyles.SupportsTransparentBackColor, True)
            BackColor = Color.Transparent
            AccessibleRole = AccessibleRole.StaticText
            AccessibleName = ModuleDisplayName(m) & " reports"
        End Sub

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g = e.Graphics
            Dim accent = Theme.Palette(_module).Accent
            g.SmoothingMode = SmoothingMode.AntiAlias
            Using b As New SolidBrush(accent)
                g.FillEllipse(b, 1, (Height - 9) \ 2, 9, 9)
            End Using
            g.SmoothingMode = SmoothingMode.None
            Dim name = ModuleDisplayName(_module)
            Dim nameSize = TextRenderer.MeasureText(g, name, Theme.FontCardTitle, Size.Empty, TextFormatFlags.NoPadding)
            TextRenderer.DrawText(g, name, Theme.FontCardTitle, New Rectangle(18, 0, nameSize.Width + 2, Height), Theme.Ink,
                                  TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding Or TextFormatFlags.NoPrefix)
            Dim count = _count.ToString(Globalization.CultureInfo.InvariantCulture) & If(_count = 1, " report", " reports")
            TextRenderer.DrawText(g, count, Theme.FontLabel, New Rectangle(18 + nameSize.Width + 10, 1, 200, Height), Theme.Muted,
                                  TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding Or TextFormatFlags.NoPrefix)
        End Sub

    End Class

End Class
