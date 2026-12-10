Option Strict On
Option Explicit On

Imports System.ComponentModel
Imports System.Drawing.Drawing2D

''' <summary>
''' Header user button: initials avatar in the accent color, name, role and a chevron.
''' Clicking it opens <see cref="Menu"/> under the chip. Sizes itself to its text.
''' </summary>
Public Class UserChip
    Inherits Control
    Implements IThemeable

    Private Const AvatarSize As Integer = 34
    Private _displayName As String = ""
    Private _roleName As String = ""
    Private _initials As String = "?"
    Private _hover As Boolean

    Public Sub New()
        SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or
                 ControlStyles.ResizeRedraw Or ControlStyles.UserPaint Or ControlStyles.SupportsTransparentBackColor, True)
        BackColor = Color.Transparent
        Cursor = Cursors.Hand
        Height = 44
        Margin = New Padding(4, 0, 4, 0)
        Relayout()
    End Sub

    ''' <summary>Opened under the chip on click (Change password, Log out ...).</summary>
    <Browsable(False)>
    Public Property Menu As ContextMenuStrip

    Public Sub SetUser(user As AppUser)
        If user Is Nothing Then
            SetUser("", "", "?")
        Else
            SetUser(user.FullName, user.RoleName, user.Initials)
        End If
    End Sub

    Public Sub SetUser(displayName As String, roleName As String, initials As String)
        _displayName = If(displayName, "")
        _roleName = If(roleName, "")
        _initials = If(String.IsNullOrEmpty(initials), "?", initials)
        Relayout()
    End Sub

    Private Sub Relayout()
        Dim nameW = TextRenderer.MeasureText(_displayName, Theme.FontBodySemibold, Size.Empty, TextFormatFlags.NoPadding).Width
        Dim roleW = TextRenderer.MeasureText(_roleName, Theme.FontCaption, Size.Empty, TextFormatFlags.NoPadding).Width
        Width = 6 + AvatarSize + 10 + Math.Min(200, Math.Max(nameW, roleW)) + 10 + 16 + 8
        Invalidate()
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

    Protected Overrides Sub OnMouseClick(e As MouseEventArgs)
        MyBase.OnMouseClick(e)
        If e.Button = MouseButtons.Left AndAlso Menu IsNot Nothing Then
            Menu.Show(Me, New Point(Width - Menu.Width, Height + 4))
        End If
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g = e.Graphics
        g.Clear(UiHelpers.EffectiveBackColor(Me))
        g.SmoothingMode = SmoothingMode.AntiAlias
        Dim p = Theme.Current

        If _hover Then
            Using path = UiHelpers.RoundedRect(New RectangleF(0.5F, 0.5F, Width - 1.0F, Height - 1.0F), 10.0F)
                Using b As New SolidBrush(Theme.WithAlpha(Color.White, 170))
                    g.FillPath(b, path)
                End Using
            End Using
        End If

        Dim avatar As New Rectangle(6, (Height - AvatarSize) \ 2, AvatarSize, AvatarSize)
        Using b As New SolidBrush(p.Accent)
            g.FillEllipse(b, avatar)
        End Using
        g.SmoothingMode = SmoothingMode.None
        TextRenderer.DrawText(g, _initials, Theme.FontLabelSemibold, avatar, Color.White,
                              TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPadding Or TextFormatFlags.NoPrefix)

        Dim textX = avatar.Right + 10
        Dim textW = Math.Max(0, Width - textX - 26)
        Dim flags = TextFormatFlags.Left Or TextFormatFlags.SingleLine Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix Or TextFormatFlags.NoPadding
        Dim midY = Height \ 2
        TextRenderer.DrawText(g, _displayName, Theme.FontBodySemibold, New Rectangle(textX, midY - 18, textW, 18), Theme.Ink, flags)
        TextRenderer.DrawText(g, _roleName, Theme.FontCaption, New Rectangle(textX, midY + 1, textW, 16), Theme.Muted, flags)
        Icons.Draw(g, Icons.ChevronDown, New Rectangle(Width - 24, 0, 16, Height), Theme.Muted, 8.0F)
    End Sub

End Class
