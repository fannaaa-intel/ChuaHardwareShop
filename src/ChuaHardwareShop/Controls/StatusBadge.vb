Option Strict On
Option Explicit On

Imports System.ComponentModel
Imports System.Drawing.Drawing2D

''' <summary>The five badge tints (Plan.md 7.1).</summary>
Public Enum BadgeKind
    Neutral
    Success
    Warning
    Danger
    Info
End Enum

''' <summary>
''' Pill label with a colored dot: light tint background and dark text from the same color family.
''' The shared Draw* methods are used by grids and list cards, so a badge looks the same everywhere.
''' </summary>
Public Class StatusBadge
    Inherits Control

    Public Const BadgeHeight As Integer = 22
    Private Const DotSize As Integer = 6
    Private Const PadX As Integer = 9
    Private Const DotGap As Integer = 6

    Private _kind As BadgeKind = BadgeKind.Neutral
    Private _showDot As Boolean = True

    Public Sub New()
        SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or
                 ControlStyles.ResizeRedraw Or ControlStyles.UserPaint Or ControlStyles.SupportsTransparentBackColor, True)
        Font = Theme.FontCaptionSemibold
        BackColor = Color.Transparent
        Size = New Size(70, BadgeHeight)
        Margin = New Padding(0)
    End Sub

#Region "Shared drawing"

    ''' <summary>Background tint and text color for <paramref name="kind"/>.</summary>
    Public Shared Sub GetColors(kind As BadgeKind, ByRef back As Color, ByRef fore As Color)
        Select Case kind
            Case BadgeKind.Success
                back = Theme.FromHex("#DCFCE7") : fore = Theme.FromHex("#166534")
            Case BadgeKind.Warning
                back = Theme.FromHex("#FEF9C3") : fore = Theme.FromHex("#854D0E")
            Case BadgeKind.Danger
                back = Theme.FromHex("#FEE2E2") : fore = Theme.FromHex("#991B1B")
            Case BadgeKind.Info
                back = Theme.FromHex("#E0F2FE") : fore = Theme.FromHex("#075985")
            Case Else
                back = Theme.FromHex("#F1F5F9") : fore = Theme.FromHex("#334155")
        End Select
    End Sub

    ''' <summary>Size of a badge (with dot) for <paramref name="text"/>.</summary>
    Public Shared Function MeasureBadge(text As String, font As Font, Optional showDot As Boolean = True) As Size
        Dim textSize = TextRenderer.MeasureText(If(text, ""), font, Size.Empty, TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine)
        Dim w = PadX * 2 + textSize.Width + If(showDot, DotSize + DotGap, 0)
        Return New Size(w, BadgeHeight)
    End Function

    Public Shared Sub DrawBadge(g As Graphics, rect As Rectangle, text As String, kind As BadgeKind, Optional showDot As Boolean = True)
        Dim back As Color, fore As Color
        GetColors(kind, back, fore)
        DrawPill(g, rect, text, back, fore, Theme.FontCaptionSemibold, showDot)
    End Sub

    ''' <summary>Paints a pill in <paramref name="rect"/> (anti-aliased) with an optional dot in the text color.</summary>
    Public Shared Sub DrawPill(g As Graphics, rect As Rectangle, text As String, back As Color, fore As Color, font As Font, showDot As Boolean)
        If rect.Width <= 0 OrElse rect.Height <= 0 Then Return
        Dim oldMode = g.SmoothingMode
        g.SmoothingMode = SmoothingMode.AntiAlias
        Using path = UiHelpers.RoundedRect(New RectangleF(rect.X, rect.Y, rect.Width, rect.Height), rect.Height / 2.0F)
            Using b As New SolidBrush(back)
                g.FillPath(b, path)
            End Using
        End Using
        Dim x = rect.X + PadX
        If showDot Then
            Using b As New SolidBrush(fore)
                g.FillEllipse(b, x, rect.Y + (rect.Height - DotSize) / 2.0F, DotSize, DotSize)
            End Using
            x += DotSize + DotGap
        End If
        g.SmoothingMode = oldMode
        Dim textRect As New Rectangle(x, rect.Y, Math.Max(0, rect.Right - x - PadX + 2), rect.Height)
        TextRenderer.DrawText(g, If(text, ""), font, textRect, fore,
                              TextFormatFlags.VerticalCenter Or TextFormatFlags.Left Or TextFormatFlags.SingleLine Or
                              TextFormatFlags.NoPadding Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix)
    End Sub

    ''' <summary>Guesses the badge kind from a status word ("Approved", "Pending", "Cancelled", ...).</summary>
    Public Shared Function KindFromStatus(text As String) As BadgeKind
        Dim s = If(text, "").Trim().ToLowerInvariant()
        Select Case s
            Case "paid", "completed", "complete", "approved", "received", "active", "in stock", "ok", "success", "posted", "login", "closed", "done"
                Return BadgeKind.Success
            Case "pending", "draft", "partial", "partially received", "low stock", "low", "for approval", "submitted", "warning", "returned", "partly returned", "reported"
                Return BadgeKind.Warning
            Case "returned to supplier"
                Return BadgeKind.Info
            Case "cancelled", "canceled", "void", "voided", "rejected", "out of stock", "out", "damaged", "inactive", "failed", "login failed", "locked", "danger", "overdue"
                Return BadgeKind.Danger
            Case "info", "ordered", "sent", "open", "new", "in transit", "update", "updated"
                Return BadgeKind.Info
        End Select
        If s.Contains("fail") OrElse s.Contains("void") OrElse s.Contains("reject") OrElse s.Contains("lock") Then Return BadgeKind.Danger
        If s.Contains("pending") OrElse s.Contains("low") OrElse s.Contains("partial") Then Return BadgeKind.Warning
        Return BadgeKind.Neutral
    End Function

#End Region

#Region "Instance"

    <Category("Appearance"), DefaultValue(GetType(BadgeKind), "Neutral")>
    Public Property Kind As BadgeKind
        Get
            Return _kind
        End Get
        Set(value As BadgeKind)
            _kind = value
            Invalidate()
        End Set
    End Property

    <Category("Appearance"), DefaultValue(True)>
    Public Property ShowDot As Boolean
        Get
            Return _showDot
        End Get
        Set(value As Boolean)
            _showDot = value
            ResizeToText()
        End Set
    End Property

    ''' <summary>Sets the text and picks the kind from it (or uses <paramref name="kind"/> when given).</summary>
    Public Sub SetStatus(text As String, Optional kind As BadgeKind? = Nothing)
        _kind = If(kind.HasValue, kind.Value, KindFromStatus(text))
        Me.Text = text
    End Sub

    Protected Overrides Sub OnTextChanged(e As EventArgs)
        MyBase.OnTextChanged(e)
        ResizeToText()
    End Sub

    Private Sub ResizeToText()
        Size = MeasureBadge(Text, Font, _showDot)
        Invalidate()
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        e.Graphics.Clear(UiHelpers.EffectiveBackColor(Me))
        DrawBadge(e.Graphics, New Rectangle(0, 0, Width, Height), Text, _kind, _showDot)
    End Sub

#End Region

End Class
