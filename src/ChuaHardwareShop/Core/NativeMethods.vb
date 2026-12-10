Option Strict On
Option Explicit On

Imports System.Runtime.InteropServices

''' <summary>Win32 calls used by the borderless windows and the modern text box.</summary>
Friend NotInheritable Class NativeMethods

    Private Sub New()
    End Sub

    Friend Const WM_NCLBUTTONDOWN As Integer = &HA1
    Friend Const WM_MOUSEMOVE As Integer = &H200
    Friend Const WM_LBUTTONDOWN As Integer = &H201

    Friend Const HTCAPTION As Integer = 2
    Friend Const HTLEFT As Integer = 10
    Friend Const HTRIGHT As Integer = 11
    Friend Const HTTOP As Integer = 12
    Friend Const HTTOPLEFT As Integer = 13
    Friend Const HTTOPRIGHT As Integer = 14
    Friend Const HTBOTTOM As Integer = 15
    Friend Const HTBOTTOMLEFT As Integer = 16
    Friend Const HTBOTTOMRIGHT As Integer = 17

    Friend Const EM_SETCUEBANNER As Integer = &H1501
    Friend Const CB_SETCUEBANNER As Integer = &H1703
    Friend Const CB_SHOWDROPDOWN As Integer = &H14F

    Friend Const WM_LBUTTONDBLCLK As Integer = &H203
    Friend Const WM_RBUTTONDOWN As Integer = &H204
    Friend Const WM_MBUTTONDOWN As Integer = &H207
    Friend Const WM_MOUSEWHEEL As Integer = &H20A
    Friend Const WM_NCRBUTTONDOWN As Integer = &HA4
    Friend Const WM_MOUSEACTIVATE As Integer = &H21
    Friend Const MA_NOACTIVATE As Integer = 3

    Friend Const WS_EX_TOOLWINDOW As Integer = &H80
    Friend Const WS_EX_NOACTIVATE As Integer = &H8000000

    Friend Const DWMWCP_ROUNDSMALL As Integer = 3

    Friend Const CS_DROPSHADOW As Integer = &H20000
    Friend Const WS_MINIMIZEBOX As Integer = &H20000
    Friend Const WS_SYSMENU As Integer = &H80000

    Friend Const DWMWA_WINDOW_CORNER_PREFERENCE As Integer = 33
    Friend Const DWMWCP_ROUND As Integer = 2

    <DllImport("user32.dll")>
    Friend Shared Function ReleaseCapture() As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    <DllImport("user32.dll", EntryPoint:="SendMessageW")>
    Friend Shared Function SendMessage(hWnd As IntPtr, msg As Integer, wParam As IntPtr, lParam As IntPtr) As IntPtr
    End Function

    <DllImport("user32.dll", EntryPoint:="SendMessageW", CharSet:=CharSet.Unicode)>
    Friend Shared Function SendMessage(hWnd As IntPtr, msg As Integer, wParam As IntPtr,
                                       <MarshalAs(UnmanagedType.LPWStr)> lParam As String) As IntPtr
    End Function

    ''' <summary>Windows 11 rounded window corners. Fails harmlessly (returns an error code) on Windows 10.</summary>
    <DllImport("dwmapi.dll")>
    Friend Shared Function DwmSetWindowAttribute(hwnd As IntPtr, attribute As Integer, ByRef value As Integer, size As Integer) As Integer
    End Function

End Class
