Option Strict On
Option Explicit On

Imports System.ComponentModel
Imports System.Drawing.Drawing2D

''' <summary>
''' Base card (Plan.md 7.1): white, 12 px radius, 1 px border and a soft three-layer shadow
''' painted in OnPaintBackground. On hover the border turns to the module accent at 40 % alpha.
'''
''' The shadow is drawn inside the control's own bounds (<see cref="ShadowInset"/>), so
''' <see cref="DisplayRectangle"/> is shrunk by the inset: docked children stay on the white card.
''' Put cards in a TableLayoutPanel with <c>Margin = (4, 3, 4, 3)</c> (the default) and the
''' visible gap between neighbouring cards is 16 px.
''' </summary>
Public Class ShadowPanel
    Inherits Panel
    Implements IThemeable

    ''' <summary>Room around the card for the shadow: more below, because the light comes from above.</summary>
    Public Shared ReadOnly ShadowInset As New Padding(4, 2, 4, 8)

    ' Three low-alpha layers of Ink (#0F172A), widest and faintest first.
    Private Shared ReadOnly LayerSpread As Single() = {3.0F, 2.0F, 1.0F}
    Private Shared ReadOnly LayerOffsetY As Single() = {4.0F, 2.0F, 1.0F}
    Private Shared ReadOnly LayerAlpha As Integer() = {6, 8, 12}

    Private _cornerRadius As Integer = 12
    Private _borderColor As Color = Theme.CardBorder
    Private _hoverEnabled As Boolean = True
    Private _clickable As Boolean
    Private _hovered As Boolean

    Public Sub New()
        SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or
                 ControlStyles.ResizeRedraw Or ControlStyles.UserPaint, True)
        DoubleBuffered = True
        BackColor = Theme.Card
        ForeColor = Theme.Ink
        Font = Theme.FontBody
        Padding = New Padding(16)
        Margin = New Padding(4, 3, 4, 3)
    End Sub

