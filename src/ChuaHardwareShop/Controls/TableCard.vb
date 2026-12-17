Option Strict On
Option Explicit On

Imports System.ComponentModel

''' <summary>
''' Card with a title and a read-only, section 7 styled DataGridView (recent activity, open POs ...).
''' Shows skeleton rows while loading and an empty state when there is no data.
''' </summary>
Public Class TableCard
    Inherits ShadowPanel

    Private ReadOnly _header As New CardHeader()
    Private ReadOnly _grid As New DataGridView With {
        .Dock = DockStyle.Fill, .ReadOnly = True, .AllowUserToDeleteRows = False,
        .AllowUserToOrderColumns = False, .TabStop = False
    }
    Private ReadOnly _empty As New EmptyState With {.Dock = DockStyle.Fill, .Visible = False, .Icon = Icons.Empty}
    Private ReadOnly _skeleton As New SkeletonRows With {.Dock = DockStyle.Fill, .Visible = False}
    Private _badgeColumn As String
    Private _badgeHooked As Boolean
    Private _isLoading As Boolean
    Private ReadOnly _body As New Panel With {.Dock = DockStyle.Fill, .BackColor = Theme.Card, .Padding = New Padding(0, 6, 0, 0)}
    Private _alternate As Control
    Private _showAlternate As Boolean

    ''' <summary>Raised when <see cref="IsLoading"/> changes (an alternate view shows its own skeleton).</summary>
    Public Event IsLoadingChanged As EventHandler

    Public Sub New()
        Dim body = _body
        body.Controls.Add(_grid)
        body.Controls.Add(_empty)
        body.Controls.Add(_skeleton)
        Controls.Add(body)
        Controls.Add(_header)
        UiHelpers.StyleGrid(_grid)
        AddHandler _grid.DataBindingComplete, Sub(s, e) _grid.ClearSelection()
        AddHandler _grid.CellDoubleClick,
            Sub(s, e)
                If PreviewOnDoubleClick AndAlso e.RowIndex >= 0 Then ShowPreview(e.RowIndex)
            End Sub
        AddHandler _grid.KeyDown,
            Sub(s, e)
                If PreviewOnDoubleClick AndAlso e.KeyCode = Keys.Enter AndAlso e.Modifiers = Keys.None AndAlso _grid.CurrentRow IsNot Nothing Then
                    e.Handled = True
                    ShowPreview(_grid.CurrentRow.Index)
                End If
            End Sub
        EmptyMessage = "No records yet."
    End Sub

#Region "Preview"

    ''' <summary>How rows look in the floating preview (title column, extra fields, actions ...).</summary>
    <Browsable(False), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)>
    Public ReadOnly Property Preview As New PreviewOptions()

    ''' <summary>
    ''' When True (default) a double-click or Enter on a row opens <see cref="RecordPreview"/>. Turn it off for
    ''' grids that edit in place or open their own detail window.
    ''' </summary>
    <Category("Behavior"), DefaultValue(True)>
    Public Property PreviewOnDoubleClick As Boolean = True

    ''' <summary>Opens the floating preview of row <paramref name="rowIndex"/> (the current row when -1).</summary>
    Public Sub ShowPreview(Optional rowIndex As Integer = -1)
        If rowIndex < 0 AndAlso _grid.CurrentRow IsNot Nothing Then rowIndex = _grid.CurrentRow.Index
        If rowIndex < 0 OrElse rowIndex >= _grid.Rows.Count OrElse _isLoading Then Return
        If String.IsNullOrEmpty(Preview.BadgeColumn) Then Preview.BadgeColumn = _badgeColumn
        If Preview.BadgeKindOf Is Nothing Then Preview.BadgeKindOf = _badgeKinds
        RecordPreview.ShowFor(_grid, rowIndex, Preview, Title)
    End Sub

    ''' <summary>Opens the preview of the row bound to <paramref name="item"/> (e.g. the product picked in the gallery).</summary>
    Public Sub ShowPreviewOf(item As Object)
        If item Is Nothing Then Return
        For Each row As DataGridViewRow In _grid.Rows
            If row.DataBoundItem Is item Then
                ShowPreview(row.Index)
                Return
            End If
        Next
    End Sub

