Option Strict On
Option Explicit On

Imports System.ComponentModel
Imports System.Drawing.Drawing2D

''' <summary>
''' Products as cards: photo (or a placeholder tile), stock badge, sizes chip, category, name, SKU, price and a
''' stock meter. Columns follow the width; only visible cards are painted. Click selects, double-click / Enter
''' activates, arrow keys move. Photos load in the background through <see cref="ProductImages"/>.
''' </summary>
Public Class ProductGallery
    Inherits ScrollableControl
    Implements IThemeable

    Private Const CardMinWidth As Integer = 214
    Private Const Gap As Integer = 16
    Private Const Pad As Integer = 6
    Private Const InfoHeight As Integer = 124
    Private Const Radius As Integer = 12
    Private Const ImageRatio As Double = 0.7

    Private _items As IList(Of Product) = New List(Of Product)()
    Private _selected As Integer = -1
    Private _hover As Integer = -1
    Private _loading As Boolean
    Private _emptyMessage As String = "No products match these filters."
    Private _palette As ModulePalette = Theme.Current
    Private _imageVersion As Integer
    Private ReadOnly _shimmer As New Timer With {.Interval = 50}
    Private _shimmerPhase As Single

    ' layout
    Private _cols As Integer = 1
    Private _cardW As Integer = CardMinWidth
    Private _imgH As Integer = 150
    Private _cardH As Integer = 274

    Public Event SelectionChanged As EventHandler
    Public Event ItemActivated As EventHandler

    Public Sub New()
        SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or ControlStyles.UserPaint Or
                 ControlStyles.ResizeRedraw Or ControlStyles.Selectable, True)
        AutoScroll = True
        ModernScroll.Attach(Me)
        BackColor = Theme.Card
        TabStop = True
        AddHandler _shimmer.Tick,
            Sub(s, e)
                _shimmerPhase = (_shimmerPhase + 0.04F) Mod 1.0F
                Invalidate()
            End Sub
    End Sub

#Region "Properties"

    <Browsable(False), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)>
    Public ReadOnly Property Items As IList(Of Product)
        Get
            Return _items
        End Get
    End Property

    <Category("Appearance"), DefaultValue("No products match these filters.")>
    Public Property EmptyMessage As String
        Get
            Return _emptyMessage
        End Get
        Set(value As String)
            _emptyMessage = If(value, "")
            Invalidate()
        End Set
    End Property

    ''' <summary>Shows skeleton cards while True.</summary>
    <Browsable(False), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)>
    Public Property IsLoading As Boolean
        Get
            Return _loading
        End Get
        Set(value As Boolean)
            _loading = value
            UpdateShimmer()
            Invalidate()
        End Set
    End Property

    <Browsable(False), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)>
    Public ReadOnly Property SelectedItem As Product
        Get
            Return If(_selected >= 0 AndAlso _selected < _items.Count, _items(_selected), Nothing)
        End Get
    End Property

#End Region

