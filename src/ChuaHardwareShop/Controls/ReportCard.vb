Option Strict On
Option Explicit On

Imports System.Drawing.Drawing2D

''' <summary>
''' A report in the report catalog (Reports pages): icon chip in the report's module colors, title, a two-line description
''' and, at the bottom, what it can be filtered by. The whole card is clickable; on hover the border takes the module
''' accent and "Open ›" appears.
''' </summary>
Public Class ReportCard
    Inherits ShadowPanel

    Private Const ChipSize As Integer = 40
    Private Shared ReadOnly TitleFont As New Font(Theme.SemiboldFamilyName, 10.5F)
    Private ReadOnly _tip As New ToolTip With {.InitialDelay = 500, .AutoPopDelay = 15000}

    Public Sub New(report As ReportDefinition)
        If report Is Nothing Then Throw New ArgumentNullException(NameOf(report))
        Me.Report = report
        Clickable = True
        Padding = New Padding(18, 16, 18, 14)
        Height = 142
        AccessibleName = report.Title
        AccessibleDescription = report.Description
        AccessibleRole = AccessibleRole.PushButton
        TabStop = True
        ' The card shows at most two lines of the description; the tooltip has all of it.
        _tip.SetToolTip(Me, report.Title & Environment.NewLine & report.Description)
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then _tip.Dispose()
        MyBase.Dispose(disposing)
    End Sub

    Public ReadOnly Property Report As ReportDefinition

    ''' <summary>The chip and the hover border use the report's own module colors, whatever module is open.</summary>
    Protected Overrides ReadOnly Property CardPalette As ModulePalette
        Get
            Return Theme.Palette(Report.Module)
        End Get
    End Property

    ''' <summary>"Date range · Cashier · Payment method".</summary>
    Public Shared Function FilterCaption(r As ReportDefinition) As String
        Dim parts As New List(Of String)
        If r.Has(ReportFilters.DateRange) Then parts.Add("Date range")
        If r.Has(ReportFilters.Grouping) Then parts.Add("Day / week / month")
        If r.Has(ReportFilters.Cashier) Then parts.Add("Cashier")
        If r.Has(ReportFilters.PaymentMethod) Then parts.Add("Payment")
        If r.Has(ReportFilters.Category) Then parts.Add("Category")
        If r.Has(ReportFilters.Product) Then parts.Add("Product")
        If r.Has(ReportFilters.MovementType) Then parts.Add("Type")
        If r.Has(ReportFilters.DamageStatus) Then parts.Add("Status")
        If r.Has(ReportFilters.Supplier) Then parts.Add("Supplier")
        If r.Has(ReportFilters.PoStatus) Then parts.Add("Status")
        If r.Has(ReportFilters.User) Then parts.Add("User")
        If r.Has(ReportFilters.AuditModule) Then parts.Add("Module")
        If Not r.Has(ReportFilters.DateRange) Then parts.Insert(0, "Stock as of now")
        Return String.Join("  ·  ", parts)
    End Function

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        MyBase.OnPaint(e)
        Dim g = e.Graphics
        Dim p = CardPalette
        ' DisplayRectangle already leaves out the shadow and the padding.
        Dim content = DisplayRectangle

        ' Icon chip: module 30 % tint with the accent icon.
        Dim chip As New Rectangle(content.X, content.Y, ChipSize, ChipSize)
        g.SmoothingMode = SmoothingMode.AntiAlias
        Using path = UiHelpers.RoundedRect(New RectangleF(chip.X, chip.Y, chip.Width, chip.Height), 10.0F)
            Using b As New SolidBrush(p.Surface)
                g.FillPath(b, path)
            End Using
        End Using
        g.SmoothingMode = SmoothingMode.None
        Icons.Draw(g, Report.Icon, chip, p.Accent, 15.0F)

        ' Module tag at the top right, then "Open ›" on hover. Its slot is as wide as the wider of the two,
        ' so the title never shifts or runs under it on hover.
        Dim moduleTag = ModuleDisplayName(Report.Module).ToUpperInvariant()
        Dim tag = If(IsHovered, "Open ›", moduleTag)
        Dim tagFont = If(IsHovered, Theme.FontLabelSemibold, Theme.FontCaptionSemibold)
        Dim slotWidth = Math.Max(TextRenderer.MeasureText(g, moduleTag, Theme.FontCaptionSemibold, Size.Empty, TextFormatFlags.NoPadding).Width,
                                 TextRenderer.MeasureText(g, "Open ›", Theme.FontLabelSemibold, Size.Empty, TextFormatFlags.NoPadding).Width)
        Dim tagRect As New Rectangle(content.Right - slotWidth, chip.Y, slotWidth, 18)
        TextRenderer.DrawText(g, tag, tagFont, tagRect, If(IsHovered, p.Accent, Theme.Muted),
                              TextFormatFlags.Right Or TextFormatFlags.NoPadding Or TextFormatFlags.NoPrefix)

        ' Title beside the chip.
        Dim textLeft = chip.Right + 14
        Dim titleRect As New Rectangle(textLeft, chip.Y + 1, Math.Max(0, tagRect.X - 8 - textLeft), 22)
        TextRenderer.DrawText(g, Report.Title, TitleFont, titleRect, Theme.Ink,
                              TextFormatFlags.Left Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPadding Or TextFormatFlags.NoPrefix)

        ' Filters along the bottom, under a hairline.
        Dim footY = content.Bottom - 18
        Dim dividerY = footY - 8

        ' Description: whole lines only (at most two) between the title and the hairline; the rest ends in "…".
        Dim lineHeight = TextRenderer.MeasureText(g, "Ag", Theme.FontLabel, Size.Empty, TextFormatFlags.NoPadding).Height
        Dim descTop = chip.Y + 24
        Dim lines = Math.Max(0, Math.Min(2, (dividerY - 6 - descTop) \ Math.Max(1, lineHeight)))
        If lines > 0 Then
            Dim descRect As New Rectangle(textLeft, descTop, Math.Max(0, content.Right - textLeft), lines * lineHeight)
            TextRenderer.DrawText(g, Report.Description, Theme.FontLabel, descRect, Theme.TextSecondary,
                                  TextFormatFlags.WordBreak Or TextFormatFlags.EndEllipsis Or TextFormatFlags.TextBoxControl Or
                                  TextFormatFlags.NoPadding Or TextFormatFlags.NoPrefix)
        End If
        Using pen As New Pen(Theme.CardBorder)
            g.DrawLine(pen, content.X, dividerY, content.Right, dividerY)
        End Using
        Icons.Draw(g, Icons.Calendar, New Rectangle(content.X, footY, 14, 16), Theme.Muted, 8.5F)
        TextRenderer.DrawText(g, FilterCaption(Report), Theme.FontCaption, New Rectangle(content.X + 20, footY, Math.Max(0, content.Width - 20), 16),
                              Theme.Muted, TextFormatFlags.Left Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPadding Or TextFormatFlags.NoPrefix)

        If Focused AndAlso ShowFocusCues Then
            Dim cb = CardBounds
            cb.Inflate(-3, -3)
            ControlPaint.DrawFocusRectangle(g, cb)
        End If
    End Sub

    Protected Overrides Sub OnGotFocus(e As EventArgs)
        MyBase.OnGotFocus(e)
        Invalidate()
    End Sub

    Protected Overrides Sub OnLostFocus(e As EventArgs)
        MyBase.OnLostFocus(e)
        Invalidate()
    End Sub

    Protected Overrides Function IsInputKey(keyData As Keys) As Boolean
        Return keyData = Keys.Enter OrElse keyData = Keys.Space OrElse MyBase.IsInputKey(keyData)
    End Function

    Protected Overrides Sub OnKeyDown(e As KeyEventArgs)
        MyBase.OnKeyDown(e)
        If e.KeyCode = Keys.Enter OrElse e.KeyCode = Keys.Space Then
            e.Handled = True
            OnClick(EventArgs.Empty)
        End If
    End Sub

    Protected Overrides Sub OnClick(e As EventArgs)
        Focus()
        MyBase.OnClick(e)
    End Sub

End Class
