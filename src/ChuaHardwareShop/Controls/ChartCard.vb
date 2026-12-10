Option Strict On
Option Explicit On

Imports System.ComponentModel
Imports System.Drawing.Drawing2D
Imports System.Windows.Forms.DataVisualization.Charting

''' <summary>One series for <see cref="ChartCard.ConfigureColumn(IList(Of String), IList(Of ChartSeriesData), Boolean)"/>.</summary>
Public Class ChartSeriesData
    Public Property Name As String = ""
    Public Property Values As IList(Of Decimal) = New List(Of Decimal)
    ''' <summary>Empty = accent (first series) or a lighter accent shade.</summary>
    Public Property SeriesColor As Color?

    Public Sub New()
    End Sub

    Public Sub New(name As String, values As IList(Of Decimal), Optional seriesColor As Color? = Nothing)
        Me.Name = name
        Me.Values = values
        Me.SeriesColor = seriesColor
    End Sub
End Class

''' <summary>
''' Card with a title, subtitle, optional chip filter and a flat MS Chart (Plan.md 7.1 chart style).
''' Use one of the Configure* methods to fill it; the last one is re-run when the module palette changes.
''' </summary>
Public Class ChartCard
    Inherits ShadowPanel

    Private ReadOnly _header As New CardHeader()
    Private ReadOnly _body As New Panel With {.Dock = DockStyle.Fill, .BackColor = Theme.Card}
    ' MS Chart throws when its height reaches 0 (tiny or minimized windows): keep a minimum size.
    Private ReadOnly _chart As New Chart With {.Dock = DockStyle.Fill, .MinimumSize = New Size(40, 40)}
    Private ReadOnly _empty As New EmptyState With {.Dock = DockStyle.Fill, .Visible = False, .Icon = Icons.Chart}
    Private ReadOnly _skeleton As New SkeletonBlock With {.Dock = DockStyle.Fill, .Visible = False}
    Private _chips As ChipGroup
    Private _lastConfigure As Action
    Private _isLoading As Boolean

    ' Doughnut centre caption (drawn in PostPaint).
    Private _centerValue As String
    Private _centerCaption As String

    ''' <summary>Raised when the user picks another chip.</summary>
    Public Event FilterChanged As EventHandler

    Public Sub New()
        UiHelpers.EnableDoubleBuffer(_chart)
        _body.Padding = New Padding(0, 8, 0, 0)
        _body.Controls.Add(_chart)
        _body.Controls.Add(_empty)
        _body.Controls.Add(_skeleton)
        ' The first control added docks last: body (Fill) first, header (Top) after it.
        Controls.Add(_body)
        Controls.Add(_header)
        AddHandler _chart.PostPaint, AddressOf Chart_PostPaint
        ResetChart()
    End Sub

#Region "Properties"

    <Category("Appearance")>
    Public Property Title As String
        Get
            Return _header.Title
        End Get
        Set(value As String)
            _header.Title = value
        End Set
    End Property

    <Category("Appearance")>
    Public Property Subtitle As String
        Get
            Return _header.Subtitle
        End Get
        Set(value As String)
            _header.Subtitle = value
        End Set
    End Property

    <Browsable(False)>
    Public ReadOnly Property Chart As Chart
        Get
            Return _chart
        End Get
    End Property

    <Browsable(False)>
    Public ReadOnly Property Header As CardHeader
        Get
            Return _header
        End Get
    End Property

    ''' <summary>The chip filter, or Nothing until <see cref="SetChips"/> is called.</summary>
    <Browsable(False)>
    Public ReadOnly Property Chips As ChipGroup
        Get
            Return _chips
        End Get
    End Property

    <Browsable(False), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)>
    Public Property IsLoading As Boolean
        Get
            Return _isLoading
        End Get
        Set(value As Boolean)
            _isLoading = value
            _skeleton.Visible = value
            If value Then
                _skeleton.BringToFront()
                _empty.Visible = False
            End If
            _chart.Visible = Not value AndAlso Not _empty.Visible
        End Set
    End Property

