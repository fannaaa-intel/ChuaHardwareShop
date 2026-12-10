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
        Dim r = DisplayRectangle
        Dim content As New Rectangle(r.X + Padding.Left, r.Y + Padding.Top,
                                     Math.Max(0, r.Width - Padding.Horizontal), Math.Max(0, r.Height - Padding.Vertical))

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

        ' Module tag at the top right, then "Open ›" on hover.
        Dim tag = If(IsHovered, "Open ›", ModuleDisplayName(Report.Module).ToUpperInvariant())
        Dim tagFont = If(IsHovered, Theme.FontLabelSemibold, Theme.FontCaptionSemibold)
        Dim tagSize = TextRenderer.MeasureText(g, tag, tagFont, Size.Empty, TextFormatFlags.NoPadding)
        Dim tagRect As New Rectangle(content.Right - tagSize.Width, chip.Y, tagSize.Width, 18)
        TextRenderer.DrawText(g, tag, tagFont, tagRect, If(IsHovered, p.Accent, Theme.Muted),
                              TextFormatFlags.Right Or TextFormatFlags.NoPadding Or TextFormatFlags.NoPrefix)

        ' Title beside the chip.
        Dim textLeft = chip.Right + 14
        Dim titleRect As New Rectangle(textLeft, chip.Y + 1, Math.Max(0, tagRect.X - 8 - textLeft), 22)
        TextRenderer.DrawText(g, Report.Title, TitleFont, titleRect, Theme.Ink,
                              TextFormatFlags.Left Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPadding Or TextFormatFlags.NoPrefix)

        ' Description: up to two lines under the title.
        Dim descRect As New Rectangle(textLeft, chip.Y + 23, Math.Max(0, content.Right - textLeft), 36)
        TextRenderer.DrawText(g, Report.Description, Theme.FontLabel, descRect, Theme.TextSecondary,
                              TextFormatFlags.WordBreak Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPadding Or TextFormatFlags.NoPrefix)

        ' Filters along the bottom, above a hairline.
        Dim footY = content.Bottom - 18
        Using pen As New Pen(Theme.CardBorder)
            g.DrawLine(pen, content.X, footY - 8, content.Right, footY - 8)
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