#Region "Data and selection"

    ''' <summary>Shows <paramref name="items"/> (selection cleared) and starts loading their photos.</summary>
    ''' <param name="keepScroll">True for an auto-refresh: stay where the user scrolled to.</param>
    Public Sub SetItems(items As IList(Of Product), Optional keepScroll As Boolean = False)
        Dim scroll = New Point(-AutoScrollPosition.X, -AutoScrollPosition.Y)
        _items = If(items, New List(Of Product)())
        _selected = -1
        _hover = -1
        AutoScrollPosition = Point.Empty
        UpdateLayoutMetrics()
        If keepScroll Then AutoScrollPosition = scroll
        UpdateShimmer()
        Invalidate()
        RaiseEvent SelectionChanged(Me, EventArgs.Empty)
        LoadPhotosAsync()
    End Sub

    ''' <summary>Selects (and scrolls to) the first product that matches; clears the selection when none does.</summary>
    Public Sub SelectWhere(match As Func(Of Product, Boolean))
        Dim index = -1
        For i = 0 To _items.Count - 1
            If match(_items(i)) Then
                index = i
                Exit For
            End If
        Next
        SetSelected(index)
    End Sub

    Private Sub SetSelected(index As Integer)
        If index >= _items.Count Then index = _items.Count - 1
        If index = _selected Then Return
        _selected = index
        If index >= 0 Then EnsureVisible(index)
        Invalidate()
        RaiseEvent SelectionChanged(Me, EventArgs.Empty)
    End Sub

    Private Async Sub LoadPhotosAsync()
        _imageVersion += 1
        Dim version = _imageVersion
        Dim list = _items.ToList()
        If Not list.Any(Function(p) p.HasImage) Then Return
        Dim loaded As Boolean
        Try
            loaded = Await Task.Run(Function() ProductImages.LoadThumbnails(list))
        Catch ex As Exception
            Trace.TraceWarning("Product photos could not be loaded: " & ex.Message)
            Return
        End Try
        If IsDisposed OrElse version <> _imageVersion Then Return
        UpdateShimmer()
        If loaded Then Invalidate()
    End Sub

    ''' <summary>The shimmer runs while skeletons or not-yet-loaded photos are on screen.</summary>
    Private Sub UpdateShimmer()
        Dim waiting = _loading OrElse _items.Any(Function(p) p.HasImage AndAlso ProductImages.TryGetThumbnail(p) Is Nothing)
        _shimmer.Enabled = waiting AndAlso Visible
    End Sub

    Protected Overrides Sub OnVisibleChanged(e As EventArgs)
        MyBase.OnVisibleChanged(e)
        UpdateShimmer()
    End Sub

#End Region

#Region "Layout"

    Private Sub UpdateLayoutMetrics()
        Dim avail = Math.Max(CardMinWidth, ClientSize.Width - Pad * 2)
        _cols = Math.Max(1, (avail + Gap) \ (CardMinWidth + Gap))
        _cardW = (avail - Gap * (_cols - 1)) \ _cols
        _imgH = CInt(_cardW * ImageRatio)
        _cardH = _imgH + InfoHeight
        Dim count = If(_loading, 0, _items.Count)
        Dim rows = If(count = 0, 0, (count + _cols - 1) \ _cols)
        Dim total = If(rows = 0, 0, Pad * 2 + rows * _cardH + (rows - 1) * Gap)
        If AutoScrollMinSize.Height <> total Then AutoScrollMinSize = New Size(0, total)
    End Sub

    Protected Overrides Sub OnResize(e As EventArgs)
        MyBase.OnResize(e)
        UpdateLayoutMetrics()
        Invalidate()
    End Sub

    Private Function CardRect(index As Integer) As Rectangle
        Dim col = index Mod _cols
        Dim row = index \ _cols
        Return New Rectangle(Pad + col * (_cardW + Gap), Pad + row * (_cardH + Gap) + AutoScrollPosition.Y, _cardW, _cardH)
    End Function

    Private Function HitTest(pt As Point) As Integer
        If _loading Then Return -1
        For i = FirstVisible() To LastVisible()
            If CardRect(i).Contains(pt) Then Return i
        Next
        Return -1
    End Function

    Private Function FirstVisible() As Integer
        Dim row = Math.Max(0, (-AutoScrollPosition.Y - Pad) \ (_cardH + Gap))
        Return Math.Min(_items.Count, row * _cols)
    End Function

    Private Function LastVisible() As Integer
        Dim row = (-AutoScrollPosition.Y + ClientSize.Height) \ (_cardH + Gap)
        Return Math.Min(_items.Count - 1, (row + 1) * _cols - 1)
    End Function

    Private Sub EnsureVisible(index As Integer)
        Dim r = CardRect(index)
        Dim y = -AutoScrollPosition.Y
        If r.Top < Pad Then
            AutoScrollPosition = New Point(0, y + r.Top - Pad)
        ElseIf r.Bottom > ClientSize.Height - Pad Then
            AutoScrollPosition = New Point(0, y + r.Bottom - ClientSize.Height + Pad)
        End If
    End Sub

    Protected Overrides Sub OnScroll(se As ScrollEventArgs)
        MyBase.OnScroll(se)
        Invalidate()
    End Sub

    Protected Overrides Sub OnMouseWheel(e As MouseEventArgs)
        MyBase.OnMouseWheel(e)
        _hover = HitTest(e.Location)
        Invalidate()
    End Sub

