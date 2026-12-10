Option Strict On
Option Explicit On

Imports System.ComponentModel
Imports System.Drawing.Drawing2D

Public Enum IconButtonStyle
    ''' <summary>No border; a light fill on hover.</summary>
    Ghost
    ''' <summary>White with a 1 px border (the "secondary" look).</summary>
    Outline
    ''' <summary>Window close button: red on hover with a white glyph.</summary>
    WindowClose
End Enum

''' <summary>A small square (or round) button that shows one icon-font glyph.</summary>
Public Class IconButton
    Inherits Control
    Implements IThemeable

    Private Shared ReadOnly SharedToolTip As New ToolTip With {.InitialDelay = 400, .ShowAlways = True}

    Private _glyph As String = Icons.Refresh
    Private _glyphSize As Single = 11.0F
    Private _style As IconButtonStyle = IconButtonStyle.Ghost
    Private _round As Boolean
    Private _glyphColor As Color = Color.Empty
    Private _toolTipText As String = ""
    Private _hover As Boolean
    Private _pressed As Boolean

    Public Sub New()
        SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or
                 ControlStyles.ResizeRedraw Or ControlStyles.UserPaint Or ControlStyles.SupportsTransparentBackColor Or ControlStyles.Selectable, True)
        SetStyle(ControlStyles.StandardDoubleClick, False)
        Size = New Size(36, 36)
        Cursor = Cursors.Hand
        BackColor = Color.Transparent
        Margin = New Padding(4, 0, 0, 0)
        TabStop = False
    End Sub

#Region "Properties"

    <Category("Appearance")>
    Public Property Glyph As String
        Get
            Return _glyph
        End Get
        Set(value As String)
            _glyph = value
            Invalidate()
        End Set
    End Property

    <Category("Appearance"), DefaultValue(11.0F)>
    Public Property GlyphSize As Single
        Get
            Return _glyphSize
        End Get
        Set(value As Single)
            _glyphSize = Math.Max(6.0F, value)
            Invalidate()
        End Set
    End Property

    <Category("Appearance"), DefaultValue(GetType(IconButtonStyle), "Ghost")>
    Public Property ButtonStyle As IconButtonStyle
        Get
            Return _style
        End Get
        Set(value As IconButtonStyle)
            _style = value
            Invalidate()
        End Set
    End Property

    ''' <summary>True: a circle. False: 6 px corners (8 px for Outline).</summary>
    <Category("Appearance"), DefaultValue(False)>
    Public Property Round As Boolean
        Get
            Return _round
        End Get
        Set(value As Boolean)
            _round = value
            Invalidate()
        End Set
    End Property

    ''' <summary>Glyph color. Empty = Ink (Muted when disabled).</summary>
    <Category("Appearance")>
    Public Property GlyphColor As Color
        Get
            Return _glyphColor
        End Get
        Set(value As Color)
            _glyphColor = value
            Invalidate()
        End Set
    End Property

    <Category("Behavior"), DefaultValue("")>
    Public Property ToolTipText As String
        Get
            Return _toolTipText
        End Get
        Set(value As String)
            _toolTipText = If(value, "")
            SharedToolTip.SetToolTip(Me, If(_toolTipText.Length = 0, Nothing, _toolTipText))
        End Set
    End Property

#End Region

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
        _pressed = False
        Invalidate()
    End Sub

    Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
        MyBase.OnMouseDown(e)
        If e.Button = MouseButtons.Left Then
            _pressed = True
            Invalidate()
        End If
    End Sub

    Protected Overrides Sub OnMouseUp(e As MouseEventArgs)
        MyBase.OnMouseUp(e)
        _pressed = False
        Invalidate()
    End Sub

    Protected Overrides Sub OnEnabledChanged(e As EventArgs)
        MyBase.OnEnabledChanged(e)
        Invalidate()
    End Sub

    Protected Overrides Sub OnKeyUp(e As KeyEventArgs)
        MyBase.OnKeyUp(e)
        If e.KeyCode = Keys.Space OrElse e.KeyCode = Keys.Enter Then OnClick(EventArgs.Empty)
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g = e.Graphics
        g.Clear(UiHelpers.EffectiveBackColor(Me))
        g.SmoothingMode = SmoothingMode.AntiAlias

        Dim rect As New RectangleF(0.5F, 0.5F, Width - 1.0F, Height - 1.0F)
        Dim radius = If(_round, Math.Min(rect.Width, rect.Height) / 2.0F, If(_style = IconButtonStyle.Outline, 8.0F, 6.0F))
        Dim fill = Color.Empty
        Dim border = Color.Empty
        Dim fore = If(_glyphColor.IsEmpty, Theme.Ink, _glyphColor)
        If Not Enabled Then fore = Theme.Muted

        Select Case _style
            Case IconButtonStyle.Ghost
                If Enabled AndAlso (_hover OrElse _pressed) Then fill = Color.FromArgb(If(_pressed, 26, 14), Theme.Ink)
            Case IconButtonStyle.Outline
                fill = If(_pressed, Theme.Subtle, If(_hover AndAlso Enabled, Theme.HoverFill, Theme.Card))
                border = If(_hover AndAlso Enabled, Theme.Current.HoverBorder, Theme.Border)
            Case IconButtonStyle.WindowClose
                If Enabled AndAlso (_hover OrElse _pressed) Then
                    fill = If(_pressed, Theme.FromHex("#B91C1C"), Theme.FromHex("#E81123"))
                    fore = Color.White
                End If
        End Select

        If Not fill.IsEmpty OrElse Not border.IsEmpty Then
            Using path = UiHelpers.RoundedRect(rect, radius)
                If Not fill.IsEmpty Then
                    Using b As New SolidBrush(fill)
                        g.FillPath(b, path)
                    End Using
                End If
                If Not border.IsEmpty Then
                    Using pen As New Pen(border, 1.0F)
                        g.DrawPath(pen, path)
                    End Using
                End If
            End Using
        End If

        Icons.Draw(g, _glyph, New Rectangle(0, 0, Width, Height), fore, _glyphSize)
    End Sub

End Class
