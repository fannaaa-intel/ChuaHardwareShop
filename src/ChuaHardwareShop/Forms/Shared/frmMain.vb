Option Strict On
Option Explicit On

''' <summary>
''' The app shell: sidebar (modules the role may open, and the current module's pages), header
''' (page title, breadcrumb, user menu, window buttons) and the content area where pages load.
''' Switching module calls <see cref="Theme.Apply(AppModule, Control)"/>, which recolors everything.
''' </summary>
Public Class frmMain
    Inherits BorderlessWindow
    Implements IThemeable

    Private ReadOnly _auth As New AuthService()
    Private ReadOnly _sidebar As New Sidebar()
    Private ReadOnly _header As New Panel With {.Dock = DockStyle.Top, .Height = 64}
    Private ReadOnly _headerRight As New FlowLayoutPanel With {
        .Dock = DockStyle.Right, .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink,
        .WrapContents = False, .Padding = New Padding(0, 10, 8, 0), .BackColor = Color.Transparent
    }
    Private ReadOnly _content As New Panel With {.Dock = DockStyle.Fill}
    Private ReadOnly _userChip As New UserChip()
    Private ReadOnly _bell As New ApprovalBell With {.Visible = False}
    Private ReadOnly _bellTimer As New Timer With {.Interval = 60000}
    Private Const LiveIntervalSeconds As Integer = 30
    Private ReadOnly _live As New LiveRefreshIndicator With {.IntervalSeconds = LiveIntervalSeconds}
    Private ReadOnly _liveTimer As New Timer With {.Interval = 1000}
    Private _liveElapsed As Integer
    Private _liveBusy As Boolean
    Private ReadOnly _dashboards As New DashboardService()
    Private _bellVersion As Integer
    Private ReadOnly _userMenu As New ContextMenuStrip With {.ShowImageMargin = False, .Font = Theme.FontBody}
    Private ReadOnly _btnLogout As New IconButton With {.Glyph = Icons.SignOut, .ToolTipText = "Log out", .Size = New Size(40, 40)}
    Private ReadOnly _btnMin As New IconButton With {.Glyph = Icons.WindowMinimize, .GlyphSize = 9.0F, .Size = New Size(44, 40), .ToolTipText = "Minimize"}
    Private ReadOnly _btnMax As New IconButton With {.Glyph = Icons.WindowMaximize, .GlyphSize = 9.0F, .Size = New Size(44, 40), .ToolTipText = "Maximize"}
    Private ReadOnly _btnClose As New IconButton With {.Glyph = Icons.WindowClose, .GlyphSize = 9.0F, .Size = New Size(44, 40),
                                                        .ButtonStyle = IconButtonStyle.WindowClose, .ToolTipText = "Close"}

    Private _currentModule As AppModule
    Private _pageTitle As String = ""
    Private _breadcrumb As String = ""
    Private _closeConfirmed As Boolean

    ''' <summary>True when the window closed because the user logged out (show the login again).</summary>
    Public Property LoggedOut As Boolean

    ''' <summary>When True the change-password dialog opens as soon as the shell is shown.</summary>
    Public Property PromptPasswordChange As Boolean

    Public Sub New(Optional promptPasswordChange As Boolean = False)
        If Not Session.IsLoggedIn Then Throw New InvalidOperationException("Sign in before opening the main window.")
        Me.PromptPasswordChange = promptPasswordChange
        Text = UiHelpers.AppTitle
        MinimumSize = New Size(1100, 660)
        Size = New Size(1366, 768)
        WindowState = FormWindowState.Maximized
        BuildLayout()
    End Sub

#Region "Layout"

    Private Sub BuildLayout()
        ' Docking: the first control added docks last, so content (Fill) first, then header, then sidebar.
        Controls.Add(_content)
        Controls.Add(_header)
        Controls.Add(_sidebar)

        _userMenu.Items.Add("Change password", Nothing, Sub(s, e) ShowChangePassword(False))
        _userMenu.Items.Add(New ToolStripSeparator())
        _userMenu.Items.Add("Log out", Nothing, Sub(s, e) DoLogout())
        _userChip.Menu = _userMenu
        _userChip.Margin = New Padding(0, -2, 4, 0)

        Dim separator As New Panel With {.Size = New Size(1, 24), .Margin = New Padding(8, 8, 8, 0)}
        separator.Tag = "divider"
        _btnLogout.Margin = New Padding(0)
        _btnMin.Margin = New Padding(0)
        _btnMax.Margin = New Padding(0)
        _btnClose.Margin = New Padding(0)
        _bell.Margin = New Padding(0, -2, 2, 0)
        _headerRight.Controls.AddRange(New Control() {_live, _bell, _userChip, _btnLogout, separator, _btnMin, _btnMax, _btnClose})
        _header.Controls.Add(_headerRight)
        UiHelpers.EnableDoubleBuffer(_header)
        UiHelpers.EnableDoubleBuffer(_content)

        AddHandler _header.Paint, AddressOf Header_Paint
        AddHandler _btnLogout.Click, Sub(s, e) DoLogout()
        AddHandler _btnMin.Click, Sub(s, e) WindowState = FormWindowState.Minimized
        AddHandler _btnMax.Click, Sub(s, e) ToggleMaximize()
        AddHandler _btnClose.Click, Sub(s, e) Close()
        AddHandler _sidebar.ModuleClicked, Sub(s, m) SwitchModule(m)
        AddHandler _sidebar.PageClicked, Sub(s, key) NavigateTo(key)
        AddHandler _bell.Click, Sub(s, e) NavigateTo("admin.approvals")
        AddHandler _bellTimer.Tick, Sub(s, e) RefreshApprovalBell()
        AddHandler _liveTimer.Tick, AddressOf LiveTimer_Tick
        MakeDraggable(_header)
    End Sub

    Protected Overrides Sub OnLoad(e As EventArgs)
        MyBase.OnLoad(e)
        _sidebar.SetModules(Session.AllowedModules())
        _userChip.SetUser(Session.CurrentUser)
        If Session.IsAdmin Then
            _bell.Visible = True
            AddHandler ApprovalNotifier.Changed, AddressOf ApprovalNotifier_Changed
            _bellTimer.Start()
        End If
        SwitchModule(Session.DefaultModule())
        _liveTimer.Start()
    End Sub

    ' ---- Auto-refresh of the open page ----

    ''' <summary>False while a dialog (editor, preview, message) is open or the window is minimized.</summary>
    Private Function CanRefreshNow() As Boolean
        If WindowState = FormWindowState.Minimized OrElse Not Visible Then Return False
        For Each f As Form In Application.OpenForms
            If f IsNot Me AndAlso f.Visible AndAlso f.Modal Then Return False
        Next
        Return True
    End Function

    ''' <summary>Once a second: fills the indicator's ring and reloads the page every <see cref="LiveIntervalSeconds"/>.</summary>
    Private Sub LiveTimer_Tick(sender As Object, e As EventArgs)
        If _liveBusy Then Return
        Dim page = TryCast(CurrentPage, PageBase)
        If page Is Nothing OrElse Not page.SupportsLiveRefresh Then
            _live.SetPaused(True, "This page has nothing to refresh")
            Return
        End If
        If Not CanRefreshNow() Then
            _live.SetPaused(True, "Auto-refresh waits while a window is open")
            Return
        End If
        _live.SetPaused(False)
        _liveElapsed += 1
        _live.SetProgress(_liveElapsed / CDbl(LiveIntervalSeconds))
        If _liveElapsed >= LiveIntervalSeconds Then RunLiveRefresh(page)
    End Sub

    Private Async Sub RunLiveRefresh(page As PageBase)
        _liveBusy = True
        _liveElapsed = 0
        _live.BeginRefresh()
        Dim ok = True
        Try
            Dim work = page.RefreshLiveAsync()
            If work IsNot Nothing Then Await work
        Catch ex As Exception
            ok = False
            Trace.TraceWarning("Auto-refresh of " & page.PageKey & " failed: " & ex.Message)
        End Try
        _liveBusy = False
        If IsDisposed Then Return
        _live.EndRefresh(ok)
        If ok Then RefreshApprovalBell()
    End Sub

    ' ---- Approval bell (Admin only) ----

    ''' <summary>May arrive on a worker thread (services raise it after committing): hop to the UI thread.</summary>
    Private Sub ApprovalNotifier_Changed(sender As Object, e As EventArgs)
        If IsDisposed OrElse Not IsHandleCreated Then Return
        Try
            BeginInvoke(New Action(AddressOf RefreshApprovalBell))
        Catch ex As InvalidOperationException
            ' The window is closing.
        End Try
    End Sub

    ''' <summary>Reloads the pending-approvals count in the background; a failure keeps the last count.</summary>
    Public Async Sub RefreshApprovalBell()
        If Not _bell.Visible OrElse Not Session.IsAdmin Then Return
        _bellVersion += 1
        Dim version = _bellVersion
        Try
            Dim counts = Await Task.Run(Function() _dashboards.GetPendingApprovalCountsAsync())
            If IsDisposed OrElse version <> _bellVersion Then Return
            _bell.SetCounts(counts)
        Catch ex As Exception
            Trace.TraceWarning("Approval bell refresh failed: " & ex.Message)
        End Try
    End Sub

    Protected Overrides Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        If PromptPasswordChange Then
            PromptPasswordChange = False
            BeginInvoke(New Action(Sub() ShowChangePassword(True)))
        End If
    End Sub

    Protected Overrides Sub OnResize(e As EventArgs)
        MyBase.OnResize(e)
        _btnMax.Glyph = If(WindowState = FormWindowState.Maximized, Icons.WindowRestore, Icons.WindowMaximize)
        _btnMax.ToolTipText = If(WindowState = FormWindowState.Maximized, "Restore", "Maximize")
    End Sub

    Private Sub Header_Paint(sender As Object, e As PaintEventArgs)
        Dim g = e.Graphics
        Dim p = Theme.Current
        Dim textW = Math.Max(0, _headerRight.Left - 24 - 16)
        Dim flags = TextFormatFlags.Left Or TextFormatFlags.SingleLine Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix Or TextFormatFlags.NoPadding
        TextRenderer.DrawText(g, _pageTitle, Theme.FontSubheader, New Rectangle(24, 10, textW, 26), Theme.Ink, flags)
        TextRenderer.DrawText(g, _breadcrumb, Theme.FontCaption, New Rectangle(24, 38, textW, 16), Theme.Muted, flags)
        Using pen As New Pen(p.Divider)
            g.DrawLine(pen, 0, _header.Height - 1, _header.Width, _header.Height - 1)
        End Using
    End Sub

    Public Sub ApplyTheme(p As ModulePalette) Implements IThemeable.ApplyTheme
        BackColor = p.Background
        _header.BackColor = p.Surface
        _content.BackColor = p.Background
        _userMenu.BackColor = Theme.Card
        For Each c As Control In _headerRight.Controls
            If TypeOf c Is Panel AndAlso Equals(c.Tag, "divider") Then c.BackColor = p.Divider
        Next
        _header.Invalidate(True)
    End Sub

#End Region

#Region "Navigation"

    ''' <summary>The module the shell shows now.</summary>
    Public ReadOnly Property CurrentModule As AppModule
        Get
            Return _currentModule
        End Get
    End Property

    ''' <summary>The page in the content area (Nothing before the first one loads).</summary>
    Public ReadOnly Property CurrentPage As Control
        Get
            Return If(_content.Controls.Count > 0, _content.Controls(0), Nothing)
        End Get
    End Property

    ''' <summary>Opens module <paramref name="m"/> (recolors the shell) and shows its dashboard.</summary>
    Public Sub SwitchModule(m As AppModule)
        If Not Session.HasAccess(m) Then Return
        ShowModule(m)
        NavigateTo(PageCatalog.DashboardKey(m))
    End Sub

    Private Sub ShowModule(m As AppModule)
        _currentModule = m
        _sidebar.ActiveModule = m
        _sidebar.SetPages(PageCatalog.PagesFor(m, Session.Role).Select(Function(pi) pi.ToSidebarItem()))
        Theme.Apply(m, Me)
    End Sub

    ''' <summary>Opens the page with <paramref name="key"/>. False when it does not exist or the role may not open it.</summary>
    Public Function NavigateTo(key As String) As Boolean
        Dim info = PageCatalog.Find(key)
        If info Is Nothing OrElse Not Session.IsLoggedIn OrElse Not info.IsAllowedFor(Session.Role) Then Return False
        If info.Module <> _currentModule OrElse _sidebar.ActivePageKey.Length = 0 Then ShowModule(info.Module)

        Dim page As PageBase
        Try
            page = info.Factory.Invoke()
        Catch ex As Exception
            UiHelpers.ShowError("The page """ & info.Title & """ could not be opened.", ex)
            Return False
        End Try
        page.PageTitle = info.Title
        page.PageModule = info.Module
        page.PageKey = info.Key
        page.ReadOnlyMode = Session.IsReadOnly(info.Module)
        LoadPage(page)
        _liveElapsed = 0
        _live.MarkFresh()
        _sidebar.ActivePageKey = info.Key
        RefreshApprovalBell()
        Return True
    End Function

    ''' <summary>Shows <paramref name="page"/> in the content area; the previous page is disposed.</summary>
    Public Sub LoadPage(page As UserControl)
        If page Is Nothing Then Throw New ArgumentNullException(NameOf(page))
        _content.SuspendLayout()
        Try
            Dim old = _content.Controls.Cast(Of Control)().ToArray()
            _content.Controls.Clear()
            For Each c In old
                c.Dispose()
            Next
            page.Dock = DockStyle.Fill
            _content.Controls.Add(page)
            Theme.ApplyTo(page)
        Finally
            _content.ResumeLayout(True)
        End Try

        Dim pb = TryCast(page, PageBase)
        If pb IsNot Nothing Then
            _pageTitle = pb.PageTitle
            _breadcrumb = ModuleDisplayName(pb.PageModule) & " / " & pb.PageTitle & If(pb.ReadOnlyMode, "  ·  read-only", "")
        Else
            _pageTitle = page.Text
            _breadcrumb = ModuleDisplayName(_currentModule)
        End If
        _header.Invalidate()
    End Sub

#End Region

#Region "User menu, logout and closing"

    Private Sub ShowChangePassword(required As Boolean)
        Dim message As String = Nothing
        Using dlg As New frmChangePassword(required, _auth)
            If dlg.ShowDialog(Me) = DialogResult.OK Then message = dlg.SuccessMessage
        End Using
        If Not String.IsNullOrEmpty(message) Then UiHelpers.ShowSuccess(message)
    End Sub

    Private Sub DoLogout()
        If Not UiHelpers.Confirm("Log out of " & UiHelpers.AppTitle & "?") Then Return
        SignOut(Nothing)
    End Sub

    ''' <summary>
    ''' Signs out without asking and returns to the login screen (after a database restore, whose users may differ).
    ''' <paramref name="reason"/> goes in the audit row.
    ''' </summary>
    Public Sub SignOut(reason As String)
        Try
            _auth.Logout(reason)
        Catch ex As Exception
            Trace.TraceError("Logout: " & ex.ToString())
            Session.Clear()
        End Try
        LoggedOut = True
        _closeConfirmed = True
        Close()
    End Sub

    Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
        If Not _closeConfirmed AndAlso e.CloseReason = CloseReason.UserClosing Then
            If Not UiHelpers.Confirm("Close " & UiHelpers.AppTitle & "? You will be signed out.") Then
                e.Cancel = True
                Return
            End If
            _closeConfirmed = True
        End If
        If Session.IsLoggedIn Then
            Try
                _auth.Logout("app closed")
            Catch ex As Exception
                Trace.TraceError("Logout on close: " & ex.ToString())
                Session.Clear()
            End Try
        End If
        MyBase.OnFormClosing(e)
    End Sub

#End Region

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then
            RemoveHandler ApprovalNotifier.Changed, AddressOf ApprovalNotifier_Changed
            _bellTimer.Stop()
            _bellTimer.Dispose()
            _liveTimer.Stop()
            _liveTimer.Dispose()
            _userMenu.Dispose()
        End If
        MyBase.Dispose(disposing)
    End Sub

End Class
