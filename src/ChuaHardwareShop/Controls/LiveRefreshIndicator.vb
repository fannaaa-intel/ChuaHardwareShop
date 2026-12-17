Option Strict On
Option Explicit On

Imports System.Drawing.Drawing2D
Imports System.Drawing.Text
Imports System.Globalization

''' <summary>
''' The shell's auto-refresh sign (not a button): a refresh glyph inside a thin ring. Between refreshes the ring
''' fills up toward the next one; while a page reloads, the glyph and an accent arc spin. A green dot blinks after a
''' good refresh and the ring turns amber when one failed (the next one is tried as usual). The tooltip tells when
''' the page was last updated.
''' </summary>
Public NotInheritable Class LiveRefreshIndicator
    Inherits Control
    Implements IThemeable

    Private Const MinSpinMs As Double = 900.0
    Private Const FlashMs As Double = 1400.0

    Private ReadOnly _tip As New ToolTip With {.InitialDelay = 250, .ShowAlways = True}
    Private ReadOnly _timer As New Timer With {.Interval = 16}
    Private ReadOnly _spinClock As New Stopwatch()
    Private ReadOnly _flashClock As New Stopwatch()
    Private _progress As Double
    Private _refreshing As Boolean
    Private _stopRequested As Boolean
    Private _failed As Boolean
    Private _paused As Boolean
    Private _pausedReason As String = ""
    Private _lastUpdated As DateTime = DateTime.Now
    Private _intervalSeconds As Integer = 30

    Public Sub New()
        SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or
                 ControlStyles.ResizeRedraw Or ControlStyles.UserPaint Or ControlStyles.SupportsTransparentBackColor, True)
        BackColor = Color.Transparent
        Size = New Size(40, 44)
        Margin = New Padding(2, 0, 2, 0)
        TabStop = False
        AccessibleRole = AccessibleRole.Animation
        AccessibleName = "Auto-refresh"
        AddHandler _timer.Tick, AddressOf Tick
        UpdateTip()
    End Sub

    ''' <summary>Seconds between refreshes (only for the tooltip).</summary>
    Public Property IntervalSeconds As Integer
        Get
            Return _intervalSeconds
        End Get
        Set(value As Integer)
            _intervalSeconds = Math.Max(1, value)
            UpdateTip()
        End Set
    End Property

    ''' <summary>How far along the wait for the next refresh is (0 to 1); drawn as the ring.</summary>
    Public Sub SetProgress(fraction As Double)
        fraction = Math.Max(0.0, Math.Min(1.0, fraction))
        If Math.Abs(fraction - _progress) < 0.001 Then Return
        _progress = fraction
        If Not _refreshing Then Invalidate()
    End Sub

    ''' <summary>True while the page reloads: the glyph spins (at least a moment, so it is seen).</summary>
    Public Sub BeginRefresh()
        _refreshing = True
        _stopRequested = False
        _spinClock.Restart()
        _timer.Start()
        UpdateTip()
    End Sub

    ''' <summary>The reload finished: stop spinning, then blink green (or turn amber when it failed).</summary>
    Public Sub EndRefresh(success As Boolean)
        _failed = Not success
        If success Then _lastUpdated = DateTime.Now
        _progress = 0
        _stopRequested = True
        If Not _refreshing Then FinishSpin()
        UpdateTip()
    End Sub

    ''' <summary>The page was loaded fresh (navigation): restart the ring without spinning.</summary>
    Public Sub MarkFresh()
        _failed = False
        _lastUpdated = DateTime.Now
        _progress = 0
        UpdateTip()
        Invalidate()
    End Sub

    ''' <summary>Grey and still while the page has nothing to refresh, or a dialog is open.</summary>
    Public Sub SetPaused(paused As Boolean, Optional reason As String = Nothing)
        Dim why = If(reason, "")
        If _paused = paused AndAlso _pausedReason = why Then Return
        _paused = paused
        _pausedReason = why
        UpdateTip()
        Invalidate()
    End Sub

    Private Sub FinishSpin()
        _refreshing = False
        _stopRequested = False
        _spinClock.Reset()
        If Not _failed Then
            _flashClock.Restart()
            _timer.Start()
        End If
        Invalidate()
    End Sub

    Private Sub Tick(sender As Object, e As EventArgs)
        If _refreshing AndAlso _stopRequested AndAlso _spinClock.Elapsed.TotalMilliseconds >= MinSpinMs Then FinishSpin()
        If Not _refreshing AndAlso (Not _flashClock.IsRunning OrElse _flashClock.Elapsed.TotalMilliseconds > FlashMs) Then
            _flashClock.Reset()
            _timer.Stop()
        End If
        Invalidate()
    End Sub

    Private Sub UpdateTip()
        Dim text As String
        If _paused Then
            text = If(_pausedReason.Length > 0, _pausedReason, "Auto-refresh is paused")
        ElseIf _refreshing Then
            text = "Refreshing…"
        Else
            text = "Auto-refresh every " & _intervalSeconds.ToString(CultureInfo.InvariantCulture) & " s" & Environment.NewLine &
                   If(_failed, "The last refresh failed; trying again.", "Updated " & _lastUpdated.ToString("h:mm:ss tt", CultureInfo.InvariantCulture))
        End If
        _tip.SetToolTip(Me, text)
        AccessibleDescription = text
    End Sub

    Public Sub ApplyTheme(p As ModulePalette) Implements IThemeable.ApplyTheme
        Invalidate()
    End Sub

    Protected Overrides Sub OnMouseEnter(e As EventArgs)
        MyBase.OnMouseEnter(e)
        UpdateTip()
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g = e.Graphics
        g.SmoothingMode = SmoothingMode.AntiAlias
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit
        Dim accent = Theme.Current.Accent
        Dim d = 26
        Dim ring As New RectangleF((Width - d) / 2.0F, (Height - d) / 2.0F, d, d)
        Dim center As New PointF(ring.X + d / 2.0F, ring.Y + d / 2.0F)
        Dim ms = _spinClock.Elapsed.TotalMilliseconds

        ' Track.
        Using pen As New Pen(If(_paused, Theme.Subtle, Theme.Border), 2.0F)
            g.DrawEllipse(pen, ring)
        End Using

        ' Ring: spinning arc while refreshing, else the countdown to the next refresh.
        Dim ringColor = If(_failed, Theme.FromHex("#D97706"), accent)
        If _refreshing Then
            Using pen As New Pen(ringColor, 2.0F) With {.StartCap = LineCap.Round, .EndCap = LineCap.Round}
                g.DrawArc(pen, ring, CSng((ms * 0.42) Mod 360.0), 100.0F)
            End Using
        ElseIf Not _paused AndAlso _progress > 0.005 Then
            Using pen As New Pen(Theme.WithAlpha(ringColor, If(_failed, 230, 150)), 2.0F) With {.StartCap = LineCap.Round, .EndCap = LineCap.Round}
                g.DrawArc(pen, ring, -90.0F, CSng(360.0 * _progress))
            End Using
        ElseIf _failed Then
            Using pen As New Pen(ringColor, 2.0F)
                g.DrawEllipse(pen, ring)
            End Using
        End If

        ' Glyph (rotates while refreshing).
        Dim glyphColor = If(_paused, Theme.BorderStrong, If(_refreshing, accent, Theme.Muted))
        Dim state = g.Save()
        g.TranslateTransform(center.X, center.Y)
        If _refreshing Then g.RotateTransform(CSng((ms * 0.36) Mod 360.0))
        Using sf As New StringFormat With {.Alignment = StringAlignment.Center, .LineAlignment = StringAlignment.Center},
              b As New SolidBrush(glyphColor)
            g.DrawString(Icons.Refresh, Icons.GetFont(9.5F), b, New RectangleF(-11.0F, -11.0F, 22.0F, 22.0F), sf)
        End Using
        g.Restore(state)

        ' Green dot after a good refresh, fading out.
        If _flashClock.IsRunning Then
            Dim t = Math.Min(1.0, _flashClock.Elapsed.TotalMilliseconds / FlashMs)
            Dim alpha = CInt(255 * (1.0 - t * t))
            Dim r = 3.5F
            Dim dot As New PointF(ring.Right - 3.0F, ring.Top + 3.0F)
            Using b As New SolidBrush(Theme.WithAlpha(Theme.Card, alpha))
                g.FillEllipse(b, dot.X - r - 1.5F, dot.Y - r - 1.5F, (r + 1.5F) * 2, (r + 1.5F) * 2)
            End Using
            Using b As New SolidBrush(Theme.WithAlpha(Theme.Success, alpha))
                g.FillEllipse(b, dot.X - r, dot.Y - r, r * 2, r * 2)
            End Using
        End If
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then
            _timer.Stop()
            _timer.Dispose()
            _tip.Dispose()
        End If
        MyBase.Dispose(disposing)
    End Sub

End Class
