Option Strict On
Option Explicit On

Imports System.ComponentModel
Imports System.Drawing.Drawing2D

''' <summary>
''' Header bell for Admins: how many PRs, POs and stock adjustments wait for approval, as a red pill on the bell.
''' The tooltip lists them ("2 purchase requests · 1 stock adjustment"). Clicking opens Admin → Approvals (frmMain).
''' </summary>
Public Class ApprovalBell
    Inherits Control
    Implements IThemeable

    Private Const BellSize As Integer = 40
    Private ReadOnly _tip As New ToolTip With {.InitialDelay = 300, .ShowAlways = True}
    Private _counts As New PendingApprovalCounts()
    Private _hover As Boolean

    Public Sub New()
        SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or
                 ControlStyles.ResizeRedraw Or ControlStyles.UserPaint Or ControlStyles.SupportsTransparentBackColor, True)
        BackColor = Color.Transparent
        Cursor = Cursors.Hand
        Size = New Size(BellSize + 6, 44)
        Margin = New Padding(4, 0, 4, 0)
        AccessibleRole = AccessibleRole.PushButton
        UpdateText()
    End Sub

    <Browsable(False), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)>
    Public ReadOnly Property Count As Integer
        Get
            Return _counts.Total
        End Get
    End Property

    Public Sub SetCounts(counts As PendingApprovalCounts)
        _counts = If(counts, New PendingApprovalCounts())
        UpdateText()
        Invalidate()
    End Sub

    Private Sub UpdateText()
        Dim summary = _counts.Summary
        AccessibleName = "Approvals: " & summary
        _tip.SetToolTip(Me, If(_counts.Total = 0, summary, "Waiting for approval: " & summary))
    End Sub

    Public Sub ApplyTheme(p As ModulePalette) Implements IThemeable.ApplyTheme
        Invalidate()
    End Sub

    Protected Overrides Sub OnMouseEnter(e As EventArgs)
        MyBase.OnMouseEnter(e)
        _hover = True
        Invalidate()
    End Sub

    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        MyBase.OnMouseLeave(e)
        _hover = False
        Invalidate()
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g = e.Graphics
        g.Clear(UiHelpers.EffectiveBackColor(Me))
        g.SmoothingMode = SmoothingMode.AntiAlias
        Dim bell As New Rectangle((Width - BellSize) \ 2, (Height - BellSize) \ 2, BellSize, BellSize)

        If _hover Then
            Using path = UiHelpers.RoundedRect(New RectangleF(bell.X + 0.5F, bell.Y + 0.5F, bell.Width - 1.0F, bell.Height - 1.0F), 10.0F)
                Using b As New SolidBrush(Theme.WithAlpha(Color.White, 170))
                    g.FillPath(b, path)
                End Using
            End Using
        End If

        g.SmoothingMode = SmoothingMode.None
        Icons.Draw(g, Icons.Bell, bell, If(_counts.Total > 0 OrElse _hover, Theme.Ink, Theme.Muted), 13.0F)

        If _counts.Total > 0 Then
            Dim text = If(_counts.Total > 99, "99+", _counts.Total.ToString(Globalization.CultureInfo.InvariantCulture))
            Dim textSize = TextRenderer.MeasureText(text, Theme.FontCaptionSemibold, Size.Empty, TextFormatFlags.NoPadding)
            Dim h = 17
            Dim w = Math.Max(h, textSize.Width + 10)
            Dim pill As New Rectangle(Math.Min(Width - w - 1, bell.Right - w + 4), bell.Y + 2, w, h)
            g.SmoothingMode = SmoothingMode.AntiAlias
            Using path = UiHelpers.RoundedRect(New RectangleF(pill.X, pill.Y, pill.Width, pill.Height), h / 2.0F)
                Using b As New SolidBrush(Theme.Danger)
                    g.FillPath(b, path)
                End Using
                Using pen As New Pen(UiHelpers.EffectiveBackColor(Me), 2.0F)
                    g.DrawPath(pen, path)
                End Using
            End Using
            g.SmoothingMode = SmoothingMode.None
            TextRenderer.DrawText(g, text, Theme.FontCaptionSemibold, pill, Color.White,
                                  TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or
                                  TextFormatFlags.SingleLine Or TextFormatFlags.NoPadding Or TextFormatFlags.NoPrefix)
        End If
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then _tip.Dispose()
        MyBase.Dispose(disposing)
    End Sub

End Class
