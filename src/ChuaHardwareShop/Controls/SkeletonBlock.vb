Option Strict On
Option Explicit On

Imports System.ComponentModel
Imports System.Drawing.Drawing2D

''' <summary>
''' Light gray rounded placeholder shown while data loads (Plan.md 7.1), with a soft white
''' shimmer band moving left to right. The timer runs only while the block is visible.
''' </summary>
Public Class SkeletonBlock
    Inherits Control

    ''' <summary>One shimmer pass, in milliseconds.</summary>
    Public Const ShimmerPeriodMs As Integer = 1400

    Private Shared ReadOnly Clock As Stopwatch = Stopwatch.StartNew()
    Private ReadOnly _timer As New Timer With {.Interval = 40}
    Private _cornerRadius As Integer = 8

    Public Sub New()
        SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or
                 ControlStyles.ResizeRedraw Or ControlStyles.UserPaint, True)
        BackColor = Theme.Card
        AddHandler _timer.Tick, Sub(s, e) Invalidate()
    End Sub

    <Category("Appearance"), DefaultValue(8)>
    Public Property CornerRadius As Integer
        Get
            Return _cornerRadius
        End Get
        Set(value As Integer)
            _cornerRadius = Math.Max(0, value)
            Invalidate()
        End Set
    End Property

    ''' <summary>
    ''' Paints a skeleton bar in <paramref name="rect"/>: base color plus a moving white band,
    ''' clipped to the rounded rectangle. Cards that paint their own loading state call this too.
    ''' </summary>
    Public Shared Sub PaintSkeleton(g As Graphics, rect As Rectangle, radius As Integer)
        If rect.Width <= 0 OrElse rect.Height <= 0 Then Return
        Dim oldMode = g.SmoothingMode
        g.SmoothingMode = SmoothingMode.AntiAlias
        Using path = UiHelpers.RoundedRect(New RectangleF(rect.X, rect.Y, rect.Width, rect.Height), CSng(radius))
            Using b As New SolidBrush(Theme.Skeleton)
                g.FillPath(b, path)
            End Using

            ' Band position: 0..1 across a track that starts and ends off the bar.
            Dim t = (Clock.ElapsedMilliseconds Mod ShimmerPeriodMs) / CDbl(ShimmerPeriodMs)
            Dim bandWidth = Math.Max(60, rect.Width \ 3)
            Dim x = CInt(rect.X - bandWidth + t * (rect.Width + bandWidth))
            Dim band As New Rectangle(x, rect.Y, bandWidth, rect.Height)
            Dim oldClip = g.Clip
            g.SetClip(path, CombineMode.Intersect)
            Using lg As New LinearGradientBrush(New Rectangle(band.X - 1, band.Y, band.Width + 2, band.Height),
                                                Color.Transparent, Color.Transparent, LinearGradientMode.Horizontal)
                Dim blend As New ColorBlend(3)
                blend.Colors = {Color.FromArgb(0, 255, 255, 255), Color.FromArgb(150, 255, 255, 255), Color.FromArgb(0, 255, 255, 255)}
                blend.Positions = {0.0F, 0.5F, 1.0F}
                lg.InterpolationColors = blend
                g.FillRectangle(lg, band)
            End Using
            g.Clip = oldClip
            oldClip.Dispose()
        End Using
        g.SmoothingMode = oldMode
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        e.Graphics.Clear(UiHelpers.EffectiveBackColor(Me))
        PaintSkeleton(e.Graphics, New Rectangle(0, 0, Width - 1, Height - 1), _cornerRadius)
    End Sub

    Protected Overrides Sub OnVisibleChanged(e As EventArgs)
        MyBase.OnVisibleChanged(e)
        UpdateTimer()
    End Sub

    Protected Overrides Sub OnParentChanged(e As EventArgs)
        MyBase.OnParentChanged(e)
        UpdateTimer()
    End Sub

    Protected Overrides Sub OnHandleCreated(e As EventArgs)
        MyBase.OnHandleCreated(e)
        UpdateTimer()
    End Sub

    Private Sub UpdateTimer()
        _timer.Enabled = Visible AndAlso IsHandleCreated AndAlso Parent IsNot Nothing
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then
            _timer.Stop()
            _timer.Dispose()
        End If
        MyBase.Dispose(disposing)
    End Sub

End Class