#Region "Properties"

    <Category("Appearance"), DefaultValue(12)>
    Public Property CornerRadius As Integer
        Get
            Return _cornerRadius
        End Get
        Set(value As Integer)
            _cornerRadius = Math.Max(0, value)
            Invalidate()
        End Set
    End Property

    <Category("Appearance")>
    Public Property BorderColor As Color
        Get
            Return _borderColor
        End Get
        Set(value As Color)
            _borderColor = value
            Invalidate()
        End Set
    End Property

    ''' <summary>When True (default) the border lights up in the accent color on hover.</summary>
    <Category("Behavior"), DefaultValue(True)>
    Public Property HoverEnabled As Boolean
        Get
            Return _hoverEnabled
        End Get
        Set(value As Boolean)
            _hoverEnabled = value
            Invalidate()
        End Set
    End Property

    ''' <summary>Hand cursor, and clicks on child labels/icons raise this card's Click event.</summary>
    <Category("Behavior"), DefaultValue(False)>
    Public Property Clickable As Boolean
        Get
            Return _clickable
        End Get
        Set(value As Boolean)
            _clickable = value
            Cursor = If(value, Cursors.Hand, Cursors.Default)
        End Set
    End Property

    <Browsable(False)>
    Public ReadOnly Property IsHovered As Boolean
        Get
            Return _hovered
        End Get
    End Property

    ''' <summary>The white card area inside the shadow, in client coordinates.</summary>
    <Browsable(False)>
    Public ReadOnly Property CardBounds As Rectangle
        Get
            Return New Rectangle(ShadowInset.Left, ShadowInset.Top,
                                 Math.Max(0, Width - ShadowInset.Horizontal - 1),
                                 Math.Max(0, Height - ShadowInset.Vertical - 1))
        End Get
    End Property

    ''' <summary>Client area minus the shadow inset and the Padding: where children and content go.</summary>
    Public Overrides ReadOnly Property DisplayRectangle As Rectangle
        Get
            Dim r = MyBase.DisplayRectangle
            Return New Rectangle(r.X + ShadowInset.Left, r.Y + ShadowInset.Top,
                                 Math.Max(0, r.Width - ShadowInset.Horizontal),
                                 Math.Max(0, r.Height - ShadowInset.Vertical))
        End Get
    End Property

    ''' <summary>The palette this card uses: the current module unless a subclass pins one.</summary>
    Protected Overridable ReadOnly Property CardPalette As ModulePalette
        Get
            Return Theme.Current
        End Get
    End Property

#End Region

#Region "Painting"

    Protected Overrides Sub OnPaintBackground(e As PaintEventArgs)
        Dim g = e.Graphics
        g.Clear(UiHelpers.EffectiveBackColor(Parent))
        g.SmoothingMode = SmoothingMode.AntiAlias

        Dim card = CardBounds
        If card.Width <= 0 OrElse card.Height <= 0 Then Return
        Dim cardF As New RectangleF(card.X, card.Y, card.Width, card.Height)

        For i = 0 To LayerSpread.Length - 1
            Dim spread = LayerSpread(i)
            Dim layer As New RectangleF(cardF.X - spread, cardF.Y - spread + LayerOffsetY(i),
                                        cardF.Width + spread * 2, cardF.Height + spread * 2)
            Using path = UiHelpers.RoundedRect(layer, _cornerRadius + spread)
                Using brush As New SolidBrush(Color.FromArgb(LayerAlpha(i), Theme.Ink))
                    g.FillPath(brush, path)
                End Using
            End Using
        Next

        Using path = UiHelpers.RoundedRect(cardF, _cornerRadius)
            Using fill As New SolidBrush(BackColor)
                g.FillPath(fill, path)
            End Using
            Dim edge = If(_hovered AndAlso _hoverEnabled, CardPalette.HoverBorder, _borderColor)
            Using pen As New Pen(edge, 1.0F)
                g.DrawPath(pen, path)
            End Using
        End Using
    End Sub

    Public Overridable Sub ApplyTheme(p As ModulePalette) Implements IThemeable.ApplyTheme
        Invalidate()
    End Sub

#End Region

#Region "Hover tracking (also over child controls)"

    Protected Overrides Sub OnMouseEnter(e As EventArgs)
        MyBase.OnMouseEnter(e)
        SetHovered(True)
    End Sub

    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        MyBase.OnMouseLeave(e)
        UpdateHover()
    End Sub

    Protected Overrides Sub OnControlAdded(e As ControlEventArgs)
        MyBase.OnControlAdded(e)
        Hook(e.Control)
    End Sub

    Protected Overrides Sub OnControlRemoved(e As ControlEventArgs)
        Unhook(e.Control)
        MyBase.OnControlRemoved(e)
    End Sub

    Private Sub Hook(c As Control)
        AddHandler c.MouseEnter, AddressOf Child_MouseEnter
        AddHandler c.MouseLeave, AddressOf Child_MouseLeave
        AddHandler c.Click, AddressOf Child_Click
        AddHandler c.ControlAdded, AddressOf Child_ControlAdded
        AddHandler c.ControlRemoved, AddressOf Child_ControlRemoved
        For Each child As Control In c.Controls
            Hook(child)
        Next
    End Sub

    Private Sub Unhook(c As Control)
        RemoveHandler c.MouseEnter, AddressOf Child_MouseEnter
        RemoveHandler c.MouseLeave, AddressOf Child_MouseLeave
        RemoveHandler c.Click, AddressOf Child_Click
        RemoveHandler c.ControlAdded, AddressOf Child_ControlAdded
        RemoveHandler c.ControlRemoved, AddressOf Child_ControlRemoved
        For Each child As Control In c.Controls
            Unhook(child)
        Next
    End Sub

    Private Sub Child_ControlAdded(sender As Object, e As ControlEventArgs)
        Hook(e.Control)
    End Sub

    Private Sub Child_ControlRemoved(sender As Object, e As ControlEventArgs)
        Unhook(e.Control)
    End Sub

    Private Sub Child_MouseEnter(sender As Object, e As EventArgs)
        SetHovered(True)
    End Sub

    Private Sub Child_MouseLeave(sender As Object, e As EventArgs)
        UpdateHover()
    End Sub

    Private Sub Child_Click(sender As Object, e As EventArgs)
        ' Only "passive" children (labels, pictures, painted panels) forward clicks to a clickable card.
        If Not _clickable Then Return
        If TypeOf sender Is ButtonBase OrElse TypeOf sender Is LinkLabel OrElse TypeOf sender Is ChipGroup OrElse
           TypeOf sender Is IconButton OrElse TypeOf sender Is TextBoxBase OrElse TypeOf sender Is DataGridView Then Return
        OnClick(e)
    End Sub

    Private Sub UpdateHover()
        If IsDisposed OrElse Not IsHandleCreated Then Return
        SetHovered(ClientRectangle.Contains(PointToClient(Control.MousePosition)))
    End Sub

    Private Sub SetHovered(value As Boolean)
        If _hovered = value Then Return
        _hovered = value
        If _hoverEnabled Then Invalidate(New Rectangle(0, 0, Width, Height), False)
    End Sub

#End Region

End Class
