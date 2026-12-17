Option Strict On
Option Explicit On

Imports System.Drawing.Drawing2D
Imports System.Globalization

''' <summary>One label / value pair in a <see cref="RecordPreview"/>.</summary>
Public NotInheritable Class PreviewField

    ''' <param name="wide">True for long text (details, reasons, remarks): the tile spans the full width.</param>
    Public Sub New(label As String, value As String, Optional wide As Boolean = False)
        Me.Label = If(label, "")
        Me.Value = If(String.IsNullOrWhiteSpace(value), "—", value.Trim())
        Me.Wide = wide
    End Sub

    Public ReadOnly Property Label As String
    Public ReadOnly Property Value As String
    Public ReadOnly Property Wide As Boolean

End Class

''' <summary>A button in the preview footer. The preview closes first, then <see cref="Run"/> gets the record.</summary>
Public NotInheritable Class PreviewAction

    Public Sub New(text As String, run As Action(Of Object), Optional primary As Boolean = False,
                   Optional isAvailable As Func(Of Object, Boolean) = Nothing, Optional danger As Boolean = False)
        Me.Text = text
        Me.Run = run
        Me.Primary = primary
        Me.IsAvailable = isAvailable
        Me.Danger = danger
    End Sub

    Public ReadOnly Property Text As String
    Public ReadOnly Property Run As Action(Of Object)
    Public ReadOnly Property Primary As Boolean
    Public ReadOnly Property Danger As Boolean
    ''' <summary>Nothing = always shown; else shown only when it returns True for the record.</summary>
    Public ReadOnly Property IsAvailable As Func(Of Object, Boolean)

End Class

