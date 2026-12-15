Option Strict On
Option Explicit On

Imports System.Drawing.Drawing2D
Imports System.Runtime.InteropServices

''' <summary>
''' Modern overlay scroll bars for the whole app. The Windows scroll bars of a grid or a scrolling panel are hidden and a
''' thin rounded thumb floats over the right (and bottom) edge instead:
''' <list type="bullet">
''' <item>hidden while nothing happens; it slides in when the pointer is over the area or the content scrolls
''' (wheel, keys, code), and slides out about a second later;</item>
''' <item>6 px wide, 10 px and darker when the pointer is near the edge, accent-coloured while dragged;</item>
''' <item>drag the thumb to scroll; wheel, keyboard and Shift+wheel (sideways) keep working.</item>
''' </list>
''' <see cref="UiHelpers.StyleGrid(DataGridView, AppModule)"/> attaches every grid; scrolling panels call
''' <see cref="Attach(ScrollableControl)"/>. Attaching twice does nothing.
''' </summary>
Public NotInheritable Class ModernScroll

    Private Sub New()
    End Sub

    Private Shared ReadOnly Bars As New List(Of ScrollThumb)
    Private Shared ReadOnly Attached As New HashSet(Of Control)
    Private Shared ReadOnly Ticker As New Timer With {.Interval = 30}

    Shared Sub New()
        AddHandler Ticker.Tick, Sub(s, e) Tick()
    End Sub

    ''' <summary>Grid: native bars off, wheel handled here, thumbs drawn inside the grid.</summary>
    Public Shared Sub Attach(grid As DataGridView)
        If grid Is Nothing OrElse Attached.Contains(grid) Then Return
        Attached.Add(grid)
        grid.ScrollBars = ScrollBars.None
        Dim adapter As New GridAdapter(grid)
        AddHandler grid.MouseWheel, Sub(s, e) adapter.OnWheel(e)
        Register(adapter)
    End Sub

    ''' <summary>AutoScroll panel or page: native bars hidden (the panel still scrolls), thumbs drawn over its edge.</summary>
    Public Shared Sub Attach(panel As ScrollableControl)
        If panel Is Nothing OrElse Attached.Contains(panel) Then Return
        Attached.Add(panel)
        Dim hider As New NativeBarHider()
        If panel.IsHandleCreated Then hider.Hook(panel.Handle)
        AddHandler panel.HandleCreated, Sub(s, e) hider.Hook(panel.Handle)
        AddHandler panel.HandleDestroyed, Sub(s, e) hider.ReleaseHandle()
        Register(New PanelAdapter(panel))
    End Sub

    Private Shared Sub Register(adapter As ScrollAdapter)
        Dim pair = {New ScrollThumb(adapter, True), New ScrollThumb(adapter, False)}
        Bars.AddRange(pair)
        AddHandler adapter.Target.Disposed,
            Sub(s, e)
                Attached.Remove(adapter.Target)
                For Each b In pair
                    Bars.Remove(b)
                    If Not b.IsDisposed Then b.Dispose()
                Next
                If Bars.Count = 0 Then Ticker.Stop()
            End Sub
        Ticker.Start()
    End Sub

    Private Shared Sub Tick()
        Dim cursor = Control.MousePosition
        For Each b In Bars.ToArray()
            Try
                b.Follow(cursor)
            Catch ex As ObjectDisposedException
                Bars.Remove(b)
            Catch ex As InvalidOperationException
                ' A grid in the middle of a data-source change: try again on the next tick.
            End Try
        Next
    End Sub

