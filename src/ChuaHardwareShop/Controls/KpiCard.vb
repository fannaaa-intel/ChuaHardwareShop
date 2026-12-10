Option Strict On
Option Explicit On

Imports System.ComponentModel
Imports System.Drawing.Drawing2D
Imports System.Globalization

Public Enum KpiValueFormat
    Number
    Peso
    Percent
End Enum

''' <summary>
''' Dashboard KPI tile (Plan.md 7.1), painted in one pass (no child controls):
''' row 1 = 36 px icon chip, label, delta pill; row 2 = big value and an optional sparkline.
''' The value counts up over 400 ms the first time it is set. Clickable by default.
''' </summary>
Public Class KpiCard
    Inherits ShadowPanel

    Public Const DefaultCardHeight As Integer = 116
    Private Const ChipSize As Integer = 36
    Private Const AnimationMs As Double = 400.0

    Private _module As AppModule?
    Private _icon As String = Icons.Chart
    Private _label As String = "KPI"
    Private _value As Decimal
    Private _shownValue As Decimal
    Private _format As KpiValueFormat = KpiValueFormat.Number
    Private _decimals As Integer
    Private _delta As Decimal?
    Private _deltaCaption As String = "vs yesterday"
    Private _higherIsBetter As Boolean = True
    Private _sparkline As IList(Of Decimal)
    Private _isLoading As Boolean
    Private _hasAnimated As Boolean

    Private ReadOnly _timer As New Timer With {.Interval = 15}
    Private ReadOnly _animClock As New Stopwatch()
    Private _animFrom As Decimal

    Public Sub New()
        Padding = New Padding(16, 14, 16, 12)
        Height = DefaultCardHeight
        Clickable = True
        AddHandler _timer.Tick, AddressOf Timer_Tick
    End Sub

#Region "Properties"

    ''' <summary>Pins the card to one module's colors. Empty = follow the current module.</summary>
    <Browsable(False), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)>
    Public Property [Module] As AppModule?
        Get
            Return _module
        End Get
        Set(value As AppModule?)
            _module = value
            Invalidate()
        End Set
    End Property

    Protected Overrides ReadOnly Property CardPalette As ModulePalette
        Get
            Return If(_module.HasValue, Theme.Palette(_module.Value), Theme.Current)
        End Get
    End Property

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

    <Category("Appearance")>
    Public Property Label As String
        Get
            Return _label
        End Get
        Set(value As String)
            _label = If(value, "")
            Invalidate()
        End Set
    End Property

    ''' <summary>The number shown. Setting it animates only on the first load; use <see cref="SetValue"/> to choose.</summary>
    <Category("Data")>
    Public Property Value As Decimal
        Get
            Return _value
        End Get
        Set(v As Decimal)
            SetValue(v, Not _hasAnimated)
        End Set
    End Property

    <Category("Data"), DefaultValue(GetType(KpiValueFormat), "Number")>
    Public Property ValueFormat As KpiValueFormat
        Get
            Return _format
        End Get
        Set(v As KpiValueFormat)
            _format = v
            Invalidate()
        End Set
    End Property

    <Category("Data"), DefaultValue(0)>
    Public Property Decimals As Integer
        Get
            Return _decimals
        End Get
        Set(v As Integer)
            _decimals = Math.Max(0, Math.Min(4, v))
            Invalidate()
        End Set
    End Property

    ''' <summary>Change in percent (12.4 = +12.4 %). Empty hides the pill.</summary>
    <Browsable(False), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)>
    Public Property Delta As Decimal?
        Get
            Return _delta
        End Get
        Set(v As Decimal?)
            _delta = v
            Invalidate()
        End Set
    End Property

    <Category("Data"), DefaultValue("vs yesterday")>
    Public Property DeltaCaption As String
        Get
            Return _deltaCaption
        End Get
        Set(v As String)
            _deltaCaption = If(v, "")
            Invalidate()
        End Set
    End Property

    ''' <summary>False for numbers where going up is bad (low stock, returns): the pill turns red on a rise.</summary>
    <Category("Data"), DefaultValue(True)>
    Public Property HigherIsBetter As Boolean
        Get
            Return _higherIsBetter
        End Get
        Set(v As Boolean)
            _higherIsBetter = v
            Invalidate()
        End Set
    End Property

    ''' <summary>Small trend line on the right of the value. Nothing or fewer than 2 points hides it.</summary>
    <Browsable(False), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)>
    Public Property Sparkline As IList(Of Decimal)
        Get
            Return _sparkline
        End Get
        Set(v As IList(Of Decimal))
            _sparkline = v
            Invalidate()
        End Set
    End Property

    ''' <summary>Shows painted skeleton bars instead of the content.</summary>
    <Browsable(False), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)>
    Public Property IsLoading As Boolean
        Get
            Return _isLoading
        End Get
        Set(v As Boolean)
            _isLoading = v
            UpdateTimer()
            Invalidate()
        End Set
    End Property

#End Region

#Region "Value and animation"

    ''' <summary>Sets the value; with <paramref name="animate"/> it counts up from 0 over 400 ms (cubic ease-out).</summary>
    Public Sub SetValue(v As Decimal, animate As Boolean)
        _value = v
        If animate Then
            _hasAnimated = True
            _animFrom = 0D
            _shownValue = 0D
            _animClock.Restart()
        Else
            _animClock.Reset()
            _shownValue = v
        End If
        UpdateTimer()
        Invalidate()
    End Sub

    ''' <summary>Counts up to the current value again.</summary>
    Public Sub ReplayAnimation()
        SetValue(_value, True)
    End Sub

    Private Sub Timer_Tick(sender As Object, e As EventArgs)
        If _animClock.IsRunning Then
            Dim t = Math.Min(1.0, _animClock.ElapsedMilliseconds / AnimationMs)
            Dim eased = 1.0 - Math.Pow(1.0 - t, 3)              ' cubic ease-out
            _shownValue = _animFrom + (_value - _animFrom) * CDec(eased)
            If t >= 1.0 Then
                _shownValue = _value
                _animClock.Reset()
            End If
        End If
        UpdateTimer()
        Invalidate()
    End Sub

    Private Sub UpdateTimer()
        Dim needed = (_animClock.IsRunning OrElse _isLoading) AndAlso Visible
        If needed Then
            _timer.Interval = If(_animClock.IsRunning, 15, 40)
            If Not _timer.Enabled Then _timer.Start()
        ElseIf _timer.Enabled Then
            _timer.Stop()
        End If
    End Sub

    Protected Overrides Sub OnVisibleChanged(e As EventArgs)
        MyBase.OnVisibleChanged(e)
        UpdateTimer()
    End Sub

    ''' <summary>The value as text: "₱12,450", "1,204", "8.5%".</summary>
    Public Function FormatValue(v As Decimal) As String
        Select Case _format
            Case KpiValueFormat.Peso
                Return UiHelpers.FormatPeso(v, _decimals)
            Case KpiValueFormat.Percent
                Return v.ToString("N" & _decimals, CultureInfo.InvariantCulture) & "%"
            Case Else
                Return v.ToString("N" & _decimals, CultureInfo.InvariantCulture)
        End Select
    End Function

