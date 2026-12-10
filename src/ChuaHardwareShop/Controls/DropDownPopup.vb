Option Strict On
Option Explicit On

Imports System.Drawing.Drawing2D

''' <summary>One row of a <see cref="DropDownPopup"/>: the item's index in the combo and its text.</summary>
Friend NotInheritable Class PopupEntry
    Public Sub New(index As Integer, text As String)
        Me.Index = index
        Me.Text = If(text, "")
    End Sub
    Public ReadOnly Property Index As Integer
    Public ReadOnly Property Text As String
End Class

''' <summary>
''' The list that drops down from a <see cref="ModernComboBox"/>: a white card with rounded corners and a shadow that
''' fades and grows open, rows that light up under the mouse (rounded tint + accent bar), a check on the selected item,
''' the typed text highlighted in search results and a thin scrollbar. It never takes the keyboard focus (the combo keeps
''' it and steers the list), so typing to search keeps working.
''' </summary>
Friend NotInheritable Class DropDownPopup
    Inherits Form

    Friend Const RowHeight As Integer = 36
    Private Const MaxRows As Integer = 8
    Private Const Pad As Integer = 6
    Private Const ScrollWidth As Integer = 10
    Private Const OpenMs As Double = 170.0

    Private _entries As New List(Of PopupEntry)
    Private _filter As String = ""
    Private _selected As Integer = -1
    Private _highlight As Integer = -1
    Private _scroll As Integer
    Private _pressRow As Integer = -1
    Private _dragStartY As Integer = -1
    Private _dragStartScroll As Integer
    Private _emptyText As String = "No items"
    Private _finalBounds As Rectangle
    Private _openUp As Boolean
    Private _lastMouse As Point
    Private ReadOnly _timer As New Timer With {.Interval = 15}
    Private ReadOnly _clock As New Stopwatch()

    ''' <summary>The user clicked an item: its index in the combo.</summary>
    Public Event Picked As EventHandler(Of Integer)

    Public Sub New()
        FormBorderStyle = FormBorderStyle.None
        ShowInTaskbar = False
        StartPosition = FormStartPosition.Manual
        BackColor = Theme.Card
        DoubleBuffered = True
        Font = Theme.FontBody
        AutoScaleMode = AutoScaleMode.None
        AddHandler _timer.Tick, AddressOf AnimateOpen
    End Sub

#Region "Window behaviour (no activation, shadow, rounded corners)"

    Protected Overrides ReadOnly Property ShowWithoutActivation As Boolean
        Get
            Return True
        End Get
    End Property

    Protected Overrides ReadOnly Property CreateParams As CreateParams
        Get
            Dim cp = MyBase.CreateParams
            cp.ExStyle = cp.ExStyle Or NativeMethods.WS_EX_TOOLWINDOW Or NativeMethods.WS_EX_NOACTIVATE
            cp.ClassStyle = cp.ClassStyle Or NativeMethods.CS_DROPSHADOW
            Return cp
        End Get
    End Property

    Protected Overrides Sub OnHandleCreated(e As EventArgs)
        MyBase.OnHandleCreated(e)
        Dim pref = NativeMethods.DWMWCP_ROUNDSMALL
        Try
            NativeMethods.DwmSetWindowAttribute(Handle, NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE, pref, 4)
        Catch ex As DllNotFoundException
        Catch ex As EntryPointNotFoundException
        End Try
    End Sub

    Protected Overrides Sub WndProc(ByRef m As Message)
        ' Clicking the list must not take the focus away from the combo.
        If m.Msg = NativeMethods.WM_MOUSEACTIVATE Then
            m.Result = New IntPtr(NativeMethods.MA_NOACTIVATE)
            Return
        End If
        MyBase.WndProc(m)
    End Sub

#End Region