#End Region

#Region "Mouse and keyboard"

    Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
        MyBase.OnMouseMove(e)
        Dim hit = HitTest(e.Location)
        If hit <> _hover Then
            _hover = hit
            Cursor = If(hit >= 0, Cursors.Hand, Cursors.Default)
            Invalidate()
        End If
    End Sub

    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        MyBase.OnMouseLeave(e)
        If _hover <> -1 Then
            _hover = -1
            Invalidate()
        End If
    End Sub

    Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
        MyBase.OnMouseDown(e)
        Focus()
        Dim hit = HitTest(e.Location)
        If hit >= 0 Then SetSelected(hit)
    End Sub

    Protected Overrides Sub OnMouseDoubleClick(e As MouseEventArgs)
        MyBase.OnMouseDoubleClick(e)
        Dim hit = HitTest(e.Location)
        If hit >= 0 Then
            SetSelected(hit)
            RaiseEvent ItemActivated(Me, EventArgs.Empty)
        End If
    End Sub

    Protected Overrides Function IsInputKey(keyData As Keys) As Boolean
        Select Case keyData And Keys.KeyCode
            Case Keys.Left, Keys.Right, Keys.Up, Keys.Down, Keys.Home, Keys.End, Keys.PageUp, Keys.PageDown
                Return True
        End Select
        Return MyBase.IsInputKey(keyData)
    End Function

    Protected Overrides Sub OnKeyDown(e As KeyEventArgs)
        MyBase.OnKeyDown(e)
        If _items.Count = 0 Then Return
        Dim cur = Math.Max(0, _selected)
        Dim perPage = Math.Max(1, ClientSize.Height \ (_cardH + Gap)) * _cols
        Select Case e.KeyCode
            Case Keys.Right : SetSelected(If(_selected < 0, 0, Math.Min(_items.Count - 1, cur + 1)))
            Case Keys.Left : SetSelected(If(_selected < 0, 0, Math.Max(0, cur - 1)))
            Case Keys.Down : SetSelected(If(_selected < 0, 0, Math.Min(_items.Count - 1, cur + _cols)))
            Case Keys.Up : SetSelected(If(_selected < 0, 0, Math.Max(0, cur - _cols)))
            Case Keys.PageDown : SetSelected(Math.Min(_items.Count - 1, cur + perPage))
            Case Keys.PageUp : SetSelected(Math.Max(0, cur - perPage))
            Case Keys.Home : SetSelected(0)
            Case Keys.End : SetSelected(_items.Count - 1)
            Case Keys.Enter
                If _selected >= 0 Then RaiseEvent ItemActivated(Me, EventArgs.Empty)
            Case Else
                Return
        End Select
        e.Handled = True
    End Sub

    Protected Overrides Sub OnGotFocus(e As EventArgs)
        MyBase.OnGotFocus(e)
        Invalidate()
    End Sub

    Protected Overrides Sub OnLostFocus(e As EventArgs)
        MyBase.OnLostFocus(e)
        Invalidate()
    End Sub

#End Region