#End Region

#Region "Painting"

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        MyBase.OnPaint(e)
        Dim g = e.Graphics
        Dim p = CardPalette
        Dim r = DisplayRectangle
        If r.Width <= 0 OrElse r.Height <= 0 Then Return

        Dim chip As New Rectangle(r.X, r.Y, ChipSize, ChipSize)
        Dim valueTop = chip.Bottom + 4
        Dim valueRect As New Rectangle(r.X, valueTop, r.Width, Math.Max(0, r.Bottom - valueTop))

        If _isLoading Then
            SkeletonBlock.PaintSkeleton(g, chip, 10)
            SkeletonBlock.PaintSkeleton(g, New Rectangle(chip.Right + 12, chip.Y + 12, Math.Min(110, r.Width \ 3), 12), 6)
            SkeletonBlock.PaintSkeleton(g, New Rectangle(r.X, valueTop + 10, Math.Min(150, r.Width \ 2), 22), 8)
            Return
        End If

        ' Row 1: icon chip.
        g.SmoothingMode = SmoothingMode.AntiAlias
        Using path = UiHelpers.RoundedRect(New RectangleF(chip.X, chip.Y, chip.Width, chip.Height), 10.0F)
            Using b As New SolidBrush(p.Surface)
                g.FillPath(b, path)
            End Using
        End Using
        g.SmoothingMode = SmoothingMode.None
        Icons.Draw(g, _icon, chip, p.Accent, 13.0F)

        ' Row 1: delta pill on the right (long form, else short form, else none).
        Dim labelLeft = chip.Right + 12
        Dim labelRight = r.Right
        If _delta.HasValue Then
            Dim d = _delta.Value
            Dim arrow = If(d > 0, ChrW(&H25B2), If(d < 0, ChrW(&H25BC), ChrW(&H2013)))
            Dim pct = arrow & " " & Math.Abs(d).ToString("0.#", CultureInfo.InvariantCulture) & "%"
            Dim longText = If(_deltaCaption.Length > 0, pct & " " & _deltaCaption, pct)
            Dim kind = If(d = 0, BadgeKind.Neutral, If((d > 0) = _higherIsBetter, BadgeKind.Success, BadgeKind.Danger))
            Dim minLabel = Math.Min(90, TextRenderer.MeasureText(_label, Theme.FontLabel).Width)
            Dim pillText = longText
            Dim pillSize = StatusBadge.MeasureBadge(pillText, Theme.FontCaptionSemibold, False)
            If labelLeft + minLabel + 8 + pillSize.Width > r.Right Then
                pillText = pct
                pillSize = StatusBadge.MeasureBadge(pillText, Theme.FontCaptionSemibold, False)
            End If
            If labelLeft + 24 + pillSize.Width <= r.Right Then
                Dim pill As New Rectangle(r.Right - pillSize.Width, chip.Y + (ChipSize - pillSize.Height) \ 2, pillSize.Width, pillSize.Height)
                StatusBadge.DrawBadge(g, pill, pillText, kind, False)
                labelRight = pill.X - 8
            End If
        End If
        TextRenderer.DrawText(g, _label, Theme.FontLabel, New Rectangle(labelLeft, chip.Y, Math.Max(0, labelRight - labelLeft), ChipSize),
                              Theme.Muted, TextFormatFlags.VerticalCenter Or TextFormatFlags.Left Or TextFormatFlags.SingleLine Or
                              TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix Or TextFormatFlags.NoPadding)

        ' Row 2: value, compact when the full peso text does not fit.
        Dim text = FormatValue(_shownValue)
        Dim textSize = TextRenderer.MeasureText(text, Theme.FontKpi, Size.Empty, TextFormatFlags.NoPadding)
        If _format = KpiValueFormat.Peso AndAlso textSize.Width > r.Width - 8 Then
            text = UiHelpers.FormatPesoCompact(_shownValue)
            textSize = TextRenderer.MeasureText(text, Theme.FontKpi, Size.Empty, TextFormatFlags.NoPadding)
        End If
        ' Width of the final value, so the sparkline does not jump while counting up.
        Dim finalWidth = Math.Max(textSize.Width, TextRenderer.MeasureText(FormatValue(_value), Theme.FontKpi, Size.Empty, TextFormatFlags.NoPadding).Width)
        TextRenderer.DrawText(g, text, Theme.FontKpi, valueRect, Theme.Ink,
                              TextFormatFlags.VerticalCenter Or TextFormatFlags.Left Or TextFormatFlags.SingleLine Or
                              TextFormatFlags.NoPrefix Or TextFormatFlags.NoPadding)

        ' Row 2: sparkline in the space left over (at least 48 px).
        If _sparkline IsNot Nothing AndAlso _sparkline.Count >= 2 Then
            Dim sparkLeft = r.X + Math.Min(finalWidth, r.Width) + 16
            Dim room = r.Right - sparkLeft
            If room >= 48 Then
                Dim w = Math.Min(room, 132)
                Dim h = Math.Min(valueRect.Height - 8, 30)
                If h >= 12 Then
                    DrawSparkline(g, New Rectangle(r.Right - w, valueRect.Y + (valueRect.Height - h) \ 2, w, h), p.Accent)
                End If
            End If
        End If
    End Sub

    Private Sub DrawSparkline(g As Graphics, area As Rectangle, accent As Color)
        Dim values = _sparkline
        Dim min = values.Min()
        Dim max = values.Max()
        Dim span = If(max = min, 1D, max - min)
        Dim pts(values.Count - 1) As PointF
        For i = 0 To values.Count - 1
            Dim x = area.X + CSng(area.Width * i / (values.Count - 1))
            Dim y = area.Bottom - CSng((values(i) - min) / span) * area.Height
            If max = min Then y = area.Y + area.Height / 2.0F
            pts(i) = New PointF(x, y)
        Next

        g.SmoothingMode = SmoothingMode.AntiAlias
        Using fill As New GraphicsPath()
            fill.AddCurve(pts, 0.4F)
            fill.AddLine(pts(pts.Length - 1).X, pts(pts.Length - 1).Y, area.Right, area.Bottom + 2)
            fill.AddLine(area.Right, area.Bottom + 2, area.X, area.Bottom + 2)
            fill.CloseFigure()
            Using b As New LinearGradientBrush(New Rectangle(area.X, area.Y - 1, area.Width, area.Height + 4),
                                               Theme.WithAlpha(accent, 60), Theme.WithAlpha(accent, 0), LinearGradientMode.Vertical)
                g.FillPath(b, fill)
            End Using
        End Using
        Using pen As New Pen(accent, 1.75F) With {.LineJoin = LineJoin.Round, .StartCap = LineCap.Round, .EndCap = LineCap.Round}
            g.DrawCurve(pen, pts, 0.4F)
        End Using
        Dim last = pts(pts.Length - 1)
        Using b As New SolidBrush(accent)
            g.FillEllipse(b, last.X - 2.5F, last.Y - 2.5F, 5.0F, 5.0F)
        End Using
        g.SmoothingMode = SmoothingMode.None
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