#Region "Adapters: what scrolls and how far"

    ''' <summary>Content length, visible length and position in one direction (any unit: rows or pixels).</summary>
    Friend Structure ScrollMetrics
        Public Content As Integer
        Public Page As Integer
        Public Value As Integer

        Public ReadOnly Property MaxValue As Integer
            Get
                Return Math.Max(0, Content - Page)
            End Get
        End Property

        Public ReadOnly Property CanScroll As Boolean
            Get
                Return Page > 0 AndAlso Content > Page
            End Get
        End Property
    End Structure

    Friend MustInherit Class ScrollAdapter
        Public MustOverride ReadOnly Property Target As Control
        ''' <summary>The control the thumbs are children of.</summary>
        Public MustOverride Function Host() As Control
        ''' <summary>The scrolling viewport in <see cref="Host"/> coordinates (grid: below the column headers).</summary>
        Public MustOverride Function Viewport() As Rectangle
        Public MustOverride Function Metrics(vertical As Boolean) As ScrollMetrics
        Public MustOverride Sub ScrollTo(vertical As Boolean, value As Integer)
    End Class

    ''' <summary>Vertical in rows (FirstDisplayedScrollingRowIndex), horizontal in pixels (HorizontalScrollingOffset).</summary>
    Private NotInheritable Class GridAdapter
        Inherits ScrollAdapter

        Private ReadOnly _grid As DataGridView

        Public Sub New(grid As DataGridView)
            _grid = grid
        End Sub

        Public Overrides ReadOnly Property Target As Control
            Get
                Return _grid
            End Get
        End Property

        Public Overrides Function Host() As Control
            Return _grid
        End Function

        Public Overrides Function Viewport() As Rectangle
            Dim top = If(_grid.ColumnHeadersVisible, _grid.ColumnHeadersHeight, 0)
            Dim left = If(_grid.RowHeadersVisible, _grid.RowHeadersWidth, 0)
            Return New Rectangle(left, top, Math.Max(0, _grid.ClientSize.Width - left), Math.Max(0, _grid.ClientSize.Height - top))
        End Function

        Public Overrides Function Metrics(vertical As Boolean) As ScrollMetrics
            Dim m As New ScrollMetrics()
            If vertical Then
                Dim visibleRows = _grid.Rows.GetRowCount(DataGridViewElementStates.Visible)
                m.Content = visibleRows
                m.Page = Math.Max(1, _grid.DisplayedRowCount(False))
                Dim first = _grid.FirstDisplayedScrollingRowIndex
                If first < 0 Then
                    m.Value = 0
                ElseIf visibleRows = _grid.Rows.Count Then
                    m.Value = first
                Else
                    m.Value = VisibleIndexOf(first)
                End If
            Else
                m.Content = _grid.Columns.GetColumnsWidth(DataGridViewElementStates.Visible)
                m.Page = Viewport().Width
                m.Value = _grid.HorizontalScrollingOffset
            End If
            Return m
        End Function

        Private Function VisibleIndexOf(rowIndex As Integer) As Integer
            Dim n = 0
            For i = 0 To Math.Min(rowIndex, _grid.Rows.Count) - 1
                If _grid.Rows(i).Visible Then n += 1
            Next
            Return n
        End Function

        Public Overrides Sub ScrollTo(vertical As Boolean, value As Integer)
            Dim m = Metrics(vertical)
            value = Math.Max(0, Math.Min(m.MaxValue, value))
            Try
                If vertical Then
                    Dim seen = 0
                    For i = 0 To _grid.Rows.Count - 1
                        If Not _grid.Rows(i).Visible Then Continue For
                        If seen = value Then
                            If _grid.FirstDisplayedScrollingRowIndex <> i Then _grid.FirstDisplayedScrollingRowIndex = i
                            Exit For
                        End If
                        seen += 1
                    Next
                ElseIf _grid.HorizontalScrollingOffset <> value Then
                    _grid.HorizontalScrollingOffset = value
                End If
            Catch ex As InvalidOperationException
                ' Frozen rows or a cell being edited: leave the position as it is.
            Catch ex As ArgumentOutOfRangeException
            End Try
        End Sub

        ''' <summary>The native bars are off, so the grid would not scroll on the wheel by itself.</summary>
        Public Sub OnWheel(e As MouseEventArgs)
            Dim handled = TryCast(e, HandledMouseEventArgs)
            If handled IsNot Nothing Then
                If handled.Handled Then Return
                handled.Handled = True
            End If
            Dim notches = -e.Delta / 120.0
            If (Control.ModifierKeys And Keys.Shift) = Keys.Shift Then
                ScrollTo(False, Metrics(False).Value + CInt(Math.Round(notches * 60)))
            Else
                Dim lines = SystemInformation.MouseWheelScrollLines
                Dim m = Metrics(True)
                Dim rows = If(lines <= 0, m.Page, lines)
                Dim delta = CInt(Math.Round(notches * rows))
                If delta = 0 Then delta = Math.Sign(notches)
                ScrollTo(True, m.Value + delta)
            End If
        End Sub
    End Class

    ''' <summary>AutoScroll panels, in pixels. Thumbs live in the nearest ancestor that is not a layout panel.</summary>
    Private NotInheritable Class PanelAdapter
        Inherits ScrollAdapter

        Private ReadOnly _panel As ScrollableControl

        Public Sub New(panel As ScrollableControl)
            _panel = panel
        End Sub

        Public Overrides ReadOnly Property Target As Control
            Get
                Return _panel
            End Get
        End Property

        Public Overrides Function Host() As Control
            Dim h = _panel.Parent
            ' A TableLayoutPanel or FlowLayoutPanel would lay the thumb out in a cell: go up to a plain container.
            While h IsNot Nothing AndAlso (TypeOf h Is TableLayoutPanel OrElse TypeOf h Is FlowLayoutPanel)
                h = h.Parent
            End While
            Return h
        End Function

        Public Overrides Function Viewport() As Rectangle
            Dim h = Host()
            If h Is Nothing OrElse Not _panel.IsHandleCreated OrElse Not h.IsHandleCreated Then Return Rectangle.Empty
            Dim topLeft = h.PointToClient(_panel.PointToScreen(Point.Empty))
            Return New Rectangle(topLeft, _panel.ClientSize)
        End Function

        Public Overrides Function Metrics(vertical As Boolean) As ScrollMetrics
            Dim m As New ScrollMetrics()
            If Not _panel.AutoScroll Then Return m
            Dim display = _panel.DisplayRectangle
            If vertical Then
                If Not _panel.VerticalScroll.Visible Then Return m
                m.Content = display.Height
                m.Page = _panel.ClientSize.Height
                m.Value = -_panel.AutoScrollPosition.Y
            Else
                If Not _panel.HorizontalScroll.Visible Then Return m
                m.Content = display.Width
                m.Page = _panel.ClientSize.Width
                m.Value = -_panel.AutoScrollPosition.X
            End If
            Return m
        End Function

        Public Overrides Sub ScrollTo(vertical As Boolean, value As Integer)
            Dim m = Metrics(vertical)
            value = Math.Max(0, Math.Min(m.MaxValue, value))
            Dim x = -_panel.AutoScrollPosition.X
            Dim y = -_panel.AutoScrollPosition.Y
            If vertical Then y = value Else x = value
            _panel.AutoScrollPosition = New Point(x, y)
        End Sub
    End Class

    ''' <summary>
    ''' Removes WS_VSCROLL / WS_HSCROLL each time Windows measures the frame, so the panel's own bars never take space or
    ''' paint. WinForms still tracks the scroll range and position, so the wheel, the keys and AutoScrollPosition work.
    ''' </summary>
    Private NotInheritable Class NativeBarHider
        Inherits NativeWindow

        Private Const WM_NCCALCSIZE As Integer = &H83
        Private Const GWL_STYLE As Integer = -16
        Private Const WS_VSCROLL As Integer = &H200000
        Private Const WS_HSCROLL As Integer = &H100000

        <DllImport("user32.dll", EntryPoint:="GetWindowLong")>
        Private Shared Function GetWindowLong(hWnd As IntPtr, index As Integer) As Integer
        End Function

        <DllImport("user32.dll", EntryPoint:="SetWindowLong")>
        Private Shared Function SetWindowLong(hWnd As IntPtr, index As Integer, value As Integer) As Integer
        End Function

        <DllImport("user32.dll")>
        Private Shared Function SetWindowPos(hWnd As IntPtr, after As IntPtr, x As Integer, y As Integer, cx As Integer, cy As Integer,
                                             flags As Integer) As Boolean
        End Function

        ' NOSIZE, NOMOVE, NOZORDER, NOACTIVATE, FRAMECHANGED
        Private Const SWP_FRAMECHANGED_ONLY As Integer = &H1 Or &H2 Or &H4 Or &H10 Or &H20

        ''' <summary>
        ''' Subclasses the window and re-measures its frame at once: a panel laid out before it had a handle is created with
        ''' its bars already showing, and nothing else would make Windows measure it again.
        ''' </summary>
        Public Sub Hook(hWnd As IntPtr)
            If Handle <> IntPtr.Zero Then ReleaseHandle()
            AssignHandle(hWnd)
            SetWindowPos(hWnd, IntPtr.Zero, 0, 0, 0, 0, SWP_FRAMECHANGED_ONLY)
        End Sub

        Protected Overrides Sub WndProc(ByRef m As Message)
            If m.Msg = WM_NCCALCSIZE Then
                Dim style = GetWindowLong(m.HWnd, GWL_STYLE)
                If (style And (WS_VSCROLL Or WS_HSCROLL)) <> 0 Then SetWindowLong(m.HWnd, GWL_STYLE, style And Not (WS_VSCROLL Or WS_HSCROLL))
            End If
            MyBase.WndProc(m)
        End Sub
    End Class