#End Region

    ''' <summary>Adds (or replaces) the chip filter in the header. The first chip is selected.</summary>
    Public Sub SetChips(ParamArray items As String())
        If _chips Is Nothing Then
            _chips = New ChipGroup()
            AddHandler _chips.SelectedIndexChanged, Sub(s, e) RaiseEvent FilterChanged(Me, EventArgs.Empty)
            _header.Actions.Controls.Add(_chips)
        End If
        _chips.SetItems(items)
        _header.PerformLayout()
    End Sub

    ''' <summary>Hides the chart and shows a message instead.</summary>
    Public Sub ShowEmpty(message As String, Optional title As String = "")
        _empty.Title = title
        _empty.Message = message
        _empty.Visible = True
        _empty.BringToFront()
        _chart.Visible = False
    End Sub

    Public Sub HideEmpty()
        _empty.Visible = False
        _chart.Visible = Not _isLoading
    End Sub

    Public Overrides Sub ApplyTheme(p As ModulePalette)
        MyBase.ApplyTheme(p)
        If _lastConfigure IsNot Nothing Then _lastConfigure()
    End Sub

#Region "Chart presets"

    ''' <summary>
    ''' Sales-trend style: accent spline, 2 px line, gradient fill, a marker on the last point. With
    ''' <paramref name="comparison"/> a dashed muted line (the period before) is drawn behind it and a legend shows both.
    ''' </summary>
    Public Sub ConfigureSplineArea(labels As IList(Of String), values As IList(Of Decimal), seriesName As String, peso As Boolean,
                                   Optional comparison As IList(Of Decimal) = Nothing, Optional comparisonName As String = Nothing)
        _lastConfigure = Sub() ConfigureSplineArea(labels, values, seriesName, peso, comparison, comparisonName)
        Dim p = Theme.Current
        ResetChart()
        Dim area = AddArea(peso)
        area.AxisX.Interval = Math.Max(1, Math.Ceiling(labels.Count / 8.0))
        Dim compare = comparison IsNot Nothing AndAlso comparison.Count > 0

        If compare Then
            Dim prev As New Series(If(String.IsNullOrEmpty(comparisonName), "Previous", comparisonName)) With {
                .ChartType = SeriesChartType.Spline,
                .Color = Theme.Blend(Theme.Muted, Theme.Card, 0.25),
                .BorderWidth = 2,
                .BorderDashStyle = ChartDashStyle.Dash,
                .ToolTip = TooltipFormat(peso, True)
            }
            prev("LineTension") = "0.4"
            AddPoints(prev, labels, comparison)
            _chart.Series.Add(prev)
        End If

        Dim s As New Series(seriesName) With {
            .ChartType = SeriesChartType.SplineArea,
            .Color = Theme.WithAlpha(p.Accent, 38),
            .BackSecondaryColor = Theme.WithAlpha(p.Accent, 4),
            .BackGradientStyle = GradientStyle.TopBottom,
            .BorderColor = p.Accent,
            .BorderWidth = 2,
            .ToolTip = TooltipFormat(peso, compare)
        }
        s("LineTension") = "0.4"
        AddPoints(s, labels, values)
        If s.Points.Count > 0 Then
            With s.Points(s.Points.Count - 1)
                .MarkerStyle = MarkerStyle.Circle
                .MarkerSize = 8
                .MarkerColor = p.Accent
                .MarkerBorderColor = Color.White
                .MarkerBorderWidth = 2
            End With
        End If
        _chart.Series.Add(s)

        If compare Then
            _chart.Legends.Add(New Legend("Legend") With {
                .Docking = Docking.Top,
                .Alignment = StringAlignment.Far,
                .BackColor = Color.Transparent,
                .Font = Theme.FontCaption,
                .ForeColor = Theme.Muted,
                .IsTextAutoFit = False,
                .LegendItemOrder = LegendItemOrder.ReversedSeriesOrder
            })
        End If
        _chart.Invalidate()
    End Sub

    ''' <summary>One-series column chart.</summary>
    Public Sub ConfigureColumn(labels As IList(Of String), values As IList(Of Decimal), seriesName As String, peso As Boolean)
        ConfigureColumn(labels, New List(Of ChartSeriesData) From {New ChartSeriesData(seriesName, values)}, peso)
    End Sub

    ''' <summary>Column chart with one or more series (e.g. stock in vs out).</summary>
    Public Sub ConfigureColumn(labels As IList(Of String), seriesList As IList(Of ChartSeriesData), peso As Boolean)
        _lastConfigure = Sub() ConfigureColumn(labels, seriesList, peso)
        Dim p = Theme.Current
        ResetChart()
        Dim area = AddArea(peso)
        area.AxisX.Interval = Math.Max(1, Math.Ceiling(labels.Count / 12.0))
        Dim many = seriesList.Count > 1
        Dim shades = Theme.AccentShades(Math.Max(3, seriesList.Count + 1))

        For i = 0 To seriesList.Count - 1
            Dim data = seriesList(i)
            Dim c = If(data.SeriesColor.HasValue, data.SeriesColor.Value, If(i = 0, p.Accent, shades(Math.Min(shades.Length - 1, i + 1))))
            Dim s As New Series(If(String.IsNullOrEmpty(data.Name), "Series " & (i + 1), data.Name)) With {
                .ChartType = SeriesChartType.Column,
                .Color = c,
                .BorderWidth = 0,
                .ToolTip = TooltipFormat(peso, many)
            }
            s("PointWidth") = If(many, "0.7", "0.55")
            AddPoints(s, labels, data.Values)
            _chart.Series.Add(s)
        Next

        If many Then
            Dim lg As New Legend("Legend") With {
                .Docking = Docking.Top,
                .Alignment = StringAlignment.Far,
                .BackColor = Color.Transparent,
                .Font = Theme.FontCaption,
                .ForeColor = Theme.Muted,
                .IsTextAutoFit = False
            }
            _chart.Legends.Add(lg)
        End If
        _chart.Invalidate()
    End Sub

    ''' <summary>
    ''' Category split: doughnut in accent shades, labels off, legend on the right, total in the hole. With
    ''' <paramref name="showPercent"/> each legend row also shows its share, right-aligned ("Cement   34%").
    ''' </summary>
    Public Sub ConfigureDoughnut(labels As IList(Of String), values As IList(Of Decimal), centerCaption As String, peso As Boolean,
                                 Optional showPercent As Boolean = False)
        _lastConfigure = Sub() ConfigureDoughnut(labels, values, centerCaption, peso, showPercent)
        ResetChart()
        Dim area As New ChartArea("Main") With {.BackColor = Theme.Card}
        _chart.ChartAreas.Add(area)

        Dim s As New Series("Split") With {
            .ChartType = SeriesChartType.Doughnut,
            .IsValueShownAsLabel = False,
            .BorderColor = Color.White,
            .BorderWidth = 2,
            .ToolTip = "#VALX: " & If(peso, "#VAL{" & UiHelpers.PesoSign & "#,##0}", "#VAL{#,##0}") & " (#PERCENT{P0})",
            .LegendText = "#VALX"
        }
        s("DoughnutRadius") = "60"
        s("PieStartAngle") = "270"
        s("PieLabelStyle") = "Disabled"
        AddPoints(s, labels, values)
        Dim shades = Theme.AccentShades(Math.Max(1, s.Points.Count))
        For i = 0 To s.Points.Count - 1
            s.Points(i).Color = shades(i)
        Next
        _chart.Series.Add(s)

        Dim lg As New Legend("Legend") With {
            .Docking = Docking.Right,
            .Alignment = StringAlignment.Center,
            .BackColor = Color.Transparent,
            .Font = Theme.FontCaption,
            .ForeColor = Theme.TextSecondary,
            .IsTextAutoFit = False
        }
        If showPercent Then
            lg.CellColumns.Add(New LegendCellColumn With {
                .ColumnType = LegendCellColumnType.SeriesSymbol, .Alignment = ContentAlignment.MiddleCenter,
                .Margins = New Margins(0, 0, 15, 15)
            })
            lg.CellColumns.Add(New LegendCellColumn With {
                .ColumnType = LegendCellColumnType.Text, .Text = "#LEGENDTEXT", .Alignment = ContentAlignment.MiddleLeft,
                .ForeColor = Theme.TextSecondary
            })
            lg.CellColumns.Add(New LegendCellColumn With {
                .ColumnType = LegendCellColumnType.Text, .Text = "#PERCENT{P0}", .Alignment = ContentAlignment.MiddleRight,
                .ForeColor = Theme.Ink
            })
        End If
        _chart.Legends.Add(lg)

        Dim total = values.Sum()
        _centerValue = If(peso, UiHelpers.FormatPesoCompact(total), total.ToString("#,##0"))
        _centerCaption = centerCaption
        _chart.Invalidate()
    End Sub

