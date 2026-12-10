Option Strict On
Option Explicit On

Imports System.ComponentModel
Imports System.Drawing.Drawing2D

''' <summary>
''' Hero call-to-action button (login): accent-to-violet gradient, a light shimmer that sweeps
''' across every few seconds, a brighter fill on hover, a spinner while <see cref="IsBusy"/>
''' and a green check when <see cref="IsSuccess"/>. Still a Button, so it works as AcceptButton.
''' </summary>
Public Class GradientButton
    Inherits Button
    Implements IThemeable

    Private Const ShimmerEveryMs As Long = 3200
    Private Const ShimmerMs As Long = 900

    Private Shared ReadOnly Violet As Color = Theme.FromHex("#8B5CF6")
    Private Shared ReadOnly SuccessGreen As Color = Theme.FromHex("#16A34A")

    Private ReadOnly _clock As Stopwatch = Stopwatch.StartNew()
    Private ReadOnly _timer As New Timer With {.Interval = 16}
    Private _hover As Boolean
    Private _pressed As Boolean
    Private _hoverAmount As Double          ' 0..1, eased toward _hover
    Private _isBusy As Boolean
    Private _isSuccess As Boolean
    Private _busyText As String = "Signing in"
    Private _successText As String = "Welcome!"

    Public Sub New()
        SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or
                 ControlStyles.ResizeRedraw Or ControlStyles.UserPaint, True)
        FlatStyle = FlatStyle.Flat
        FlatAppearance.BorderSize = 0
        UseVisualStyleBackColor = False
        Font = Theme.FontBodySemibold
        Cursor = Cursors.Hand
        Height = 44
        AddHandler _timer.Tick, Sub(s, e) Tick()
    End Sub

    <Browsable(False), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)>
    Public Property IsBusy As Boolean
        Get
            Return _isBusy
        End Get
        Set(value As Boolean)
            _isBusy = value
            Invalidate()
        End Set
    End Property

    <Browsable(False), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)>
    Public Property IsSuccess As Boolean
        Get
            Return _isSuccess
        End Get
        Set(value As Boolean)
            _isSuccess = value
            Invalidate()
        End Set
    End Property

    <Category("Appearance"), DefaultValue("Signing in")>
    Public Property BusyText As String
        Get
            Return _busyText
        End Get
        Set(value As String)
            _busyText = If(value, "")
        End Set
    End Property

    <Category("Appearance"), DefaultValue("Welcome!")>
    Public Property SuccessText As String
        Get
            Return _successText
        End Get
        Set(value As String)
            _successText = If(value, "")
        End Set
    End Property

    Public Sub ApplyTheme(p As ModulePalette) Implements IThemeable.ApplyTheme
        Invalidate()
    End Sub

#Region "State and timer"

    Private Sub Tick()
        Dim target = If(_hover AndAlso Enabled, 1.0, 0.0)
        _hoverAmount += (target - _hoverAmount) * 0.18
        If Math.Abs(target - _hoverAmount) < 0.01 Then _hoverAmount = target
        Invalidate()
    End Sub

    Protected Overrides Sub OnVisibleChanged(e As EventArgs)
        MyBase.OnVisibleChanged(e)
        _timer.Enabled = Visible
    End Sub

    Protected Overrides Sub OnHandleCreated(e As EventArgs)
        MyBase.OnHandleCreated(e)
        _timer.Enabled = Visible
    End Sub

    Protected Overrides Sub OnMouseEnter(e As EventArgs)
        MyBase.OnMouseEnter(e)
        _hover = True
    End Sub

    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        MyBase.OnMouseLeave(e)
        _hover = False
        _pressed = False
    End Sub

    Protected Overrides Sub OnMouseDown(mevent As MouseEventArgs)
        MyBase.OnMouseDown(mevent)
        If mevent.Button = MouseButtons.Left Then _pressed = True
    End Sub

    Protected Overrides Sub OnMouseUp(mevent As MouseEventArgs)
        MyBase.OnMouseUp(mevent)
        _pressed = False
    End Sub

#End Region

#Region "Painting"

    Protected Overrides Sub OnPaint(pevent As PaintEventArgs)
        Dim g = pevent.Graphics
        g.Clear(UiHelpers.EffectiveBackColor(Parent))
        g.SmoothingMode = SmoothingMode.AntiAlias
        Dim p = Theme.Current
        Dim ms = _clock.ElapsedMilliseconds
        Dim rect As New RectangleF(0.5F, 0.5F, Width - 1.0F, Height - 1.0F)

        ' Fill: accent -> violet, lighter with hover, darker when pressed, green on success.
        Dim c1 = p.Accent
        Dim c2 = Theme.Blend(p.Accent, Violet, 0.75)
        If _isSuccess Then
            c1 = SuccessGreen
            c2 = Theme.Blend(SuccessGreen, Theme.FromHex("#10B981"), 0.8)
        ElseIf Not Enabled AndAlso Not _isBusy Then
            c1 = Theme.Blend(c1, Color.White, 0.45)
            c2 = Theme.Blend(c2, Color.White, 0.45)
        ElseIf _pressed Then
            c1 = Theme.Blend(c1, Color.Black, 0.15)
            c2 = Theme.Blend(c2, Color.Black, 0.15)
        Else
            c1 = Theme.Blend(c1, Color.White, 0.1 * _hoverAmount)
            c2 = Theme.Blend(c2, Color.White, 0.1 * _hoverAmount)
        End If

        Using path = UiHelpers.RoundedRect(rect, 10.0F)
            ' The gradient slides a little while hovered, so the button feels alive under the pointer.
            Dim shift = CSng(_hoverAmount * Width * 0.25)
            Using b As New LinearGradientBrush(New RectangleF(-shift, 0, Width + shift * 2 + 1, Height), c1, c2, LinearGradientMode.Horizontal)
                g.FillPath(b, path)
            End Using

            ' Shimmer: a soft diagonal light band crossing the button every few seconds.
            If Enabled AndAlso Not _isBusy AndAlso Not _isSuccess Then
                Dim phase = ms Mod ShimmerEveryMs
                If phase < ShimmerMs Then
                    Dim t = phase / CDbl(ShimmerMs)
                    Dim bandW = 70.0F
                    Dim x = CSng(-bandW + t * (Width + bandW * 2))
                    Dim oldClip = g.Clip
                    g.SetClip(path, CombineMode.Intersect)
                    Dim state = g.Save()
                    g.TranslateTransform(x, 0)
                    Using shear As New Matrix(1.0F, 0.0F, -0.45F, 1.0F, 0.0F, 0.0F)   ' slant the band
                        g.MultiplyTransform(shear)
                    End Using
                    Using band As New LinearGradientBrush(New RectangleF(0, 0, bandW, Height), Color.Transparent, Color.Transparent, LinearGradientMode.Horizontal)
                        Dim blend As New ColorBlend(3) With {
                            .Colors = {Color.FromArgb(0, Color.White), Color.FromArgb(85, Color.White), Color.FromArgb(0, Color.White)},
                            .Positions = {0.0F, 0.5F, 1.0F}}
                        band.InterpolationColors = blend
                        g.FillRectangle(band, 0, 0, bandW, Height)
                    End Using
                    g.Restore(state)
                    g.Clip = oldClip
                    oldClip.Dispose()
                End If
            End If

            ' Top highlight: a hairline of light for depth.
            Using hl As New Pen(Color.FromArgb(CInt(45 + 30 * _hoverAmount), Color.White), 1.0F)
                g.DrawLine(hl, 10.0F, 1.5F, Width - 10.0F, 1.5F)
            End Using
            If Focused AndAlso Not _isBusy Then
                Using ring = UiHelpers.RoundedRect(New RectangleF(2.0F, 2.0F, Width - 4.0F, Height - 4.0F), 8.5F)
                    Using pen As New Pen(Color.FromArgb(140, Color.White), 1.5F)
                        g.DrawPath(pen, ring)
                    End Using
                End Using
            End If
        End Using

        ' Content: spinner + text, check + text, or the caption.
        Dim text = If(_isSuccess, _successText, If(_isBusy, _busyText, Me.Text))
        Dim textSize = TextRenderer.MeasureText(text, Font, Size.Empty, TextFormatFlags.NoPadding)
        Dim iconW = If(_isBusy OrElse _isSuccess, 18 + 10, 0)
        Dim left = (Width - (iconW + textSize.Width)) \ 2
        If _isBusy Then
            Dim r As New RectangleF(left, (Height - 18) / 2.0F, 18, 18)
            Using track As New Pen(Color.FromArgb(70, Color.White), 2.5F)
                g.DrawEllipse(track, r)
            End Using
            Using arc As New Pen(Color.White, 2.5F) With {.StartCap = LineCap.Round, .EndCap = LineCap.Round}
                Dim angle = CSng((ms * 0.45) Mod 360)
                Dim sweep = CSng(70 + 60 * Math.Sin(ms / 260.0))
                g.DrawArc(arc, r, angle, sweep)
            End Using
        ElseIf _isSuccess Then
            Icons.Draw(g, Icons.Check, New Rectangle(left, 0, 18, Height), Color.White, 12.0F)
        End If
        g.SmoothingMode = SmoothingMode.None
        TextRenderer.DrawText(g, text, Font, New Rectangle(left + iconW, 0, textSize.Width + 4, Height), Color.White,
                              TextFormatFlags.VerticalCenter Or TextFormatFlags.Left Or TextFormatFlags.SingleLine Or
                              TextFormatFlags.NoPadding Or TextFormatFlags.NoPrefix)
    End Sub

#End Region

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then
            _timer.Stop()
            _timer.Dispose()
        End If
        MyBase.Dispose(disposing)
    End Sub

End Class
