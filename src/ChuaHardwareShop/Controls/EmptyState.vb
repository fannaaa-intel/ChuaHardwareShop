Option Strict On
Option Explicit On

Imports System.ComponentModel
Imports System.Drawing.Drawing2D

''' <summary>
''' "Nothing here yet" panel (Plan.md 7.1): an icon in a 56 px circle (module 30 % color, accent
''' glyph), an optional title, a one-line message and an optional secondary button.
''' The circle is left out when the control is too short for it.
''' </summary>
<DefaultEvent("ActionClicked")>
Public Class EmptyState
    Inherits Control
    Implements IThemeable

    Private Const CircleSize As Integer = 56
    Private Const ButtonHeight As Integer = 36

    Private _icon As String = Icons.Empty
    Private _title As String = ""
    Private _message As String = "Nothing to show yet."
    Private ReadOnly _button As Button

    ''' <summary>Raised when the action button is clicked.</summary>
    Public Event ActionClicked As EventHandler

    Public Sub New()
        SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or
                 ControlStyles.ResizeRedraw Or ControlStyles.UserPaint, True)
        BackColor = Theme.Card
        _button = New Button With {.Visible = False, .Height = ButtonHeight, .AutoSize = False}
        UiHelpers.StyleSecondaryButton(_button)
        _button.Height = ButtonHeight
        AddHandler _button.Click, Sub(s, e) RaiseEvent ActionClicked(Me, EventArgs.Empty)
        Controls.Add(_button)
    End Sub

#Region "Properties"

    <Category("Appearance")>
    Public Property Icon As String
        Get
            Return _icon
        End Get
        Set(value As String)
            _icon = value
            Invalidate()
        End Set
    End Property

    <Category("Appearance"), DefaultValue("")>
    Public Property Title As String
        Get
            Return _title
        End Get
        Set(value As String)
            _title = If(value, "")
            PerformLayout()
            Invalidate()
        End Set
    End Property

    <Category("Appearance")>
    Public Property Message As String
        Get
            Return _message
        End Get
        Set(value As String)
            _message = If(value, "")
            PerformLayout()
            Invalidate()
        End Set
    End Property

    ''' <summary>Button caption. Empty hides the button.</summary>
    <Category("Appearance"), DefaultValue("")>
    Public Property ActionText As String
        Get
            Return _button.Text
        End Get
        Set(value As String)
            _button.Text = If(value, "")
            _button.Visible = _button.Text.Length > 0
            PerformLayout()
            Invalidate()
        End Set
    End Property

#End Region

    Public Sub ApplyTheme(p As ModulePalette) Implements IThemeable.ApplyTheme
        Invalidate(True)
    End Sub

#Region "Layout"

    ' Vertical blocks, top to bottom; heights are 0 when a block is left out.
    Private Structure Blocks
        Public Circle As Integer
        Public Title As Integer
        Public Message As Integer
        Public Button As Integer
        Public Top As Integer
    End Structure

    Private Function MessageHeight(width As Integer) As Integer
        If _message.Length = 0 Then Return 0
        Return TextRenderer.MeasureText(_message, Theme.FontLabel, New Size(Math.Max(10, width), Integer.MaxValue),
                                        TextFormatFlags.WordBreak Or TextFormatFlags.HorizontalCenter Or TextFormatFlags.NoPrefix).Height
    End Function

    Private Function TextWidth() As Integer
        Return Math.Max(40, Math.Min(Width - 32, 380))
    End Function

    Private Function Measure() As Blocks
        Dim b As New Blocks()
        b.Title = If(_title.Length > 0, 22, 0)
        b.Message = MessageHeight(TextWidth())
        b.Button = If(_button.Visible, ButtonHeight + 14, 0)
        Dim textBlock = b.Title + If(b.Title > 0 AndAlso b.Message > 0, 4, 0) + b.Message + b.Button
        ' Leave the circle out when it would not fit with some breathing room.
        b.Circle = If(Height >= textBlock + CircleSize + 14 + 24, CircleSize + 14, 0)
        b.Top = Math.Max(0, (Height - (b.Circle + textBlock)) \ 2)
        Return b
    End Function

    Protected Overrides Sub OnLayout(e As LayoutEventArgs)
        MyBase.OnLayout(e)
        If _button Is Nothing OrElse Not _button.Visible Then Return
        Dim b = Measure()
        Dim w = Math.Max(120, TextRenderer.MeasureText(_button.Text, _button.Font).Width + 36)
        Dim y = b.Top + b.Circle + b.Title + If(b.Title > 0 AndAlso b.Message > 0, 4, 0) + b.Message + 14
        _button.SetBounds((Width - w) \ 2, y, w, ButtonHeight)
    End Sub

    Protected Overrides Sub OnResize(e As EventArgs)
        MyBase.OnResize(e)
        PerformLayout()
    End Sub

#End Region

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g = e.Graphics
        g.Clear(BackColor)
        Dim p = Theme.Current
        Dim b = Measure()
        Dim y = b.Top

        If b.Circle > 0 Then
            Dim circle As New Rectangle((Width - CircleSize) \ 2, y, CircleSize, CircleSize)
            g.SmoothingMode = SmoothingMode.AntiAlias
            Using br As New SolidBrush(p.Surface)
                g.FillEllipse(br, circle)
            End Using
            g.SmoothingMode = SmoothingMode.None
            Icons.Draw(g, _icon, circle, p.Accent, 18.0F)
            y += b.Circle
        End If

        Dim tw = TextWidth()
        Dim x = (Width - tw) \ 2
        If b.Title > 0 Then
            TextRenderer.DrawText(g, _title, Theme.FontBodySemibold, New Rectangle(x, y, tw, b.Title), Theme.Ink,
                                  TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or
                                  TextFormatFlags.SingleLine Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix)
            y += b.Title + If(b.Message > 0, 4, 0)
        End If
        If b.Message > 0 Then
            TextRenderer.DrawText(g, _message, Theme.FontLabel, New Rectangle(x, y, tw, b.Message), Theme.Muted,
                                  TextFormatFlags.HorizontalCenter Or TextFormatFlags.WordBreak Or TextFormatFlags.NoPrefix)
        End If
    End Sub

End Class