#End Region

#Region "Chart helpers"

    Private Sub ResetChart()
        _chart.Series.Clear()
        _chart.ChartAreas.Clear()
        _chart.Legends.Clear()
        _chart.Titles.Clear()
        _chart.BackColor = Theme.Card
        _chart.BorderlineWidth = 0
        _chart.BorderlineDashStyle = ChartDashStyle.NotSet
        _chart.AntiAliasing = AntiAliasingStyles.All
        _chart.TextAntiAliasingQuality = TextAntiAliasingQuality.High
        _centerValue = Nothing
        _centerCaption = Nothing
    End Sub

    Private Function AddArea(peso As Boolean) As ChartArea
        Dim area As New ChartArea("Main") With {.BackColor = Theme.Card}
        area.Position.Auto = True
        With area.AxisX
            .MajorGrid.Enabled = False
            .MajorTickMark.Enabled = False
            .LineColor = Theme.Border
            .LabelStyle.Font = Theme.FontCaption
            .LabelStyle.ForeColor = Theme.Muted
            .IsMarginVisible = True
        End With
        With area.AxisY
            .MajorGrid.LineColor = Theme.GridLine
            .MajorTickMark.Enabled = False
            .LineColor = Color.Transparent
            .LabelStyle.Font = Theme.FontCaption
            .LabelStyle.ForeColor = Theme.Muted
            .LabelStyle.Format = If(peso, UiHelpers.PesoSign & "#,##0", "#,##0")
            ' Fewer gridlines when the plot is short (1366×768), instead of shrinking the labels to fit a fixed count.
            .IntervalAutoMode = IntervalAutoMode.VariableCount
            .IsLabelAutoFit = False
        End With
        _chart.ChartAreas.Add(area)
        Return area
    End Function

    Private Shared Function TooltipFormat(peso As Boolean, withSeries As Boolean) As String
        Dim valueText = If(peso, "#VAL{" & UiHelpers.PesoSign & "#,##0}", "#VAL{#,##0}")
        Return If(withSeries, "#SERIESNAME · ", "") & "#VALX: " & valueText
    End Function

    Private Shared Sub AddPoints(s As Series, labels As IList(Of String), values As IList(Of Decimal))
        Dim n = Math.Min(labels.Count, values.Count)
        For i = 0 To n - 1
            s.Points.AddXY(labels(i), CDbl(values(i)))
        Next
    End Sub

    ''' <summary>Draws the total in the doughnut hole, only when it fits.</summary>
    Private Sub Chart_PostPaint(sender As Object, e As ChartPaintEventArgs)
        If _centerValue Is Nothing OrElse TypeOf e.ChartElement IsNot ChartArea Then Return
        Dim area = DirectCast(e.ChartElement, ChartArea)
        Dim areaRect = e.ChartGraphics.GetAbsoluteRectangle(area.Position.ToRectangleF())
        Dim inner = area.InnerPlotPosition.ToRectangleF()
        Dim plot As RectangleF
        If inner.Width > 0 AndAlso inner.Height > 0 Then
            plot = New RectangleF(areaRect.X + areaRect.Width * inner.X / 100.0F, areaRect.Y + areaRect.Height * inner.Y / 100.0F,
                                  areaRect.Width * inner.Width / 100.0F, areaRect.Height * inner.Height / 100.0F)
        Else
            plot = areaRect
        End If
        Dim diameter = Math.Min(plot.Width, plot.Height)
        Dim hole = diameter * 0.4F * 0.92F           ' DoughnutRadius 60: the ring is 60 % of the radius
        Dim center As New PointF(plot.X + plot.Width / 2.0F, plot.Y + plot.Height / 2.0F)

        ' The chart renders into a transparent buffer, where TextRenderer's ClearType text smears:
        ' draw with GDI+ and grayscale anti-aliasing instead.
        Dim g = e.ChartGraphics.Graphics
        Dim oldHint = g.TextRenderingHint
        g.TextRenderingHint = Drawing.Text.TextRenderingHint.AntiAliasGridFit
        Using fmt = CType(StringFormat.GenericTypographic.Clone(), StringFormat)
            Dim valueSize = g.MeasureString(_centerValue, Theme.FontCardTitle, PointF.Empty, fmt)
            Dim captionSize = If(String.IsNullOrEmpty(_centerCaption), SizeF.Empty,
                                 g.MeasureString(_centerCaption, Theme.FontCaption, PointF.Empty, fmt))
            Dim blockHeight = valueSize.Height + If(captionSize.IsEmpty, 0.0F, captionSize.Height + 2.0F)
            If Math.Max(valueSize.Width, captionSize.Width) <= hole AndAlso blockHeight <= hole * 0.8F Then
                Dim y = center.Y - blockHeight / 2.0F
                Using ink As New SolidBrush(Theme.Ink), muted As New SolidBrush(Theme.Muted)
                    g.DrawString(_centerValue, Theme.FontCardTitle, ink, center.X - valueSize.Width / 2.0F, y, fmt)
                    If Not captionSize.IsEmpty Then
                        g.DrawString(_centerCaption, Theme.FontCaption, muted, center.X - captionSize.Width / 2.0F, y + valueSize.Height + 2.0F, fmt)
                    End If
                End Using
            End If
        End Using
        g.TextRenderingHint = oldHint
    End Sub

#End Region

End Class