#Region "Content and opening"

    ''' <summary>The combo index of the highlighted row, or -1.</summary>
    Public ReadOnly Property HighlightedItem As Integer
        Get
            Return If(_highlight >= 0 AndAlso _highlight < _entries.Count, _entries(_highlight).Index, -1)
        End Get
    End Property

    ''' <summary>
    ''' Fills the list. With a <paramref name="filter"/> the first match is highlighted and the matching text is drawn in
    ''' the accent colour; otherwise the selected item is highlighted and scrolled into view.
    ''' </summary>
    Public Sub SetContent(entries As List(Of PopupEntry), selected As Integer, filter As String, emptyText As String)
        _entries = If(entries, New List(Of PopupEntry))
        _selected = selected
        _filter = If(filter, "").Trim()
        _emptyText = emptyText
        _scroll = 0
        If _filter.Length > 0 Then
            _highlight = If(_entries.Count > 0, 0, -1)
        Else
            _highlight = _entries.FindIndex(Function(x) x.Index = selected)
            If _highlight < 0 AndAlso _entries.Count > 0 Then _highlight = 0
        End If
        EnsureVisible(center:=_filter.Length = 0)
        Invalidate()
    End Sub

    Private ReadOnly Property ViewHeight As Integer
        Get
            Return Math.Max(1, Math.Min(MaxRows, _entries.Count)) * RowHeight
        End Get
    End Property

    Private ReadOnly Property MaxScroll As Integer
        Get
            Return Math.Max(0, _entries.Count * RowHeight - ViewHeight)
        End Get
    End Property

    ''' <summary>Shows the list under <paramref name="anchor"/> (screen coordinates), or above it when there is no room below.</summary>
    Public Sub Open(anchor As Rectangle, owner As Form)
        Dim h = ViewHeight + Pad * 2
        Dim w = anchor.Width
        Dim wa = Screen.FromRectangle(anchor).WorkingArea
        Dim below = anchor.Bottom + 4
        _openUp = below + h > wa.Bottom AndAlso anchor.Top - 4 - h >= wa.Top
        Dim x = Math.Max(wa.Left, Math.Min(anchor.Left, wa.Right - w))
        _finalBounds = New Rectangle(x, If(_openUp, anchor.Top - 4 - h, below), w, h)

        If Visible Then
            ' Already open (the user is typing): just follow the new size.
            If Not _clock.IsRunning Then Bounds = _finalBounds
            Return
        End If
        _lastMouse = MousePosition
        Opacity = 0
        Bounds = FrameBounds(0.0)
        If owner IsNot Nothing Then Show(owner) Else Show()
        _clock.Restart()
        _timer.Start()
    End Sub

    ''' <summary>Grows from 80 % of its height and slides 8 px, from the side of the combo.</summary>
    Private Function FrameBounds(t As Double) As Rectangle
        Dim hh = CInt(_finalBounds.Height * (0.8 + 0.2 * t))
        Dim slide = CInt(8 * (1.0 - t))
        Dim y = If(_openUp, _finalBounds.Bottom - hh + slide, _finalBounds.Top - slide)
        Return New Rectangle(_finalBounds.X, y, _finalBounds.Width, hh)
    End Function

    Private Sub AnimateOpen(sender As Object, e As EventArgs)
        Dim t = Math.Min(1.0, _clock.Elapsed.TotalMilliseconds / OpenMs)
        Dim eased = 1.0 - Math.Pow(1.0 - t, 3)
        Opacity = eased
        Bounds = FrameBounds(eased)
        If t >= 1.0 Then
            _timer.Stop()
            _clock.Reset()
            Bounds = _finalBounds
        End If
        Invalidate()
    End Sub

    Public Sub CloseList()
        _timer.Stop()
        _clock.Reset()
        _dragStartY = -1
        _pressRow = -1
        If Visible Then Hide()
    End Sub

#End Region

#Region "Keyboard and scrolling (driven by the combo)"

    Public Sub MoveHighlight(delta As Integer)
        If _entries.Count = 0 Then Return
        _highlight = Math.Max(0, Math.Min(_entries.Count - 1, If(_highlight < 0, 0, _highlight + delta)))
        EnsureVisible(center:=False)
        Invalidate()
    End Sub

    Public Sub MoveToEdge(last As Boolean)
        If _entries.Count = 0 Then Return
        _highlight = If(last, _entries.Count - 1, 0)
        EnsureVisible(center:=False)
        Invalidate()
    End Sub

    Public ReadOnly Property PageRows As Integer
        Get
            Return Math.Max(1, MaxRows - 1)
        End Get
    End Property

    Public Sub ScrollBy(pixels As Integer)
        Dim old = _scroll
        _scroll = Math.Max(0, Math.Min(MaxScroll, _scroll + pixels))
        If _scroll <> old Then Invalidate()
    End Sub

    Private Sub EnsureVisible(center As Boolean)
        If _highlight < 0 Then Return
        Dim top = _highlight * RowHeight
        If center Then
            _scroll = top - (ViewHeight - RowHeight) \ 2
        ElseIf top < _scroll Then
            _scroll = top
        ElseIf top + RowHeight > _scroll + ViewHeight Then
            _scroll = top + RowHeight - ViewHeight
        End If
        _scroll = Math.Max(0, Math.Min(MaxScroll, _scroll))
    End Sub

#End Region

#Region "Mouse"

    Private Function RowAt(y As Integer) As Integer
        If y < Pad OrElse y >= Pad + ViewHeight Then Return -1
        Dim row = (y - Pad + _scroll) \ RowHeight
        Return If(row >= 0 AndAlso row < _entries.Count, row, -1)
    End Function

    Private ReadOnly Property ThumbRect As Rectangle
        Get
            If MaxScroll <= 0 Then Return Rectangle.Empty
            Dim track = ViewHeight
            Dim thumb = Math.Max(26, CInt(track * CDbl(ViewHeight) / (_entries.Count * RowHeight)))
            Dim y = Pad + CInt((track - thumb) * CDbl(_scroll) / MaxScroll)
            Return New Rectangle(ClientSize.Width - ScrollWidth + 2, y, 4, thumb)
        End Get
    End Property

    Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
        MyBase.OnMouseDown(e)
        If e.Button <> MouseButtons.Left Then Return
        If MaxScroll > 0 AndAlso e.X >= ClientSize.Width - ScrollWidth - 2 Then
            Dim thumb = ThumbRect
            If Not thumb.Contains(New Point(thumb.X, e.Y)) Then
                ' Click on the track: jump there.
                _scroll = Math.Max(0, Math.Min(MaxScroll, CInt((e.Y - Pad - thumb.Height / 2.0) / (ViewHeight - thumb.Height) * MaxScroll)))
                Invalidate()
            End If
            _dragStartY = e.Y
            _dragStartScroll = _scroll
            Capture = True
            Return
        End If
        _pressRow = RowAt(e.Y)
    End Sub

    Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
        MyBase.OnMouseMove(e)
        If _dragStartY >= 0 Then
            Dim thumb = ThumbRect
            Dim travel = Math.Max(1, ViewHeight - thumb.Height)
            _scroll = Math.Max(0, Math.Min(MaxScroll, _dragStartScroll + CInt((e.Y - _dragStartY) * CDbl(MaxScroll) / travel)))
            Invalidate()
            Return
        End If
        Dim row = RowAt(e.Y)
        Cursor = If(row >= 0 AndAlso e.X < ClientSize.Width - ScrollWidth - 2, Cursors.Hand, Cursors.Default)
        ' The list opening (or growing) under a resting pointer is not the user pointing at a row.
        Dim pt = MousePosition
        If pt = _lastMouse Then Return
        _lastMouse = pt
        If row >= 0 AndAlso row <> _highlight Then
            _highlight = row
            Invalidate()
        End If
    End Sub

    Protected Overrides Sub OnMouseUp(e As MouseEventArgs)
        MyBase.OnMouseUp(e)
        If _dragStartY >= 0 Then
            _dragStartY = -1
            Capture = False
            Invalidate()
            Return
        End If
        Dim row = RowAt(e.Y)
        If e.Button = MouseButtons.Left AndAlso row >= 0 AndAlso row = _pressRow Then RaiseEvent Picked(Me, _entries(row).Index)
        _pressRow = -1
    End Sub

    Protected Overrides Sub OnMouseWheel(e As MouseEventArgs)
        MyBase.OnMouseWheel(e)
        ScrollBy(-Math.Sign(e.Delta) * RowHeight * 2)
    End Sub

#End Region

#Region "Painting"

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g = e.Graphics
        g.Clear(Theme.Card)
        Dim p = Theme.Current
        Dim w = ClientSize.Width
        Dim h = ClientSize.Height

        If _entries.Count = 0 Then
            TextRenderer.DrawText(g, _emptyText, Theme.FontBody, New Rectangle(Pad, 0, w - Pad * 2, h), Theme.Muted,
                                  TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix)
        Else
            Dim scrollable = MaxScroll > 0
            Dim rowWidth = w - Pad * 2 - If(scrollable, ScrollWidth - 2, 0)
            g.SetClip(New Rectangle(0, Pad, w, Math.Max(0, h - Pad * 2)))
            Dim first = Math.Max(0, _scroll \ RowHeight)
            Dim last = Math.Min(_entries.Count - 1, (_scroll + ViewHeight) \ RowHeight)
            For i = first To last
                Dim entry = _entries(i)
                Dim row As New Rectangle(Pad, Pad + i * RowHeight - _scroll, rowWidth, RowHeight)
                Dim isSelected = entry.Index = _selected

                If i = _highlight Then
                    g.SmoothingMode = SmoothingMode.AntiAlias
                    Using path = UiHelpers.RoundedRect(New RectangleF(row.X, row.Y + 2, row.Width, row.Height - 4), 7.0F),
                          b As New SolidBrush(p.Surface)
                        g.FillPath(b, path)
                    End Using
                    Using bar = UiHelpers.RoundedRect(New RectangleF(row.X + 3, row.Y + 11, 3, row.Height - 22), 1.5F),
                          b As New SolidBrush(p.Accent)
                        g.FillPath(b, bar)
                    End Using
                    g.SmoothingMode = SmoothingMode.None
                End If

                Dim textRect As New Rectangle(row.X + 14, row.Y, row.Width - 14 - If(isSelected, 30, 8), row.Height)
                Dim font = If(isSelected, Theme.FontBodySemibold, Theme.FontBody)
                Dim color = If(isSelected, p.Accent, Theme.Ink)
                If Not DrawWithMatch(g, entry.Text, font, color, p.Accent, textRect) Then
                    TextRenderer.DrawText(g, entry.Text, font, textRect, color,
                                          TextFormatFlags.VerticalCenter Or TextFormatFlags.Left Or TextFormatFlags.SingleLine Or
                                          TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix)
                End If
                If isSelected Then Icons.Draw(g, Icons.Check, New Rectangle(row.Right - 30, row.Y, 24, row.Height), p.Accent, 9.5F)
            Next
            g.ResetClip()

            If scrollable Then
                Dim thumb = ThumbRect
                g.SmoothingMode = SmoothingMode.AntiAlias
                Using path = UiHelpers.RoundedRect(New RectangleF(thumb.X, thumb.Y, thumb.Width, thumb.Height), 2.0F),
                      b As New SolidBrush(If(_dragStartY >= 0, Theme.Muted, Theme.BorderStrong))
                    g.FillPath(b, path)
                End Using
                g.SmoothingMode = SmoothingMode.None
            End If
        End If

        Using pen As New Pen(Theme.Border)
            g.DrawRectangle(pen, 0, 0, w - 1, h - 1)
        End Using
    End Sub

    ''' <summary>
    ''' Draws "Portland <b>Cem</b>ent" with the typed text in the accent colour. False when there is nothing to
    ''' highlight or the text does not fit (the caller then draws it plainly with an ellipsis).
    ''' </summary>
    Private Function DrawWithMatch(g As Graphics, text As String, font As Font, color As Color, accent As Color, rect As Rectangle) As Boolean
        If _filter.Length = 0 Then Return False
        Dim pos = text.IndexOf(_filter, StringComparison.OrdinalIgnoreCase)
        If pos < 0 Then Return False
        Const flags As TextFormatFlags = TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine Or TextFormatFlags.NoPrefix Or
                                         TextFormatFlags.VerticalCenter Or TextFormatFlags.Left
        Dim parts = {text.Substring(0, pos), text.Substring(pos, _filter.Length), text.Substring(pos + _filter.Length)}
        Dim fonts = {font, Theme.FontBodySemibold, font}
        Dim colors = {color, accent, color}
        Dim widths(2) As Integer
        Dim total = 0
        For i = 0 To 2
            widths(i) = If(parts(i).Length = 0, 0, TextRenderer.MeasureText(g, parts(i), fonts(i), New Size(Integer.MaxValue, rect.Height), flags).Width)
            total += widths(i)
        Next
        If total > rect.Width Then Return False
        Dim x = rect.X
        For i = 0 To 2
            If parts(i).Length = 0 Then Continue For
            TextRenderer.DrawText(g, parts(i), fonts(i), New Rectangle(x, rect.Y, widths(i) + 2, rect.Height), colors(i), flags)
            x += widths(i)
        Next
        Return True
    End Function

#End Region

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then
            _timer.Stop()
            _timer.Dispose()
        End If
        MyBase.Dispose(disposing)
    End Sub

End Class