#Region "Painting"

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g = e.Graphics
        g.Clear(BackColor)
        g.SmoothingMode = SmoothingMode.AntiAlias
        g.PixelOffsetMode = PixelOffsetMode.HighQuality

        If _loading Then
            PaintSkeletons(g)
            Return
        End If
        If _items.Count = 0 Then
            PaintEmpty(g)
            Return
        End If
        For i = FirstVisible() To LastVisible()
            Dim r = CardRect(i)
            If r.IntersectsWith(e.ClipRectangle) Then PaintCard(g, i, r)
        Next
    End Sub

    Private Sub PaintCard(g As Graphics, index As Integer, r As Rectangle)
        Dim p = _items(index)
        Dim isSelected = index = _selected
        Dim isHover = index = _hover

        ' shadow: a soft lift on hover / selection, a hairline otherwise
        Dim layers = If(isHover OrElse isSelected, 4, 2)
        For i = layers To 1 Step -1
            Dim shadow = New Rectangle(r.X - i + 1, r.Y + i, r.Width + (i - 1) * 2, r.Height)
            Using sp = UiHelpers.RoundedRect(shadow, Radius + i)
                Using b As New SolidBrush(Color.FromArgb(If(isHover OrElse isSelected, 9, 6), Theme.Ink))
                    g.FillPath(b, sp)
                End Using
            End Using
        Next

        Using path = UiHelpers.RoundedRect(r, Radius)
            Using b As New SolidBrush(If(isSelected, Theme.Blend(_palette.Accent, Color.White, 0.95), Theme.Card))
                g.FillPath(b, path)
            End Using

            ' photo area (clipped to the card's rounded top)
            Dim imgRect As New Rectangle(r.X, r.Y, r.Width, _imgH)
            Dim oldClip = g.Clip
            Using clip As New Region(path)
                clip.Intersect(imgRect)
                g.Clip = clip
                Using b As New SolidBrush(Color.White)   ' white, so product shots on white blend in
                    g.FillRectangle(b, imgRect)
                End Using
                Dim thumb = ProductImages.TryGetThumbnail(p)
                If thumb IsNot Nothing Then
                    ProductImages.DrawPhoto(g, thumb, imgRect)
                    Using divider As New Pen(Theme.CardBorder)
                        g.DrawLine(divider, imgRect.Left, imgRect.Bottom - 1, imgRect.Right, imgRect.Bottom - 1)
                    End Using
                ElseIf p.HasImage Then
                    PaintShimmer(g, imgRect)
                Else
                    ProductImages.DrawPlaceholder(g, imgRect, p.CategoryId, p.Name)
                End If
                If Not p.IsActive Then
                    Using veil As New SolidBrush(Color.FromArgb(150, Color.White))
                        g.FillRectangle(veil, imgRect)
                    End Using
                End If
            End Using
            g.Clip = oldClip

            ' stock badge (top left) and sizes / variant chip (top right)
            Dim status = p.StatusText
            Dim bs = StatusBadge.MeasureBadge(status, Theme.FontCaptionSemibold)
            Dim badgeRect As New Rectangle(r.X + 10, r.Y + 10, bs.Width, bs.Height)
            PaintChipBackdrop(g, badgeRect)
            StatusBadge.DrawBadge(g, badgeRect, status, StatusBadge.KindFromStatus(status))
            Dim chip As String = Nothing
            If p.VariationCount > 0 Then
                chip = (p.VariationCount + 1) & " sizes"
            ElseIf p.IsVariation AndAlso Not String.IsNullOrEmpty(p.VariantLabel) Then
                chip = p.VariantLabel
            End If
            If chip IsNot Nothing Then
                Dim cs = StatusBadge.MeasureBadge(chip, Theme.FontCaptionSemibold, showDot:=False)
                Dim chipRect As New Rectangle(r.Right - 10 - cs.Width, r.Y + 10, cs.Width, cs.Height)
                StatusBadge.DrawPill(g, chipRect, chip, Color.FromArgb(235, Color.White), Theme.Ink, Theme.FontCaptionSemibold, False)
            End If

            ' text block
            Dim x = r.X + 14
            Dim w = r.Width - 28
            Dim y = r.Y + _imgH + 10
            Dim hue = ProductImages.CategoryColor(p.CategoryId)
            Using b As New SolidBrush(hue)
                g.FillEllipse(b, x, y + 5, 7, 7)
            End Using
            TextRenderer.DrawText(g, p.CategoryName, Theme.FontCaptionSemibold, New Rectangle(x + 12, y, w - 12, 17),
                                  Theme.Muted, TextFormatFlags.Left Or TextFormatFlags.SingleLine Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix Or TextFormatFlags.NoPadding)
            y += 19
            TextRenderer.DrawText(g, p.Name, Theme.FontBodySemibold, New Rectangle(x, y, w, 38),
                                  If(p.IsActive, Theme.Ink, Theme.Muted),
                                  TextFormatFlags.Left Or TextFormatFlags.WordBreak Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix Or TextFormatFlags.NoPadding)
            y += 40
            TextRenderer.DrawText(g, p.Sku, Theme.FontCaption, New Rectangle(x, y, w, 16), Theme.Muted,
                                  TextFormatFlags.Left Or TextFormatFlags.SingleLine Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix Or TextFormatFlags.NoPadding)

            ' price (left) and stock (right)
            Dim bottomY = r.Bottom - 40
            Dim price = UiHelpers.FormatPeso(p.SellingPrice)
            Dim priceSize = TextRenderer.MeasureText(g, price, Theme.FontCardTitle, Size.Empty, TextFormatFlags.NoPadding)
            TextRenderer.DrawText(g, price, Theme.FontCardTitle, New Point(x, bottomY), _palette.Accent, TextFormatFlags.NoPadding Or TextFormatFlags.NoPrefix)
            TextRenderer.DrawText(g, "/ " & p.Unit, Theme.FontCaption, New Rectangle(x + priceSize.Width + 4, bottomY + 4, 60, 18), Theme.Muted,
                                  TextFormatFlags.Left Or TextFormatFlags.SingleLine Or TextFormatFlags.NoPrefix Or TextFormatFlags.NoPadding)
            Dim meterColor = StockColor(p)
            TextRenderer.DrawText(g, p.StockText, Theme.FontLabelSemibold, New Rectangle(x, bottomY + 3, w, 20), meterColor,
                                  TextFormatFlags.Right Or TextFormatFlags.SingleLine Or TextFormatFlags.NoPrefix Or TextFormatFlags.NoPadding)

            ' stock meter: full at three times the reorder level
            Dim meter As New Rectangle(x, r.Bottom - 13, w, 4)
            Using track As New SolidBrush(Theme.Subtle), tp = UiHelpers.RoundedRect(meter, 2)
                g.FillPath(track, tp)
            End Using
            Dim full = Math.Max(1D, p.ReorderLevel * 3D)
            Dim ratio = CSng(Math.Max(0D, Math.Min(1D, p.StockQty / full)))
            If ratio > 0 Then
                Dim fill As New Rectangle(meter.X, meter.Y, Math.Max(4, CInt(meter.Width * ratio)), meter.Height)
                Using fb As New SolidBrush(meterColor), fp = UiHelpers.RoundedRect(fill, 2)
                    g.FillPath(fb, fp)
                End Using
            End If

            ' border
            Dim borderColor = If(isSelected, _palette.Accent, If(isHover, _palette.HoverBorder, Theme.CardBorder))
            Using pen As New Pen(borderColor, If(isSelected, 2.0F, 1.0F))
                g.DrawPath(pen, path)
            End Using
            If isSelected AndAlso Focused Then
                Using focusPath = UiHelpers.RoundedRect(Rectangle.Inflate(r, 3, 3), Radius + 3), pen As New Pen(_palette.AccentSoft, 3.0F)
                    g.DrawPath(pen, focusPath)
                End Using
            End If
        End Using
    End Sub

    Private Shared Function StockColor(p As Product) As Color
        If Not p.IsActive Then Return Theme.Muted
        Select Case p.Status
            Case StockStatus.Out : Return Theme.FromHex("#DC2626")
            Case StockStatus.Low : Return Theme.FromHex("#D97706")
            Case Else : Return Theme.FromHex("#16A34A")
        End Select
    End Function

    ''' <summary>A white halo behind a badge so it stays readable on any photo.</summary>
    Private Shared Sub PaintChipBackdrop(g As Graphics, rect As Rectangle)
        Dim halo = Rectangle.Inflate(rect, 2, 2)
        Using hp = UiHelpers.RoundedRect(New RectangleF(halo.X, halo.Y, halo.Width, halo.Height), halo.Height / 2.0F)
            Using b As New SolidBrush(Color.FromArgb(220, Color.White))
                g.FillPath(b, hp)
            End Using
        End Using
    End Sub

    Private Sub PaintShimmer(g As Graphics, rect As Rectangle)
        Using b As New SolidBrush(Theme.Skeleton)
            g.FillRectangle(b, rect)
        End Using
        Dim bandW = Math.Max(40, rect.Width \ 3)
        Dim x = rect.X - bandW + CInt((rect.Width + bandW * 2) * _shimmerPhase)
        Dim band As New Rectangle(x, rect.Y, bandW, rect.Height)
        Using lg As New LinearGradientBrush(band, Color.FromArgb(0, Color.White), Color.FromArgb(0, Color.White), 0.0F)
            Dim blend As New ColorBlend(3)
            blend.Colors = {Color.FromArgb(0, Color.White), Color.FromArgb(150, Color.White), Color.FromArgb(0, Color.White)}
            blend.Positions = {0.0F, 0.5F, 1.0F}
            lg.InterpolationColors = blend
            g.FillRectangle(lg, band)
        End Using
    End Sub

    Private Sub PaintSkeletons(g As Graphics)
        Dim rows = Math.Max(1, ClientSize.Height \ (_cardH + Gap) + 1)
        For i = 0 To Math.Min(rows * _cols, 12) - 1
            Dim col = i Mod _cols, row = i \ _cols
            Dim r As New Rectangle(Pad + col * (_cardW + Gap), Pad + row * (_cardH + Gap), _cardW, _cardH)
            Using path = UiHelpers.RoundedRect(r, Radius), pen As New Pen(Theme.CardBorder)
                g.DrawPath(pen, path)
            End Using
            SkeletonBlock.PaintSkeleton(g, New Rectangle(r.X + 1, r.Y + 1, r.Width - 2, _imgH), Radius)
            SkeletonBlock.PaintSkeleton(g, New Rectangle(r.X + 14, r.Y + _imgH + 14, CInt(r.Width * 0.4), 10), 5)
            SkeletonBlock.PaintSkeleton(g, New Rectangle(r.X + 14, r.Y + _imgH + 36, r.Width - 28, 12), 6)
            SkeletonBlock.PaintSkeleton(g, New Rectangle(r.X + 14, r.Y + _imgH + 56, CInt(r.Width * 0.6), 12), 6)
            SkeletonBlock.PaintSkeleton(g, New Rectangle(r.X + 14, r.Bottom - 40, CInt(r.Width * 0.35), 18), 6)
        Next
    End Sub

    Private Sub PaintEmpty(g As Graphics)
        Dim center As New Rectangle(0, ClientSize.Height \ 2 - 60, ClientSize.Width, 60)
        Icons.Draw(g, Icons.Package, center, Theme.BorderStrong, 30.0F)
        TextRenderer.DrawText(g, _emptyMessage, Theme.FontBody, New Rectangle(0, center.Bottom + 6, ClientSize.Width, 24), Theme.Muted,
                              TextFormatFlags.HorizontalCenter Or TextFormatFlags.NoPrefix Or TextFormatFlags.SingleLine)
    End Sub

#End Region

    Public Sub ApplyTheme(palette As ModulePalette) Implements IThemeable.ApplyTheme
        _palette = palette
        Invalidate()
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then
            _shimmer.Stop()
            _shimmer.Dispose()
        End If
        MyBase.Dispose(disposing)
    End Sub

End Class

''' <summary>Two-segment switch between the gallery (cards) and the table (list), for a card header.</summary>
Public Class ViewSwitch
    Inherits Control
    Implements IThemeable

    Private Shared ReadOnly GridGlyph As String = ChrW(&HE80A)   ' ViewAll
    Private Shared ReadOnly ListGlyph As String = ChrW(&HE8FD)   ' BulletedList

    Private _galleryMode As Boolean = True
    Private _hoverSegment As Integer = -1
    Private _palette As ModulePalette = Theme.Current
    Private ReadOnly _tip As New ToolTip()

    Public Event ModeChanged As EventHandler

    Public Sub New()
        SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or ControlStyles.UserPaint Or
                 ControlStyles.ResizeRedraw, True)
        Size = New Size(84, 34)
        Margin = New Padding(8, 0, 0, 0)
        BackColor = Theme.Card
        Cursor = Cursors.Hand
        _tip.SetToolTip(Me, "Gallery or list view")
    End Sub

    ''' <summary>True = gallery (cards), False = list (table).</summary>
    Public Property GalleryMode As Boolean
        Get
            Return _galleryMode
        End Get
        Set(value As Boolean)
            If _galleryMode = value Then Return
            _galleryMode = value
            Invalidate()
            RaiseEvent ModeChanged(Me, EventArgs.Empty)
        End Set
    End Property

    Private Function SegmentAt(x As Integer) As Integer
        Return If(x < Width \ 2, 0, 1)
    End Function

    Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
        MyBase.OnMouseMove(e)
        Dim s = SegmentAt(e.X)
        If s <> _hoverSegment Then
            _hoverSegment = s
            _tip.SetToolTip(Me, If(s = 0, "Gallery: products as cards with photos", "List: products as a table"))
            Invalidate()
        End If
    End Sub

    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        MyBase.OnMouseLeave(e)
        _hoverSegment = -1
        Invalidate()
    End Sub

    Protected Overrides Sub OnMouseClick(e As MouseEventArgs)
        MyBase.OnMouseClick(e)
        If e.Button = MouseButtons.Left Then GalleryMode = SegmentAt(e.X) = 0
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g = e.Graphics
        g.Clear(BackColor)
        g.SmoothingMode = Drawing2D.SmoothingMode.AntiAlias
        Dim outer As New Rectangle(0, 0, Width - 1, Height - 1)
        Using path = UiHelpers.RoundedRect(outer, 9)
            Using b As New SolidBrush(Theme.Subtle)
                g.FillPath(b, path)
            End Using
        End Using
        Dim half = (Width - 6) \ 2
        For i = 0 To 1
            Dim seg As New Rectangle(3 + i * half, 3, half, Height - 7)
            Dim active = (i = 0) = _galleryMode
            If active Then
                Using sp = UiHelpers.RoundedRect(seg, 7)
                    Using sb As New SolidBrush(Color.FromArgb(14, Theme.Ink)), lift = UiHelpers.RoundedRect(New Rectangle(seg.X, seg.Y + 1, seg.Width, seg.Height), 7)
                        g.FillPath(sb, lift)
                    End Using
                    Using b As New SolidBrush(Color.White)
                        g.FillPath(b, sp)
                    End Using
                End Using
            ElseIf i = _hoverSegment Then
                Using sp = UiHelpers.RoundedRect(seg, 7), b As New SolidBrush(Color.FromArgb(120, Color.White))
                    g.FillPath(b, sp)
                End Using
            End If
            Icons.Draw(g, If(i = 0, GridGlyph, ListGlyph), seg, If(active, _palette.Accent, Theme.Muted), 11.0F)
        Next
    End Sub

    Public Sub ApplyTheme(palette As ModulePalette) Implements IThemeable.ApplyTheme
        _palette = palette
        Invalidate()
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then _tip.Dispose()
        MyBase.Dispose(disposing)
    End Sub

End Class
