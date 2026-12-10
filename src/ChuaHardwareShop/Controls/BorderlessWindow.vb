Option Strict On
Option Explicit On

Imports System.ComponentModel

''' <summary>
''' Base form without the Windows frame. Rounded corners on Windows 11 (DWM), drag by any control
''' passed to <see cref="MakeDraggable"/> (double-click toggles maximize), resize from a 6 px band
''' along the edges even when child controls cover them, and a maximize that stops at the taskbar.
''' </summary>
Public Class BorderlessWindow
    Inherits Form
    Implements IMessageFilter

    Private Const EdgeBand As Integer = 6

    Private _resizable As Boolean = True

    Public Sub New()
        FormBorderStyle = FormBorderStyle.None
        StartPosition = FormStartPosition.CenterScreen
        Font = Theme.FontBody
        DoubleBuffered = True
        AutoScaleMode = AutoScaleMode.None
        Dim appIcon = BrandMark.AppIcon
        If appIcon IsNot Nothing Then Icon = appIcon
    End Sub

    ''' <summary>When True the edges resize the window and dragging handles maximize.</summary>
    <Category("Behavior"), DefaultValue(True)>
    Public Property Resizable As Boolean
        Get
            Return _resizable
        End Get
        Set(value As Boolean)
            _resizable = value
        End Set
    End Property

    ''' <summary>Drop shadow, plus a minimize box and system menu so the taskbar button minimizes.</summary>
    Protected Overrides ReadOnly Property CreateParams As CreateParams
        Get
            Dim cp = MyBase.CreateParams
            cp.ClassStyle = cp.ClassStyle Or NativeMethods.CS_DROPSHADOW
            cp.Style = cp.Style Or NativeMethods.WS_MINIMIZEBOX Or NativeMethods.WS_SYSMENU
            Return cp
        End Get
    End Property

    Protected Overrides Sub OnHandleCreated(e As EventArgs)
        MyBase.OnHandleCreated(e)
        Dim pref = NativeMethods.DWMWCP_ROUND
        Try
            NativeMethods.DwmSetWindowAttribute(Handle, NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE, pref, 4)
        Catch ex As DllNotFoundException
            ' No DWM: square corners.
        Catch ex As EntryPointNotFoundException
        End Try
        UpdateMaximizedBounds()
        If Not DesignMode Then Application.AddMessageFilter(Me)
    End Sub

    Protected Overrides Sub OnHandleDestroyed(e As EventArgs)
        Application.RemoveMessageFilter(Me)
        MyBase.OnHandleDestroyed(e)
    End Sub

#Region "Maximize"

    ''' <summary>Keeps a maximized window inside the working area (not over the taskbar).</summary>
    Private Sub UpdateMaximizedBounds()
        If Not IsHandleCreated Then Return
        Dim scr = Screen.FromHandle(Handle)
        Dim wa = scr.WorkingArea
        Dim sb = scr.Bounds
        ' MaximizedBounds is relative to the monitor's origin.
        MaximizedBounds = New Rectangle(wa.X - sb.X, wa.Y - sb.Y, wa.Width, wa.Height)
    End Sub

    Protected Overrides Sub OnLocationChanged(e As EventArgs)
        MyBase.OnLocationChanged(e)
        If WindowState = FormWindowState.Normal Then UpdateMaximizedBounds()
    End Sub

    Public Sub ToggleMaximize()
        If Not _resizable Then Return
        If WindowState = FormWindowState.Maximized Then
            WindowState = FormWindowState.Normal
        Else
            UpdateMaximizedBounds()
            WindowState = FormWindowState.Maximized
        End If
    End Sub

#End Region

#Region "Drag"

    ''' <summary>Dragging <paramref name="ctrl"/> moves the window; double-clicking it toggles maximize.</summary>
    Public Sub MakeDraggable(ctrl As Control)
        If ctrl Is Nothing Then Return
        AddHandler ctrl.MouseDown,
            Sub(s As Object, e As MouseEventArgs)
                If e.Button <> MouseButtons.Left Then Return
                If e.Clicks >= 2 Then
                    ToggleMaximize()
                    Return
                End If
                NativeMethods.ReleaseCapture()
                NativeMethods.SendMessage(Handle, NativeMethods.WM_NCLBUTTONDOWN, New IntPtr(NativeMethods.HTCAPTION), IntPtr.Zero)
            End Sub
    End Sub

#End Region

#Region "Resize from the edges (children cover them, so watch their mouse messages)"

    Private Function EdgeHit(screenPt As Point) As Integer
        If Not _resizable OrElse WindowState <> FormWindowState.Normal Then Return 0
        Dim pt = PointToClient(screenPt)
        If pt.X < 0 OrElse pt.Y < 0 OrElse pt.X >= Width OrElse pt.Y >= Height Then Return 0
        Dim left = pt.X < EdgeBand
        Dim right = pt.X >= Width - EdgeBand
        Dim top = pt.Y < EdgeBand
        Dim bottom = pt.Y >= Height - EdgeBand
        If top AndAlso left Then Return NativeMethods.HTTOPLEFT
        If top AndAlso right Then Return NativeMethods.HTTOPRIGHT
        If bottom AndAlso left Then Return NativeMethods.HTBOTTOMLEFT
        If bottom AndAlso right Then Return NativeMethods.HTBOTTOMRIGHT
        If left Then Return NativeMethods.HTLEFT
        If right Then Return NativeMethods.HTRIGHT
        If top Then Return NativeMethods.HTTOP
        If bottom Then Return NativeMethods.HTBOTTOM
        Return 0
    End Function

    Private Shared Function CursorFor(hit As Integer) As Cursor
        Select Case hit
            Case NativeMethods.HTLEFT, NativeMethods.HTRIGHT : Return Cursors.SizeWE
            Case NativeMethods.HTTOP, NativeMethods.HTBOTTOM : Return Cursors.SizeNS
            Case NativeMethods.HTTOPLEFT, NativeMethods.HTBOTTOMRIGHT : Return Cursors.SizeNWSE
            Case Else : Return Cursors.SizeNESW
        End Select
    End Function

    Private Function BelongsToMe(hwnd As IntPtr) As Boolean
        If hwnd = Handle Then Return True
        Dim c = Control.FromChildHandle(hwnd)
        Return c IsNot Nothing AndAlso c.FindForm() Is Me
    End Function

    Public Function PreFilterMessage(ByRef m As Message) As Boolean Implements IMessageFilter.PreFilterMessage
        If m.Msg <> NativeMethods.WM_MOUSEMOVE AndAlso m.Msg <> NativeMethods.WM_LBUTTONDOWN Then Return False
        If Not IsHandleCreated OrElse Not Visible OrElse Not BelongsToMe(m.HWnd) Then Return False
        Dim hit = EdgeHit(Control.MousePosition)
        If hit = 0 Then Return False
        If m.Msg = NativeMethods.WM_MOUSEMOVE Then
            Cursor.Current = CursorFor(hit)
            Return False
        End If
        NativeMethods.ReleaseCapture()
        NativeMethods.SendMessage(Handle, NativeMethods.WM_NCLBUTTONDOWN, New IntPtr(hit), IntPtr.Zero)
        Return True
    End Function

#End Region

End Class