#End Region

#Region "The thumb"

    ''' <summary>One floating thumb (vertical or horizontal), shaped by a rounded Region so the content shows around it.</summary>
    Private NotInheritable Class ScrollThumb
        Inherits Control

        Private Const IdleThickness As Single = 6.0F
        Private Const HoverThickness As Single = 10.0F
        Private Const EdgeMargin As Integer = 3
        Private Const HotZone As Integer = 16
        Private Const MinThumb As Integer = 28
        Private Shared ReadOnly LingerTime As TimeSpan = TimeSpan.FromMilliseconds(1100)

        Private ReadOnly _adapter As ScrollAdapter
        Private ReadOnly _vertical As Boolean
        Private _thickness As Single
        Private _lastValue As Integer = Integer.MinValue
        Private _lastActivity As DateTime = DateTime.MinValue
        Private _hot As Boolean
        Private _dragging As Boolean
        Private _dragStart As Point
        Private _dragStartValue As Integer
        Private _track As Rectangle
        Private _metrics As ScrollMetrics
        Private _shapeKey As Rectangle

        Public Sub New(adapter As ScrollAdapter, vertical As Boolean)
            _adapter = adapter
            _vertical = vertical
            SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or ControlStyles.UserPaint Or
                     ControlStyles.ResizeRedraw, True)
            SetStyle(ControlStyles.Selectable, False)
            TabStop = False
            Visible = False
            Cursor = Cursors.Default
        End Sub

        ''' <summary>Called by the shared timer: follows the content, shows / hides and animates.</summary>
        Public Sub Follow(cursor As Point)
            Dim target = _adapter.Target
            If target.IsDisposed OrElse Not target.IsHandleCreated OrElse Not target.Visible Then
                HideNow()
                Return
            End If
            _metrics = _adapter.Metrics(_vertical)
            If Not _metrics.CanScroll Then
                HideNow()
                _lastValue = Integer.MinValue
                Return
            End If

            Dim host = _adapter.Host()
            If host Is Nothing OrElse host.IsDisposed OrElse Not host.IsHandleCreated Then Return
            If Parent IsNot host Then
                If Parent IsNot Nothing Then Parent.Controls.Remove(Me)
                host.Controls.Add(Me)
            End If

            Dim view = _adapter.Viewport()
            If view.Width < 30 OrElse view.Height < 30 Then
                HideNow()
                Return
            End If

            ' Activity: the position changed (wheel, keys, code), or the pointer is over the area.
            If _lastValue <> Integer.MinValue AndAlso _metrics.Value <> _lastValue Then _lastActivity = DateTime.UtcNow
            _lastValue = _metrics.Value
            Dim screenView = New Rectangle(host.PointToScreen(view.Location), view.Size)
            Dim form = target.FindForm()
            Dim active = form IsNot Nothing AndAlso Form.ActiveForm Is form
            Dim over = active AndAlso screenView.Contains(cursor)
            If over Then _lastActivity = DateTime.UtcNow

            Dim edge = If(_vertical, New Rectangle(screenView.Right - HotZone, screenView.Top, HotZone, screenView.Height),
                                     New Rectangle(screenView.Left, screenView.Bottom - HotZone, screenView.Width, HotZone))
            _hot = _dragging OrElse (over AndAlso edge.Contains(cursor))

            Dim wanted As Single
            If _dragging Then
                wanted = HoverThickness
            ElseIf DateTime.UtcNow - _lastActivity < LingerTime Then
                wanted = If(_hot, HoverThickness, IdleThickness)
            Else
                wanted = 0F
            End If
            ' Ease toward the wanted thickness (slides in and out).
            _thickness += (wanted - _thickness) * 0.35F
            If Math.Abs(wanted - _thickness) < 0.3F Then _thickness = wanted
            If _thickness < 0.5F Then
                HideNow()
                Return
            End If

            Dim t = CInt(Math.Ceiling(_thickness))
            If _vertical Then
                _track = New Rectangle(view.Right - EdgeMargin - t, view.Top + EdgeMargin, t, view.Height - EdgeMargin * 2 - If(HasSibling(), 12, 0))
            Else
                _track = New Rectangle(view.Left + EdgeMargin, view.Bottom - EdgeMargin - t, view.Width - EdgeMargin * 2 - If(HasSibling(), 12, 0), t)
            End If
            Dim length = If(_vertical, _track.Height, _track.Width)
            If length < MinThumb Then
                HideNow()
                Return
            End If
            Dim thumbLen = Math.Max(MinThumb, CInt(length * CDbl(_metrics.Page) / _metrics.Content))
            thumbLen = Math.Min(length, thumbLen)
            Dim offset = If(_metrics.MaxValue = 0, 0, CInt((length - thumbLen) * CDbl(Math.Min(_metrics.Value, _metrics.MaxValue)) / _metrics.MaxValue))
            Dim bounds = If(_vertical, New Rectangle(_track.X, _track.Y + offset, t, thumbLen),
                                       New Rectangle(_track.X + offset, _track.Y, thumbLen, t))
            If Me.Bounds <> bounds Then Me.Bounds = bounds
            If _shapeKey.Size <> bounds.Size Then
                _shapeKey = bounds
                Using path = UiHelpers.RoundedRect(New RectangleF(0, 0, bounds.Width, bounds.Height), Math.Min(bounds.Width, bounds.Height) / 2.0F)
                    Dim old = Region
                    Region = New Region(path)
                    If old IsNot Nothing Then old.Dispose()
                End Using
            End If
            If Not Visible Then Visible = True
            If host.Controls.GetChildIndex(Me) <> 0 Then BringToFront()
            Invalidate()
        End Sub

        ''' <summary>True when the other direction also scrolls: leave the corner free.</summary>
        Private Function HasSibling() As Boolean
            Return _adapter.Metrics(Not _vertical).CanScroll
        End Function

        Private Sub HideNow()
            _thickness = 0F
            If Visible AndAlso Not _dragging Then Visible = False
        End Sub

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim color As Color
            If _dragging Then
                color = Theme.Current.Accent
            ElseIf _hot Then
                color = Theme.Blend(Theme.Muted, Theme.Card, 0.15)
            Else
                color = Theme.Blend(Theme.Muted, Theme.Card, 0.45)
            End If
            e.Graphics.Clear(color)
        End Sub

        Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
            MyBase.OnMouseDown(e)
            If e.Button <> MouseButtons.Left Then Return
            _dragging = True
            _dragStart = Control.MousePosition
            _dragStartValue = _adapter.Metrics(_vertical).Value
            Capture = True
            Invalidate()
        End Sub

        Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
            MyBase.OnMouseMove(e)
            If Not _dragging Then Return
            Dim m = _adapter.Metrics(_vertical)
            Dim length = If(_vertical, _track.Height, _track.Width)
            Dim thumbLen = If(_vertical, Height, Width)
            Dim free = Math.Max(1, length - thumbLen)
            Dim moved = If(_vertical, Control.MousePosition.Y - _dragStart.Y, Control.MousePosition.X - _dragStart.X)
            _adapter.ScrollTo(_vertical, _dragStartValue + CInt(Math.Round(moved * CDbl(m.MaxValue) / free)))
            _lastActivity = DateTime.UtcNow
            Follow(Control.MousePosition)
        End Sub

        Protected Overrides Sub OnMouseUp(e As MouseEventArgs)
            MyBase.OnMouseUp(e)
            _dragging = False
            Capture = False
            Invalidate()
        End Sub

        Protected Overrides Sub OnMouseCaptureChanged(e As EventArgs)
            MyBase.OnMouseCaptureChanged(e)
            _dragging = False
        End Sub

        ''' <summary>The wheel over the thumb scrolls the content underneath.</summary>
        Protected Overrides Sub OnMouseWheel(e As MouseEventArgs)
            MyBase.OnMouseWheel(e)
            Dim m = _adapter.Metrics(_vertical)
            Dim stepSize = If(TypeOf _adapter Is GridAdapter AndAlso _vertical, 3, 60)
            _adapter.ScrollTo(_vertical, m.Value - Math.Sign(e.Delta) * stepSize)
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing AndAlso Region IsNot Nothing Then Region.Dispose()
            MyBase.Dispose(disposing)
        End Sub
    End Class

#End Region

End Class
