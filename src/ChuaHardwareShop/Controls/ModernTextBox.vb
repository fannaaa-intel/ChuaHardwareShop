Option Strict On
Option Explicit On

Imports System.ComponentModel
Imports System.Drawing.Drawing2D

''' <summary>
''' Text field in a 44 px rounded box with an optional leading icon and placeholder.
''' On focus: 1.5 px accent border plus a soft accent ring. Password mode adds an eye toggle.
''' The control is 50 px high: 3 px around the box are kept for the focus ring.
''' </summary>
<DefaultEvent("TextChanged")>
Public Class ModernTextBox
    Inherits Control
    Implements IThemeable

    Private Const Ring As Integer = 3
    Private Const BoxHeight As Integer = 44

    Private ReadOnly _box As New TextBox With {.BorderStyle = BorderStyle.None, .Font = Theme.FontInput, .BackColor = Theme.Card, .ForeColor = Theme.Ink}
    Private ReadOnly _eye As New IconButton With {.Glyph = Icons.View, .GlyphSize = 11.0F, .Size = New Size(32, 32), .Visible = False,
                                                   .Round = True, .ToolTipText = "Show password", .GlyphColor = Theme.Muted}
    Private _icon As String = ""
    Private _placeholder As String = ""
    Private _isPassword As Boolean
    Private _revealed As Boolean
    Private _focusAmount As Double            ' 0..1, eases toward the focus state
    Private ReadOnly _focusTimer As New Timer With {.Interval = 15}

    Public Sub New()
        SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or
                 ControlStyles.ResizeRedraw Or ControlStyles.UserPaint Or ControlStyles.SupportsTransparentBackColor Or ControlStyles.Selectable, True)
        BackColor = Color.Transparent
        Size = New Size(300, BoxHeight + Ring * 2)
        Cursor = Cursors.IBeam
        Controls.Add(_box)
        Controls.Add(_eye)
        AddHandler _box.GotFocus, Sub(s, e) _focusTimer.Start()
        AddHandler _box.LostFocus, Sub(s, e) _focusTimer.Start()
        AddHandler _focusTimer.Tick, AddressOf FocusTimer_Tick
        AddHandler _box.TextChanged, Sub(s, e) OnTextChanged(EventArgs.Empty)
        AddHandler _box.KeyDown, Sub(s, e) OnKeyDown(e)
        AddHandler _box.KeyUp, Sub(s, e) OnKeyUp(e)
        AddHandler _box.KeyPress, Sub(s, e) OnKeyPress(e)
        AddHandler _eye.Click, Sub(s, e) Reveal(Not _revealed)
        AddHandler _box.HandleCreated, Sub(s, e) ApplyCueBanner()
    End Sub

#Region "Properties"

    ''' <summary>The inner TextBox, for SelectAll, events and the like.</summary>
    <Browsable(False)>
    Public ReadOnly Property TextBox As TextBox
        Get
            Return _box
        End Get
    End Property

    <Browsable(True), EditorBrowsable(EditorBrowsableState.Always), DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)>
    Public Overrides Property Text As String
        Get
            Return _box.Text
        End Get
        Set(value As String)
            _box.Text = value
        End Set
    End Property

    ''' <summary>Leading icon glyph (see <see cref="Icons"/>). Empty = none.</summary>
    <Category("Appearance"), DefaultValue("")>
    Public Property Icon As String
        Get
            Return _icon
        End Get
        Set(value As String)
            _icon = If(value, "")
            PerformLayout()
            Invalidate()
        End Set
    End Property

    <Category("Appearance"), DefaultValue("")>
    Public Property PlaceholderText As String
        Get
            Return _placeholder
        End Get
        Set(value As String)
            _placeholder = If(value, "")
            ApplyCueBanner()
        End Set
    End Property

    ''' <summary>Hides the characters and shows an eye button that reveals them.</summary>
    <Category("Behavior"), DefaultValue(False)>
    Public Property IsPassword As Boolean
        Get
            Return _isPassword
        End Get
        Set(value As Boolean)
            _isPassword = value
            _eye.Visible = value
            Reveal(False)
            PerformLayout()
        End Set
    End Property

    <Category("Behavior"), DefaultValue(32767)>
    Public Property MaxLength As Integer
        Get
            Return _box.MaxLength
        End Get
        Set(value As Integer)
            _box.MaxLength = value
        End Set
    End Property

    ''' <summary>Several lines (Enter adds a line, a scroll bar shows when needed). Make the control taller yourself.</summary>
    <Category("Behavior"), DefaultValue(False)>
    Public Property Multiline As Boolean
        Get
            Return _box.Multiline
        End Get
        Set(value As Boolean)
            _box.Multiline = value
            _box.AcceptsReturn = value
            _box.ScrollBars = If(value, ScrollBars.Vertical, ScrollBars.None)
            _box.WordWrap = value
            PerformLayout()
        End Set
    End Property

#End Region

    Private Sub Reveal(show As Boolean)
        _revealed = show AndAlso _isPassword
        _box.UseSystemPasswordChar = _isPassword AndAlso Not _revealed
        _eye.Glyph = If(_revealed, Icons.Hide, Icons.View)
        _eye.ToolTipText = If(_revealed, "Hide password", "Show password")
        ApplyCueBanner()     ' Changing UseSystemPasswordChar recreates the handle.
    End Sub

    Private Sub ApplyCueBanner()
        If _box.IsHandleCreated Then
            NativeMethods.SendMessage(_box.Handle, NativeMethods.EM_SETCUEBANNER, New IntPtr(1), _placeholder)
        End If
    End Sub

    Protected Overrides Sub OnHandleCreated(e As EventArgs)
        MyBase.OnHandleCreated(e)
        ApplyCueBanner()
    End Sub

    Public Sub ApplyTheme(p As ModulePalette) Implements IThemeable.ApplyTheme
        Invalidate()
    End Sub

    Protected Overrides Sub OnGotFocus(e As EventArgs)
        MyBase.OnGotFocus(e)
        _box.Focus()
    End Sub

    Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
        MyBase.OnMouseDown(e)
        _box.Focus()
    End Sub

    Protected Overrides Sub OnEnabledChanged(e As EventArgs)
        MyBase.OnEnabledChanged(e)
        _box.BackColor = If(Enabled, Theme.Card, Theme.HoverFill)
        Invalidate()
    End Sub

    Private ReadOnly Property BoxRect As Rectangle
        Get
            Return New Rectangle(Ring, Ring, Math.Max(0, Width - Ring * 2 - 1), Math.Max(0, Height - Ring * 2 - 1))
        End Get
    End Property

    Protected Overrides Sub OnLayout(e As LayoutEventArgs)
        MyBase.OnLayout(e)
        Dim box = BoxRect
        Dim left = box.X + If(_icon.Length > 0, 40, 14)
        Dim right = box.Right - If(_isPassword, 40, 12)
        If _box.Multiline Then
            _box.SetBounds(left, box.Y + 10, Math.Max(10, right - left + 4), Math.Max(10, box.Height - 18))
        Else
            _box.SetBounds(left, box.Y + (box.Height - _box.PreferredHeight) \ 2 + 1, Math.Max(10, right - left), _box.PreferredHeight)
        End If
        _eye.Location = New Point(box.Right - 38, box.Y + (box.Height - _eye.Height) \ 2)
    End Sub

    Protected Overrides Sub OnResize(e As EventArgs)
        MyBase.OnResize(e)
        PerformLayout()
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g = e.Graphics
        g.Clear(UiHelpers.EffectiveBackColor(Me))
        g.SmoothingMode = SmoothingMode.AntiAlias
        Dim p = Theme.Current
        Dim box = BoxRect
        Dim boxF As New RectangleF(box.X + 0.5F, box.Y + 0.5F, box.Width - 1.0F, box.Height - 1.0F)

        ' Focus fades in: ring alpha, border color and width all follow _focusAmount.
        Dim f = _focusAmount
        If f > 0.01 Then
            Dim grow = CSng(1.0 + 1.5 * f)
            Using ring = UiHelpers.RoundedRect(New RectangleF(boxF.X - grow, boxF.Y - grow, boxF.Width + grow * 2, boxF.Height + grow * 2), 10.0F + grow)
                Using pen As New Pen(Theme.WithAlpha(p.Accent, CInt(45 * f)), 3.0F)
                    g.DrawPath(pen, ring)
                End Using
            End Using
        End If
        Using path = UiHelpers.RoundedRect(boxF, 10.0F)
            Using b As New SolidBrush(If(Enabled, Theme.Card, Theme.HoverFill))
                g.FillPath(b, path)
            End Using
            Using pen As New Pen(Theme.Blend(Theme.BorderStrong, p.Accent, f), CSng(1.0 + 0.5 * f))
                g.DrawPath(pen, path)
            End Using
        End Using
        g.SmoothingMode = SmoothingMode.None

        If _icon.Length > 0 Then
            Icons.Draw(g, _icon, New Rectangle(box.X + 8, box.Y, 32, box.Height), Theme.Blend(Theme.Muted, p.Accent, f), 11.0F)
        End If
    End Sub

    Private Sub FocusTimer_Tick(sender As Object, e As EventArgs)
        Dim target = If(_box.Focused, 1.0, 0.0)
        _focusAmount += (target - _focusAmount) * 0.25
        If Math.Abs(target - _focusAmount) < 0.02 Then
            _focusAmount = target
            _focusTimer.Stop()
        End If
        Invalidate()
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then
            _focusTimer.Stop()
            _focusTimer.Dispose()
        End If
        MyBase.Dispose(disposing)
    End Sub

End Class