#End Region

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
    Public ReadOnly Property Grid As DataGridView
        Get
            Return _grid
        End Get
    End Property

    <Browsable(False)>
    Public ReadOnly Property Header As CardHeader
        Get
            Return _header
        End Get
    End Property

    <Category("Appearance")>
    Public Property EmptyMessage As String
        Get
            Return _empty.Message
        End Get
        Set(value As String)
            _empty.Message = value
        End Set
    End Property

    ''' <summary>Name of the column painted as status badges ("Status").</summary>
    <Category("Behavior"), DefaultValue(CStr(Nothing))>
    Public Property BadgeColumn As String
        Get
            Return _badgeColumn
        End Get
        Set(value As String)
            _badgeColumn = value
            If Not _badgeHooked AndAlso Not String.IsNullOrEmpty(value) Then
                _badgeHooked = True
                UiHelpers.UseBadgeColumn(_grid, value, Function(text) If(_badgeKinds Is Nothing, StatusBadge.KindFromStatus(text), _badgeKinds(text)))
            End If
            _grid.Invalidate()
        End Set
    End Property

    Private _badgeKinds As Func(Of String, BadgeKind)

    ''' <summary>
    ''' Picks the tint of each badge in <see cref="BadgeColumn"/>. Nothing = <see cref="StatusBadge.KindFromStatus"/>.
    ''' Procurement uses <see cref="ProcurementStatus.BadgeKindFor"/> (Approved = Info).
    ''' </summary>
    <Browsable(False), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)>
    Public Property BadgeKindResolver As Func(Of String, BadgeKind)
        Get
            Return _badgeKinds
        End Get
        Set(value As Func(Of String, BadgeKind))
            _badgeKinds = value
            _grid.Invalidate()
        End Set
    End Property

    <Browsable(False), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)>
    Public Property IsLoading As Boolean
        Get
            Return _isLoading
        End Get
        Set(value As Boolean)
            Dim changed = _isLoading <> value
            _isLoading = value
            UpdateView()
            If changed Then RaiseEvent IsLoadingChanged(Me, EventArgs.Empty)
        End Set
    End Property

    ''' <summary>
    ''' Another view of the same data (the Products gallery), shown instead of the grid while
    ''' <see cref="ShowAlternate"/> is True. It handles its own loading and empty states.
    ''' </summary>
    <Browsable(False), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)>
    Public Property AlternateView As Control
        Get
            Return _alternate
        End Get
        Set(value As Control)
            If _alternate IsNot Nothing Then _body.Controls.Remove(_alternate)
            _alternate = value
            If value IsNot Nothing Then
                value.Dock = DockStyle.Fill
                _body.Controls.Add(value)
            End If
            UpdateView()
        End Set
    End Property

    <Browsable(False), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)>
    Public Property ShowAlternate As Boolean
        Get
            Return _showAlternate
        End Get
        Set(value As Boolean)
            _showAlternate = value
            UpdateView()
        End Set
    End Property

#End Region

    ''' <summary>Shows <paramref name="table"/>. Nothing or no rows shows the empty state.</summary>
    Public Sub SetData(table As DataTable)
        _rowCount = If(table Is Nothing, 0, table.Rows.Count)
        _grid.DataSource = table
        UpdateView()
    End Sub

    ''' <summary>
    ''' Shows a list of objects (List(Of Product) ...). Set <c>Grid.AutoGenerateColumns = False</c> and add
    ''' columns with <see cref="UiHelpers.AddColumn"/> first. Nothing or an empty list shows the empty state.
    ''' </summary>
    Public Sub SetList(items As IList)
        _rowCount = If(items Is Nothing, 0, items.Count)
        _grid.DataSource = items
        UpdateView()
    End Sub

    Private _rowCount As Integer

    Private Sub UpdateView()
        If _alternate IsNot Nothing Then
            _alternate.Visible = _showAlternate
            If _showAlternate Then
                _skeleton.Visible = False
                _empty.Visible = False
                _grid.Visible = False
                _alternate.BringToFront()
                Return
            End If
        End If
        Dim hasRows = _rowCount > 0
        _skeleton.Visible = _isLoading
        _empty.Visible = Not _isLoading AndAlso Not hasRows
        _grid.Visible = Not _isLoading AndAlso hasRows
        If _isLoading Then _skeleton.BringToFront()
    End Sub

    Public Overrides Sub ApplyTheme(p As ModulePalette)
        MyBase.ApplyTheme(p)
        UiHelpers.StyleGrid(_grid, p.Module)
    End Sub

    ''' <summary>Skeleton look of a grid: a header bar and a few row bars.</summary>
    Private NotInheritable Class SkeletonRows
        Inherits Control

        Private ReadOnly _timer As New Timer With {.Interval = 40}

        Public Sub New()
            SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or
                     ControlStyles.ResizeRedraw Or ControlStyles.UserPaint, True)
            BackColor = Theme.Card
            AddHandler _timer.Tick, Sub(s, e) Invalidate()
        End Sub

        Protected Overrides Sub OnVisibleChanged(e As EventArgs)
            MyBase.OnVisibleChanged(e)
            _timer.Enabled = Visible
        End Sub

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g = e.Graphics
            g.Clear(BackColor)
            SkeletonBlock.PaintSkeleton(g, New Rectangle(0, 4, Width - 1, 30), 8)
            Dim y = 48
            Dim widths = {0.9, 0.75, 0.82, 0.6, 0.7}
            Dim i = 0
            While y + 14 < Height AndAlso i < 8
                SkeletonBlock.PaintSkeleton(g, New Rectangle(10, y, CInt((Width - 20) * widths(i Mod widths.Length)), 12), 6)
                y += 32
                i += 1
            End While
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then
                _timer.Stop()
                _timer.Dispose()
            End If
            MyBase.Dispose(disposing)
        End Sub
    End Class

End Class
