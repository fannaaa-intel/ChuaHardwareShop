Option Strict On
Option Explicit On

Imports System.ComponentModel
Imports System.Drawing.Drawing2D

''' <summary>
''' Segmented chip filter ("Today · 7 days · 30 days · This month"). One chip is always selected:
''' it is filled with the module's 30 % color and uses accent text. The control sizes itself.
''' </summary>
<DefaultEvent("SelectedIndexChanged")>
Public Class ChipGroup
    Inherits Control
    Implements IThemeable

    Public Const ChipHeight As Integer = 26
    Private Const OuterPad As Integer = 3
    Private Const ChipPadX As Integer = 12

    Private ReadOnly _items As New List(Of String)
    Private ReadOnly _chipRects As New List(Of Rectangle)
    Private _selectedIndex As Integer = -1
    Private _hoverIndex As Integer = -1

    ''' <summary>Raised when the user (or code) picks another chip.</summary>
    Public Event SelectedIndexChanged As EventHandler

    Public Sub New()
        SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or
                 ControlStyles.ResizeRedraw Or ControlStyles.UserPaint Or ControlStyles.SupportsTransparentBackColor, True)
        SetStyle(ControlStyles.StandardDoubleClick, False)
        Font = Theme.FontLabelSemibold
        BackColor = Color.Transparent
        Cursor = Cursors.Hand
        Margin = New Padding(4, 0, 4, 0)
        Height = ChipHeight + OuterPad * 2
    End Sub

    ''' <summary>Replaces the chips. Selects the first one.</summary>
    Public Sub SetItems(ParamArray items As String())
        _items.Clear()
        If items IsNot Nothing Then _items.AddRange(items)
        _selectedIndex = If(_items.Count > 0, 0, -1)
        _hoverIndex = -1
        Relayout()
    End Sub

    <Browsable(False)>
    Public ReadOnly Property Items As IReadOnlyList(Of String)
        Get
            Return _items.AsReadOnly()
        End Get
    End Property

    <Browsable(False), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)>
    Public Property SelectedIndex As Integer
        Get
            Return _selectedIndex
        End Get
        Set(value As Integer)
            If value < -1 OrElse value >= _items.Count Then Throw New ArgumentOutOfRangeException(NameOf(value))
            If value = _selectedIndex Then Return
            _selectedIndex = value
            Invalidate()
            RaiseEvent SelectedIndexChanged(Me, EventArgs.Empty)
        End Set
    End Property

    <Browsable(False)>
    Public ReadOnly Property SelectedItem As String
        Get
            Return If(_selectedIndex >= 0, _items(_selectedIndex), Nothing)
        End Get
    End Property

    Public Sub ApplyTheme(p As ModulePalette) Implements IThemeable.ApplyTheme
        Invalidate()
    End Sub

    Protected Overrides Sub OnFontChanged(e As EventArgs)
        MyBase.OnFontChanged(e)
        Relayout()
    End Sub

    Private Sub Relayout()
        _chipRects.Clear()
        Dim x = OuterPad
        For Each item In _items
            Dim w = TextRenderer.MeasureText(item, Font, Size.Empty, TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine).Width + ChipPadX * 2
            _chipRects.Add(New Rectangle(x, OuterPad, w, ChipHeight))
            x += w
        Next
        Size = New Size(x + OuterPad, ChipHeight + OuterPad * 2)
        Invalidate()
    End Sub

    Private Function HitTest(pt As Point) As Integer
        For i = 0 To _chipRects.Count - 1
            If _chipRects(i).Contains(pt) Then Return i
        Next
        Return -1
    End Function

    Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
        MyBase.OnMouseMove(e)
        Dim i = HitTest(e.Location)
        If i <> _hoverIndex Then
            _hoverIndex = i
            Invalidate()
        End If
    End Sub

    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        MyBase.OnMouseLeave(e)
        _hoverIndex = -1
        Invalidate()
    End Sub

    Protected Overrides Sub OnMouseClick(e As MouseEventArgs)
        MyBase.OnMouseClick(e)
        If e.Button <> MouseButtons.Left Then Return
        Dim i = HitTest(e.Location)
        If i >= 0 Then SelectedIndex = i
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g = e.Graphics
        g.Clear(UiHelpers.EffectiveBackColor(Me))
        g.SmoothingMode = SmoothingMode.AntiAlias
        Dim p = Theme.Current

        Using outer = UiHelpers.RoundedRect(New RectangleF(0.5F, 0.5F, Width - 1.0F, Height - 1.0F), 9.0F)
            Using b As New SolidBrush(Theme.Card)
                g.FillPath(b, outer)
            End Using
            Using pen As New Pen(Theme.Border)
                g.DrawPath(pen, outer)
            End Using
        End Using

        For i = 0 To _chipRects.Count - 1
            Dim r = _chipRects(i)
            Dim selected = (i = _selectedIndex)
            Dim fill = If(selected, p.Surface, If(i = _hoverIndex, Theme.Subtle, Color.Empty))
            If Not fill.IsEmpty Then
                Using path = UiHelpers.RoundedRect(New RectangleF(r.X, r.Y, r.Width, r.Height), 7.0F)
                    Using b As New SolidBrush(fill)
                        g.FillPath(b, path)
                    End Using
                End Using
            End If
            TextRenderer.DrawText(g, _items(i), Font, r, If(selected, p.Accent, Theme.Muted),
                                  TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or
                                  TextFormatFlags.SingleLine Or TextFormatFlags.NoPrefix)
        Next
    End Sub

End Class