''' <summary>How a grid's rows show in a <see cref="RecordPreview"/>. Every property is optional.</summary>
Public NotInheritable Class PreviewOptions

    ''' <summary>What the records are ("Products"); empty = the card or page title.</summary>
    Public Property Title As String
    ''' <summary>Glyph in the header chip (when there is no photo).</summary>
    Public Property Icon As String
    ''' <summary>Column whose value is the record's headline; empty = the first column.</summary>
    Public Property TitleColumn As String
    ''' <summary>Column shown as a status pill next to the headline (defaults to the card's badge column).</summary>
    Public Property BadgeColumn As String
    Public Property BadgeKindOf As Func(Of String, BadgeKind)
    ''' <summary>Grid columns left out of the field list.</summary>
    Public ReadOnly Property HiddenColumns As New List(Of String)
    ''' <summary>Fields that are not columns (details, remarks ...), added after the column fields.</summary>
    Public Property ExtraFields As Func(Of Object, IEnumerable(Of PreviewField))
    ''' <summary>Loads a photo on a worker thread (the preview disposes it). Nothing = no photo.</summary>
    Public Property ImageOf As Func(Of Object, Image)
    Public ReadOnly Property Actions As New List(Of PreviewAction)
    ''' <summary>Called with the record shown last, when the preview closes (to select it on the page).</summary>
    Public Property Closed As Action(Of Object)

End Class

''' <summary>
''' Floating record card: double-click (or Enter) on a table row opens it over the dimmed window. It lists every
''' visible column of the row as a tile, with the headline, status pill and (for products) the photo on top.
''' ↑ / ↓ browse the other rows without closing, Ctrl+C copies the record, Esc closes. Footer actions (Edit ...)
''' close the card first and then run, so a dialog never opens on top of it.
''' </summary>
Public NotInheritable Class RecordPreview
    Inherits BorderlessWindow

    Private Const CardWidth As Integer = 620
    Private Const Pad As Integer = 28
    Private Const TopBar As Integer = 4
    Private Const FooterHeight As Integer = 68
    Private Const ChipSize As Integer = 52
    Private Const PhotoSize As Integer = 96
    Private Const MaxBodyHeight As Integer = 430
    Private Const ShowMs As Double = 220.0
    Private Const HideMs As Double = 120.0

    Private ReadOnly _grid As DataGridView
    Private ReadOnly _options As PreviewOptions
    Private ReadOnly _context As String
    Private ReadOnly _body As New Panel With {.BackColor = Theme.Card, .AutoScroll = True}
    Private ReadOnly _view As New FieldsView()
    Private ReadOnly _btnX As New IconButton With {.Glyph = Icons.WindowClose, .GlyphSize = 9.0F, .Size = New Size(36, 36), .ToolTipText = "Close (Esc)"}
    Private ReadOnly _btnClose As New Button With {.Text = "Close", .Height = 40}
    Private ReadOnly _actionButtons As New List(Of Button)
    Private ReadOnly _timer As New Timer With {.Interval = 15}
    Private ReadOnly _clock As New Stopwatch()
    Private ReadOnly _closeClock As New Stopwatch()

    Private _rowIndex As Integer
    Private _item As Object
    Private _title As String = ""
    Private _badge As String
    Private _photo As Image
    Private _photoVersion As Integer
    Private _headerHeight As Integer
    Private _titleHeight As Integer
    Private _targetTop As Integer
    Private _closing As Boolean
    Private _chosen As PreviewAction

    Private Sub New(grid As DataGridView, rowIndex As Integer, options As PreviewOptions, context As String)
        _grid = grid
        _options = If(options, New PreviewOptions())
        _context = If(context, "")
        Resizable = False
        ShowInTaskbar = False
        StartPosition = FormStartPosition.Manual
        BackColor = Theme.Card
        KeyPreview = True
        Opacity = 0
        Text = If(_context.Length > 0, _context, "Details")

        _body.Controls.Add(_view)
        Controls.Add(_body)
        ModernScroll.Attach(_body)

        UiHelpers.StyleSecondaryButton(_btnClose)
        _btnClose.Width = 104
        AddHandler _btnClose.Click, Sub(s, e) BeginClose(Nothing)
        Controls.Add(_btnClose)
        AddHandler _btnX.Click, Sub(s, e) BeginClose(Nothing)
        Controls.Add(_btnX)
        MakeDraggable(Me)

        AddHandler _timer.Tick, AddressOf Animate
        ShowRecord(rowIndex)
    End Sub

#Region "Showing"

    ''' <summary>
    ''' Opens the preview of row <paramref name="rowIndex"/> of <paramref name="grid"/> over its window and waits until it closes.
    ''' <paramref name="context"/> names what the rows are ("Products").
    ''' </summary>
    Public Shared Sub ShowFor(grid As DataGridView, rowIndex As Integer, options As PreviewOptions, Optional context As String = Nothing)
        If grid Is Nothing OrElse rowIndex < 0 OrElse rowIndex >= grid.Rows.Count Then Return
        If options Is Nothing Then options = New PreviewOptions()
        Dim ownerForm = grid.FindForm()
        If ownerForm IsNot Nothing AndAlso (ownerForm.IsDisposed OrElse Not ownerForm.Visible OrElse
                                            ownerForm.WindowState = FormWindowState.Minimized) Then ownerForm = Nothing
        Dim title = If(String.IsNullOrWhiteSpace(options.Title), context, options.Title)

        Dim chosen As PreviewAction = Nothing
        Dim item As Object = Nothing
        Using dlg As New RecordPreview(grid, rowIndex, options, title)
            dlg.PlaceOver(ownerForm)
            Dim overlay As MessageDialog.DimOverlay = Nothing
            If ownerForm IsNot Nothing Then
                overlay = New MessageDialog.DimOverlay(ownerForm)
                overlay.Show(ownerForm)
            End If
            Try
                If ownerForm Is Nothing Then dlg.ShowDialog() Else dlg.ShowDialog(ownerForm)
            Finally
                If overlay IsNot Nothing Then
                    overlay.Close()
                    overlay.Dispose()
                End If
            End Try
            chosen = dlg._chosen
            item = dlg._item
        End Using

        If options.Closed IsNot Nothing AndAlso item IsNot Nothing Then options.Closed.Invoke(item)
        If chosen IsNot Nothing AndAlso chosen.Run IsNot Nothing Then chosen.Run.Invoke(item)
    End Sub

    Private Sub PlaceOver(ownerForm As Form)
        Dim area = If(ownerForm IsNot Nothing, ownerForm.Bounds, Screen.FromPoint(Cursor.Position).WorkingArea)
        Dim wa = Screen.FromRectangle(area).WorkingArea
        Dim x = area.X + (area.Width - Width) \ 2
        ' Leave room for the card to grow when a longer record is browsed to.
        Dim y = area.Y + Math.Max(24, CInt((area.Height - Height) * 0.38))
        x = Math.Max(wa.Left, Math.Min(x, wa.Right - Width))
        y = Math.Max(wa.Top, Math.Min(y, wa.Bottom - Height))
        _targetTop = y
        Location = New Point(x, y + 16)
    End Sub

    Protected Overrides Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        If _actionButtons.Count > 0 Then _actionButtons(_actionButtons.Count - 1).Focus() Else _btnClose.Focus()
        _clock.Restart()
        _timer.Start()
    End Sub

#End Region

#Region "Record"

    ''' <summary>Fills the card from grid row <paramref name="index"/> and fits the window to it.</summary>
    Private Sub ShowRecord(index As Integer)
        _rowIndex = index
        Dim row = _grid.Rows(index)
        _item = row.DataBoundItem

        Dim badgeColumn = If(String.IsNullOrEmpty(_options.BadgeColumn), Nothing, _options.BadgeColumn)
        Dim columns = _grid.Columns.Cast(Of DataGridViewColumn)().
            Where(Function(c) c.Visible AndAlso Not String.IsNullOrWhiteSpace(c.HeaderText) AndAlso
                              Not TypeOf c Is DataGridViewCheckBoxColumn AndAlso Not TypeOf c Is DataGridViewImageColumn AndAlso
                              Not TypeOf c Is DataGridViewButtonColumn AndAlso
                              Not _options.HiddenColumns.Contains(c.Name, StringComparer.OrdinalIgnoreCase)).
            OrderBy(Function(c) c.DisplayIndex).ToList()
        Dim titleColumn = columns.FirstOrDefault(Function(c) String.Equals(c.Name, _options.TitleColumn, StringComparison.OrdinalIgnoreCase))
        If titleColumn Is Nothing Then titleColumn = columns.FirstOrDefault(Function(c) Not String.Equals(c.Name, badgeColumn, StringComparison.OrdinalIgnoreCase))

        Dim fields As New List(Of PreviewField)
        _badge = Nothing
        _title = ""
        For Each c In columns
            Dim text = CellText(row, c)
            If String.Equals(c.Name, badgeColumn, StringComparison.OrdinalIgnoreCase) Then
                _badge = If(String.IsNullOrWhiteSpace(text), Nothing, text)
            ElseIf c Is titleColumn Then
                _title = text
            Else
                fields.Add(New PreviewField(c.HeaderText, text, text.Length > 44 OrElse text.Contains(ControlChars.Lf)))
            End If
        Next
        If String.IsNullOrWhiteSpace(_title) Then _title = "Record " & (index + 1).ToString(CultureInfo.InvariantCulture)
        If _options.ExtraFields IsNot Nothing AndAlso _item IsNot Nothing Then
            Try
                Dim extra = _options.ExtraFields.Invoke(_item)
                If extra IsNot Nothing Then fields.AddRange(extra)
            Catch ex As Exception
                Trace.TraceWarning("Preview extra fields: " & ex.Message)
            End Try
        End If

        LoadPhoto()
        BuildActions()
        Arrange(fields)
        Invalidate()
    End Sub

    Private Shared Function CellText(row As DataGridViewRow, c As DataGridViewColumn) As String
        Try
            Return Convert.ToString(row.Cells(c.Index).FormattedValue, CultureInfo.CurrentCulture)
        Catch ex As Exception
            Return Convert.ToString(row.Cells(c.Index).Value, CultureInfo.CurrentCulture)
        End Try
    End Function

    Private Async Sub LoadPhoto()
        _photoVersion += 1
        Dim version = _photoVersion
        Dim old = _photo
        _photo = Nothing
        If old IsNot Nothing Then old.Dispose()
        If _options.ImageOf Is Nothing OrElse _item Is Nothing Then Return
        Dim item = _item
        Dim img As Image = Nothing
        Try
            img = Await Task.Run(Function() _options.ImageOf.Invoke(item))
        Catch ex As Exception
            Trace.TraceWarning("Preview photo: " & ex.Message)
        End Try
        If IsDisposed OrElse version <> _photoVersion Then
            If img IsNot Nothing Then img.Dispose()
            Return
        End If
        _photo = img
        Invalidate(New Rectangle(0, 0, Pad + PhotoSize + 4, _headerHeight))
    End Sub

    ''' <summary>The footer buttons for this record: Close, then the actions (primary last, at the right edge).</summary>
    Private Sub BuildActions()
        For Each b In _actionButtons
            Controls.Remove(b)
            b.Dispose()
        Next
        _actionButtons.Clear()
        For Each a In _options.Actions.OrderBy(Function(x) If(x.Primary, 1, 0))
            If a.IsAvailable IsNot Nothing AndAlso (_item Is Nothing OrElse Not a.IsAvailable.Invoke(_item)) Then Continue For
            Dim action = a
            Dim btn As New Button With {.Text = a.Text, .Height = 40}
            btn.Width = Math.Max(104, TextRenderer.MeasureText(a.Text, Theme.FontBodySemibold).Width + 40)
            If a.Danger Then
                UiHelpers.StyleDangerButton(btn)
            ElseIf a.Primary Then
                UiHelpers.StyleAccentButton(btn)
            Else
                UiHelpers.StyleSecondaryButton(btn)
            End If
            AddHandler btn.Click, Sub(s, e) BeginClose(action)
            _actionButtons.Add(btn)
            Controls.Add(btn)
        Next
    End Sub

    ''' <summary>Measures the header, sizes the scrolling body and places the footer buttons.</summary>
    Private Sub Arrange(fields As List(Of PreviewField))
        Dim textLeft = Pad + If(_options.ImageOf IsNot Nothing, PhotoSize, ChipSize) + 18
        Dim textWidth = CardWidth - textLeft - Pad - 30
        _titleHeight = Math.Min(TextRenderer.MeasureText(_title, Theme.FontSubheader, New Size(textWidth, Integer.MaxValue),
                                                         TextFormatFlags.WordBreak Or TextFormatFlags.NoPrefix).Height, 58)
        Dim textBlock = 18 + _titleHeight + 8 + 24
        _headerHeight = TopBar + 24 + Math.Max(If(_options.ImageOf IsNot Nothing, PhotoSize, ChipSize), textBlock) + 20

        Dim bodyWidth = CardWidth - Pad * 2 + 10
        _view.SetFields(fields, CardWidth - Pad * 2)
        Dim bodyHeight = Math.Min(_view.Height, MaxBodyHeight)
        _body.SetBounds(Pad, _headerHeight, bodyWidth, bodyHeight)
        _body.AutoScrollPosition = Point.Empty

        Dim total = _headerHeight + bodyHeight + 22 + FooterHeight
        ClientSize = New Size(CardWidth, total)
        _btnX.Location = New Point(CardWidth - 14 - _btnX.Width, TopBar + 10)

        Dim footerTop = total - FooterHeight
        Dim right = CardWidth - Pad
        For i = _actionButtons.Count - 1 To 0 Step -1
            Dim b = _actionButtons(i)
            b.Location = New Point(right - b.Width, footerTop + (FooterHeight - 40) \ 2)
            right = b.Left - 10
        Next
        _btnClose.Location = New Point(right - _btnClose.Width, footerTop + (FooterHeight - 40) \ 2)
    End Sub

    ''' <summary>Moves to the next / previous visible row (and selects it in the grid behind).</summary>
    Private Sub Browse(delta As Integer)
        Dim i = _rowIndex + delta
        While i >= 0 AndAlso i < _grid.Rows.Count AndAlso Not _grid.Rows(i).Visible
            i += delta
        End While
        If i < 0 OrElse i >= _grid.Rows.Count Then
            System.Media.SystemSounds.Beep.Play()
            Return
        End If
        Try
            _grid.ClearSelection()
            Dim row = _grid.Rows(i)
            row.Selected = True
            Dim cell = row.Cells.Cast(Of DataGridViewCell)().FirstOrDefault(Function(c) c.Visible)
            If cell IsNot Nothing Then _grid.CurrentCell = cell
        Catch ex As InvalidOperationException
            ' The grid is busy (rebinding); the preview still moves.
        End Try
        SuspendLayout()
        ShowRecord(i)
        ResumeLayout(True)
        ' Keep the card on screen when it grows.
        Dim wa = Screen.FromControl(Me).WorkingArea
        If Bottom > wa.Bottom Then
            _targetTop = Math.Max(wa.Top, wa.Bottom - Height)
            Top = _targetTop
        End If
    End Sub

    Private Function RecordText() As String
        Dim sb As New System.Text.StringBuilder()
        sb.AppendLine(_title)
        If _badge IsNot Nothing Then sb.AppendLine("Status: " & _badge)
        For Each f In _view.Fields
            sb.AppendLine(f.Label & ": " & f.Value)
        Next
        Return sb.ToString()
    End Function

#End Region

#Region "Keys and closing"

    Protected Overrides Function ProcessCmdKey(ByRef msg As Message, keyData As Keys) As Boolean
        Select Case keyData
            Case Keys.Escape
                BeginClose(Nothing)
                Return True
            Case Keys.Up, Keys.Left, Keys.PageUp
                Browse(-1)
                Return True
            Case Keys.Down, Keys.Right, Keys.PageDown
                Browse(1)
                Return True
            Case Keys.Control Or Keys.C
                Try
                    Clipboard.SetText(RecordText())
                Catch ex As Runtime.InteropServices.ExternalException
                    ' The clipboard is busy.
                End Try
                Return True
        End Select
        Return MyBase.ProcessCmdKey(msg, keyData)
    End Function

    Private Sub BeginClose(action As PreviewAction)
        If _closing Then Return
        _closing = True
        _chosen = action
        _closeClock.Restart()
        _timer.Start()
    End Sub

    Private Shared Function EaseOutCubic(t As Double) As Double
        Return 1.0 - Math.Pow(1.0 - t, 3)
    End Function

    Private Sub Animate(sender As Object, e As EventArgs)
        If _closing Then
            Dim t = Math.Min(1.0, _closeClock.Elapsed.TotalMilliseconds / HideMs)
            Opacity = 1.0 - t
            Top = _targetTop + CInt(8 * t)
            If t >= 1.0 Then
                _timer.Stop()
                DialogResult = If(_chosen IsNot Nothing, DialogResult.OK, DialogResult.Cancel)
            End If
            Return
        End If
        Dim eased = EaseOutCubic(Math.Min(1.0, _clock.Elapsed.TotalMilliseconds / ShowMs))
        Opacity = eased
        Top = _targetTop + CInt(16 * (1.0 - eased))
        If eased >= 1.0 Then _timer.Stop()
    End Sub

#End Region

#Region "Painting"

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g = e.Graphics
        g.Clear(Theme.Card)
        g.SmoothingMode = SmoothingMode.AntiAlias
        Dim w = ClientSize.Width
        Dim h = ClientSize.Height
        Dim accent = Theme.Current.Accent

        ' Accent bar.
        Using b As New SolidBrush(accent)
            g.FillRectangle(b, 0, 0, w, TopBar)
        End Using

        ' Photo or icon chip.
        Dim top = TopBar + 24
        Dim hasPhotoSlot = _options.ImageOf IsNot Nothing
        Dim textLeft As Integer
        If hasPhotoSlot Then
            Dim rect As New Rectangle(Pad, top, PhotoSize, PhotoSize)
            Using path = UiHelpers.RoundedRect(rect, 14)
                Using b As New SolidBrush(Theme.Subtle)
                    g.FillPath(b, path)
                End Using
                If _photo IsNot Nothing Then
                    Dim oldClip = g.Clip
                    g.SetClip(path)
                    ProductImages.DrawPhoto(g, _photo, rect)
                    g.Clip = oldClip
                Else
                    g.SmoothingMode = SmoothingMode.None
                    Icons.Draw(g, If(_options.Icon, Icons.Package), rect, Theme.Muted, 22.0F)
                    g.SmoothingMode = SmoothingMode.AntiAlias
                End If
                Using pen As New Pen(Theme.CardBorder)
                    g.DrawPath(pen, path)
                End Using
            End Using
            textLeft = Pad + PhotoSize + 18
        Else
            Dim chip As New Rectangle(Pad, top, ChipSize, ChipSize)
            Using b As New SolidBrush(Theme.Blend(accent, Color.White, 0.88))
                g.FillEllipse(b, chip)
            End Using
            Using pen As New Pen(Theme.WithAlpha(accent, 40))
                g.DrawEllipse(pen, chip)
            End Using
            g.SmoothingMode = SmoothingMode.None
            Icons.Draw(g, If(_options.Icon, Icons.Info), chip, accent, 17.0F)
            g.SmoothingMode = SmoothingMode.AntiAlias
            textLeft = Pad + ChipSize + 18
        End If
        Dim textWidth = w - textLeft - Pad - 30

        ' Context line: "PRODUCTS · 3 OF 45".
        Dim total = _grid.Rows.Count
        Dim context = If(_context.Length > 0, _context.ToUpperInvariant() & "  ·  ", "") &
                      (_rowIndex + 1).ToString(CultureInfo.InvariantCulture) & " OF " & total.ToString(CultureInfo.InvariantCulture)
        TextRenderer.DrawText(g, context, Theme.FontCaptionSemibold, New Rectangle(textLeft, top - 2, textWidth, 18), accent,
                              TextFormatFlags.Left Or TextFormatFlags.SingleLine Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix)

        ' Headline.
        TextRenderer.DrawText(g, _title, Theme.FontSubheader, New Rectangle(textLeft, top + 18, textWidth, _titleHeight), Theme.Ink,
                              TextFormatFlags.WordBreak Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix Or TextFormatFlags.Left)

        ' Status pill.
        Dim pillTop = top + 18 + _titleHeight + 8
        If _badge IsNot Nothing Then
            Dim kind = If(_options.BadgeKindOf IsNot Nothing, _options.BadgeKindOf.Invoke(_badge), StatusBadge.KindFromStatus(_badge))
            Dim size = StatusBadge.MeasureBadge(_badge, Theme.FontCaptionSemibold)
            StatusBadge.DrawBadge(g, New Rectangle(textLeft, pillTop, size.Width, size.Height), _badge, kind)
        End If

        ' Footer strip with the key hints.
        Dim footerTop = h - FooterHeight
        Using b As New SolidBrush(Theme.HoverFill)
            g.FillRectangle(b, 0, footerTop, w, FooterHeight)
        End Using
        Using pen As New Pen(Theme.Border)
            g.DrawLine(pen, 0, footerTop, w, footerTop)
        End Using
        ' The longest key hint that fits left of the buttons.
        Dim hintWidth = Math.Max(0, If(_btnClose.Left > 0, _btnClose.Left - 12, w - Pad) - Pad)
        Dim hint = {"↑ ↓  browse   ·   Ctrl+C  copy   ·   Esc  close", "↑ ↓  browse   ·   Esc  close", "↑ ↓  browse", ""}.
            First(Function(text) TextRenderer.MeasureText(text, Theme.FontCaption).Width <= hintWidth)
        TextRenderer.DrawText(g, hint, Theme.FontCaption, New Rectangle(Pad, footerTop, hintWidth, FooterHeight), Theme.Muted,
                              TextFormatFlags.VerticalCenter Or TextFormatFlags.Left Or TextFormatFlags.SingleLine Or TextFormatFlags.NoPrefix)

        g.SmoothingMode = SmoothingMode.None
        Using pen As New Pen(Theme.BorderStrong)
            g.DrawRectangle(pen, 0, 0, w - 1, h - 1)
        End Using
    End Sub

#End Region

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then
            _timer.Stop()
            _timer.Dispose()
            _photoVersion += 1
            If _photo IsNot Nothing Then
                _photo.Dispose()
                _photo = Nothing
            End If
        End If
        MyBase.Dispose(disposing)
    End Sub

    ''' <summary>The field tiles: two columns, long values on a full-width tile.</summary>
    Private NotInheritable Class FieldsView
        Inherits Control

        Private Const Gap As Integer = 10
        Private Const TilePadX As Integer = 14
        Private Const TilePadY As Integer = 10
        Private Const LabelHeight As Integer = 16

        Private ReadOnly _tiles As New List(Of Tuple(Of Rectangle, PreviewField, Integer))
        Private _fields As New List(Of PreviewField)

        Public Sub New()
            SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or
                     ControlStyles.ResizeRedraw Or ControlStyles.UserPaint, True)
            BackColor = Theme.Card
        End Sub

        Public ReadOnly Property Fields As List(Of PreviewField)
            Get
                Return _fields
            End Get
        End Property

        ''' <summary>Lays the tiles out for <paramref name="width"/> and sets this control's height.</summary>
        Public Sub SetFields(fields As List(Of PreviewField), width As Integer)
            _fields = If(fields, New List(Of PreviewField)())
            _tiles.Clear()
            Dim half = (width - Gap) \ 2
            Dim y = 0
            Dim i = 0
            While i < _fields.Count
                Dim f = _fields(i)
                Dim nextF = If(i + 1 < _fields.Count, _fields(i + 1), Nothing)
                If f.Wide OrElse nextF Is Nothing OrElse nextF.Wide Then
                    Dim vh = ValueHeight(f.Value, width)
                    _tiles.Add(Tuple.Create(New Rectangle(0, y, width, TileHeight(vh)), f, vh))
                    y += TileHeight(vh) + Gap
                    i += 1
                Else
                    Dim vh1 = ValueHeight(f.Value, half)
                    Dim vh2 = ValueHeight(nextF.Value, half)
                    Dim th = TileHeight(Math.Max(vh1, vh2))
                    _tiles.Add(Tuple.Create(New Rectangle(0, y, half, th), f, vh1))
                    _tiles.Add(Tuple.Create(New Rectangle(half + Gap, y, width - half - Gap, th), nextF, vh2))
                    y += th + Gap
                    i += 2
                End If
            End While
            If _fields.Count = 0 Then y = 0 Else y -= Gap
            SetBounds(0, 0, width, Math.Max(1, y))
            Invalidate()
        End Sub

        Private Shared Function ValueHeight(text As String, tileWidth As Integer) As Integer
            Return Math.Max(20, TextRenderer.MeasureText(text, Theme.FontBodySemibold, New Size(tileWidth - TilePadX * 2, Integer.MaxValue),
                                                         TextFormatFlags.WordBreak Or TextFormatFlags.NoPrefix).Height)
        End Function

        Private Shared Function TileHeight(valueHeight As Integer) As Integer
            Return TilePadY + LabelHeight + 3 + valueHeight + TilePadY
        End Function

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g = e.Graphics
            g.Clear(BackColor)
            g.SmoothingMode = SmoothingMode.AntiAlias
            For Each t In _tiles
                Dim r = t.Item1
                Using path = UiHelpers.RoundedRect(New RectangleF(r.X + 0.5F, r.Y + 0.5F, r.Width - 1.0F, r.Height - 1.0F), 10.0F)
                    Using b As New SolidBrush(Theme.HoverFill)
                        g.FillPath(b, path)
                    End Using
                    Using pen As New Pen(Theme.CardBorder)
                        g.DrawPath(pen, path)
                    End Using
                End Using
                TextRenderer.DrawText(g, t.Item2.Label.ToUpperInvariant(), Theme.FontCaptionSemibold,
                                      New Rectangle(r.X + TilePadX, r.Y + TilePadY, r.Width - TilePadX * 2, LabelHeight), Theme.Muted,
                                      TextFormatFlags.Left Or TextFormatFlags.SingleLine Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix)
                Dim valueColor = If(t.Item2.Value = "—", Theme.Muted, Theme.Ink)
                TextRenderer.DrawText(g, t.Item2.Value, Theme.FontBodySemibold,
                                      New Rectangle(r.X + TilePadX, r.Y + TilePadY + LabelHeight + 3, r.Width - TilePadX * 2, t.Item3), valueColor,
                                      TextFormatFlags.Left Or TextFormatFlags.WordBreak Or TextFormatFlags.NoPrefix)
            Next
        End Sub
    End Class

End Class
