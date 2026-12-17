Option Strict On
Option Explicit On

''' <summary>
''' Base of the list pages (Products, Categories, Stock adjustment, ...): a toolbar row (search and filters
''' on the left, buttons on the right) above a <see cref="TableCard"/> that fills the page.
'''
''' Loading is asynchronous: <see cref="BeginLoad"/> runs on the UI thread, reads the filters and returns
''' the query; the query runs on a worker thread and returns the step that binds the result on the UI thread.
''' Skeleton rows show while it runs, and an older load never overwrites a newer one.
''' </summary>
Public Class ListPageBase
    Inherits PageBase

    ''' <summary>Toolbar, info row and card, docked top to bottom (a table layout would size the toolbar from its wrapped preferred height).</summary>
    Private ReadOnly _root As New Panel With {.Dock = DockStyle.Fill, .BackColor = Color.Transparent}
    Private ReadOnly _toolbarGap As New Panel With {.Dock = DockStyle.Top, .Height = 6, .BackColor = Color.Transparent}
    Private ReadOnly _toolbar As New TableLayoutPanel With {.Dock = DockStyle.Top, .Height = 52,
                                                            .ColumnCount = 2, .RowCount = 1, .BackColor = Color.Transparent, .Margin = New Padding(4, 0, 4, 6)}
    Private Const ToolbarLineHeight As Integer = 52
    Private ReadOnly _searchTimer As New Timer With {.Interval = 300}
    Private _loadVersion As Integer

    ''' <summary>Search and filters; they wrap onto a second line when the window is too narrow for them and the buttons.</summary>
    Protected ReadOnly Property Filters As New FlowLayoutPanel With {
        .Dock = DockStyle.Fill, .WrapContents = True,
        .BackColor = Color.Transparent, .Margin = Padding.Empty, .Padding = Padding.Empty
    }
    Protected ReadOnly Property Actions As New FlowLayoutPanel With {
        .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .WrapContents = False, .Anchor = AnchorStyles.Right Or AnchorStyles.Top,
        .BackColor = Color.Transparent, .Margin = Padding.Empty, .Padding = Padding.Empty, .FlowDirection = FlowDirection.LeftToRight
    }

    ''' <summary>The grid card that fills the page.</summary>
    Protected ReadOnly Property Card As New TableCard With {.Dock = DockStyle.Fill}

    ''' <summary>Optional row between the toolbar and the card (summary strip); hidden until something is added.</summary>
    Protected ReadOnly Property InfoRow As New Panel With {.Dock = DockStyle.Top, .BackColor = Color.Transparent, .Visible = False, .Margin = Padding.Empty}

    Public Sub New()
        SuspendLayout()
        _root.Padding = New Padding(23, 18, 23, 17)
        _toolbar.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        _toolbar.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        _toolbar.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        ' Measured after the filters moved (the Layout event comes before they do).
        AddHandler Filters.ControlAdded,
            Sub(s, e)
                AddHandler e.Control.LocationChanged, Sub(s2, e2) FitToolbar()
                AddHandler e.Control.VisibleChanged, Sub(s2, e2) FitToolbar()
            End Sub
        AddHandler Filters.SizeChanged, Sub(s, e) FitToolbar()
        ' And once more when the layout pass is over.
        AddHandler Filters.Layout,
            Sub(s, e)
                If Filters.IsHandleCreated AndAlso Not IsDisposed Then Filters.BeginInvoke(New Action(AddressOf FitToolbar))
            End Sub
        _toolbar.Controls.Add(Filters, 0, 0)
        _toolbar.Controls.Add(Actions, 1, 0)
        ' Docking: the first control added docks last, so the card (Fill) goes in first.
        _root.Controls.Add(Card)
        _root.Controls.Add(InfoRow)
        _root.Controls.Add(_toolbarGap)
        _root.Controls.Add(_toolbar)
        UiHelpers.EnableDoubleBuffer(_root)
        UiHelpers.EnableDoubleBuffer(_toolbar)
        Controls.Add(_root)
        AutoScroll = True
        ModernScroll.Attach(Me)
        AutoScrollMinSize = New Size(960, 480)

        Card.Grid.AutoGenerateColumns = False
        ' Double-click / Enter go through OnRowActivated (default: the floating preview).
        Card.PreviewOnDoubleClick = False
        AddHandler Card.Grid.SelectionChanged, Sub(s, e) OnSelectionChanged()
        AddHandler Card.Grid.CellDoubleClick,
            Sub(s, e)
                If e.RowIndex >= 0 Then OnRowActivated()
            End Sub
        AddHandler Card.Grid.KeyDown,
            Sub(s, e)
                If e.KeyCode = Keys.Enter AndAlso Card.Grid.CurrentRow IsNot Nothing Then
                    e.Handled = True
                    OnRowActivated()
                End If
            End Sub
        AddHandler _searchTimer.Tick,
            Sub(s, e)
                _searchTimer.Stop()
                ReloadData()
            End Sub
        ResumeLayout(False)
    End Sub

    Protected Overrides Sub OnVisibleChanged(e As EventArgs)
        MyBase.OnVisibleChanged(e)
        If Visible AndAlso IsHandleCreated Then BeginInvoke(New Action(AddressOf FitToolbar))
    End Sub

    Protected Overrides Sub OnLoad(e As EventArgs)
        MyBase.OnLoad(e)
        If Not DesignMode Then
            OnSelectionChanged()
            ReloadData()
        End If
    End Sub

#Region "Toolbar builders"

    ''' <summary>
    ''' The toolbar is as tall as the filters need: one line when they fit beside the buttons, more when they
    ''' wrap (instead of filters sliding under the buttons). Measured from where the filters were laid out.
    ''' </summary>
    Private Sub FitToolbar()
        ' Only once the toolbar is on screen: before that, hidden filters still report stale positions.
        If Not Filters.Visible OrElse IsDisposed Then Return
        Dim bottom = 0
        For Each c As Control In Filters.Controls
            If Not c.Visible Then Continue For
            bottom = Math.Max(bottom, c.Bottom + c.Margin.Bottom)
        Next
        Dim height = Math.Max(ToolbarLineHeight, bottom + 6)
        If _toolbar.Height <> height Then _toolbar.Height = height
    End Sub

    ''' <summary>A search box in the toolbar; typing reloads after a short pause.</summary>
    Protected Function AddSearch(placeholder As String, Optional width As Integer = 300) As ModernTextBox
        Dim box As New ModernTextBox With {.Icon = Icons.Search, .PlaceholderText = placeholder, .Width = width, .Margin = New Padding(0, 0, 8, 6), .MaxLength = 100}
        AddHandler box.TextChanged,
            Sub(s, e)
                _searchTimer.Stop()
                _searchTimer.Start()
            End Sub
        AddHandler box.KeyDown,
            Sub(s, e)
                If e.KeyCode = Keys.Enter Then
                    e.SuppressKeyPress = True
                    _searchTimer.Stop()
                    ReloadData()
                End If
            End Sub
        Filters.Controls.Add(box)
        Return box
    End Function

    ''' <summary>A drop-down filter in the toolbar; changing it reloads.</summary>
    Protected Function AddFilter(width As Integer, ParamArray items As Object()) As ModernComboBox
        Dim combo As New ModernComboBox With {.Width = width, .Margin = New Padding(0, 0, 8, 6)}
        combo.SetItems(items)
        AddHandler combo.SelectedIndexChanged,
            Sub(s, e)
                If _suppressReload = 0 Then ReloadData()
            End Sub
        Filters.Controls.Add(combo)
        Return combo
    End Function

    Private _suppressReload As Integer

    ''' <summary>Runs <paramref name="change"/> (e.g. refilling a filter) without the filters reloading the list.</summary>
    Protected Sub WithoutReload(change As Action)
        _suppressReload += 1
        Try
            change()
        Finally
            _suppressReload -= 1
        End Try
    End Sub

    ''' <summary>A toolbar button. Use <paramref name="accent"/> for the one primary action of the page.</summary>
    Protected Function AddButton(text As String, accent As Boolean, onClick As Action) As Button
        Dim btn As New Button With {.Text = text, .Height = 40, .Margin = New Padding(8, 5, 0, 0)}
        btn.Width = Math.Max(96, TextRenderer.MeasureText(text, Theme.FontBodySemibold).Width + 36)
        If accent Then UiHelpers.StyleAccentButton(btn) Else UiHelpers.StyleSecondaryButton(btn)
        AddHandler btn.Click, Sub(s, e) onClick()
        Actions.Controls.Add(btn)
        Return btn
    End Function

#End Region

#Region "Loading"

    ''' <summary>
    ''' UI thread: read the filters and return the query. The query runs on a worker thread and returns
    ''' the step that binds its result (back on the UI thread). Return Nothing to skip loading.
    ''' </summary>
    Protected Overridable Function BeginLoad() As Func(Of Action)
        Return Nothing
    End Function

    ''' <summary>Loads the page again (skeletons first unless <paramref name="quiet"/>).</summary>
    Protected Sub ReloadData(Optional quiet As Boolean = False)
        Dim unused = LoadAsync(quiet, live:=False)
    End Sub

    ''' <summary>True while an auto-refresh binds its result (e.g. keep a gallery's scroll position).</summary>
    Protected ReadOnly Property IsLiveRefreshing As Boolean

    Public Overrides ReadOnly Property SupportsLiveRefresh As Boolean
        Get
            Return True
        End Get
    End Property

    ''' <summary>Auto-refresh: a quiet reload that keeps the selected row and the scroll position.</summary>
    Public Overrides Function RefreshLiveAsync() As Task
        If Card.IsLoading OrElse Not Enabled Then Return Task.CompletedTask
        Return LoadAsync(quiet:=True, live:=True)
    End Function

    Private Async Function LoadAsync(quiet As Boolean, live As Boolean) As Task
        Dim query As Func(Of Action)
        Try
            query = BeginLoad()
        Catch ex As Exception
            If live Then Throw
            UiHelpers.ShowFailure("The list could not be loaded.", ex)
            Return
        End Try
        If query Is Nothing Then Return

        _loadVersion += 1
        Dim version = _loadVersion
        If Not quiet Then Card.IsLoading = True
        Dim view = If(live, GridView.Capture(Card.Grid, AddressOf RowKey), Nothing)
        Try
            Dim bind = Await Task.Run(query)
            If IsDisposed OrElse version <> _loadVersion Then Return
            Card.IsLoading = False
            _IsLiveRefreshing = live
            Try
                If bind IsNot Nothing Then bind()
                If view IsNot Nothing Then view.Restore(Card.Grid, AddressOf RowKey)
            Finally
                _IsLiveRefreshing = False
            End Try
            OnSelectionChanged()
        Catch ex As Exception
            If IsDisposed OrElse version <> _loadVersion Then Return
            ' An auto-refresh that fails keeps the rows on screen; the shell's indicator shows the problem.
            If live Then Throw
            Card.IsLoading = False
            Card.SetList(Nothing)
            UiHelpers.ShowFailure("The list could not be loaded.", ex)
        End Try
    End Function

    Private Shared ReadOnly KeyProperties As New Dictionary(Of Type, Reflection.PropertyInfo)

    ''' <summary>
    ''' Identifies a row's object across reloads (to keep it selected): by default its Id property
    ''' (ProductId, SaleId ...). Override when the rows have no such property.
    ''' </summary>
    Protected Overridable Function RowKey(item As Object) As String
        If item Is Nothing Then Return Nothing
        Dim drv = TryCast(item, DataRowView)
        If drv IsNot Nothing Then Return Convert.ToString(drv.Row.ItemArray.FirstOrDefault(), Globalization.CultureInfo.InvariantCulture)
        Dim t = item.GetType()
        Dim prop As Reflection.PropertyInfo = Nothing
        SyncLock KeyProperties
            If Not KeyProperties.TryGetValue(t, prop) Then
                Dim candidates = t.GetProperties(Reflection.BindingFlags.Public Or Reflection.BindingFlags.Instance).
                    Where(Function(p) p.GetIndexParameters().Length = 0 AndAlso p.CanRead AndAlso p.Name.EndsWith("Id", StringComparison.Ordinal)).ToList()
                prop = If(candidates.FirstOrDefault(Function(p) p.Name = "Id"),
                          If(candidates.FirstOrDefault(Function(p) String.Equals(p.Name, t.Name & "Id", StringComparison.OrdinalIgnoreCase)),
                             candidates.FirstOrDefault()))
                KeyProperties(t) = prop
            End If
        End SyncLock
        If prop Is Nothing Then Return Nothing
        Return Convert.ToString(prop.GetValue(item), Globalization.CultureInfo.InvariantCulture)
    End Function

    ''' <summary>Selected row and scroll position of a grid, kept over an auto-refresh.</summary>
    Private NotInheritable Class GridView
        Private _key As String
        Private _rowIndex As Integer = -1
        Private _firstRow As Integer = -1
        Private _hOffset As Integer

        Public Shared Function Capture(grid As DataGridView, keyOf As Func(Of Object, String)) As GridView
            Dim v As New GridView()
            Try
                If grid.SelectedRows.Count > 0 Then
                    v._rowIndex = grid.SelectedRows(0).Index
                    v._key = keyOf(grid.SelectedRows(0).DataBoundItem)
                End If
                v._firstRow = grid.FirstDisplayedScrollingRowIndex
                v._hOffset = grid.HorizontalScrollingOffset
            Catch ex As InvalidOperationException
            End Try
            Return v
        End Function

        Public Sub Restore(grid As DataGridView, keyOf As Func(Of Object, String))
            Try
                If grid.Rows.Count = 0 Then Return
                If grid.SelectedRows.Count = 0 AndAlso _rowIndex >= 0 Then
                    Dim match As DataGridViewRow = Nothing
                    If _key IsNot Nothing Then
                        match = grid.Rows.Cast(Of DataGridViewRow)().FirstOrDefault(Function(r) String.Equals(keyOf(r.DataBoundItem), _key, StringComparison.Ordinal))
                    End If
                    If match IsNot Nothing Then
                        Dim cell = match.Cells.Cast(Of DataGridViewCell)().FirstOrDefault(Function(c) c.Visible)
                        If cell IsNot Nothing Then grid.CurrentCell = cell
                        match.Selected = True
                    End If
                End If
                If _firstRow >= 0 Then grid.FirstDisplayedScrollingRowIndex = Math.Min(_firstRow, grid.Rows.Count - 1)
                If _hOffset > 0 Then grid.HorizontalScrollingOffset = _hOffset
            Catch ex As InvalidOperationException
                ' Rows hidden or the grid not shown: nothing to restore.
            Catch ex As ArgumentOutOfRangeException
            End Try
        End Sub
    End Class

    ''' <summary>
    ''' Runs a write on a worker thread with a wait cursor. Shows <paramref name="successMessage"/> (when given)
    ''' and reloads the list on success; shows the problem on failure. Returns True on success.
    ''' </summary>
    Protected Async Function RunWriteAsync(work As Action, failureText As String, Optional successMessage As Func(Of String) = Nothing) As Task(Of Boolean)
        UseWaitCursor = True
        Enabled = False
        Dim failure As Exception = Nothing
        Try
            Await Task.Run(work)
        Catch ex As Exception
            failure = ex
        End Try
        If IsDisposed Then Return False
        Enabled = True
        UseWaitCursor = False
        If failure IsNot Nothing Then
            UiHelpers.ShowFailure(failureText, failure)
            Return False
        End If
        If successMessage IsNot Nothing Then
            Dim msg = successMessage()
            If Not String.IsNullOrEmpty(msg) Then UiHelpers.ShowInfo(msg)
        End If
        ReloadData(quiet:=True)
        Return True
    End Function

#End Region

#Region "Selection"

    ''' <summary>The selected row's object, or Nothing.</summary>
    Protected Function SelectedItem(Of T As Class)() As T
        If Card.Grid.SelectedRows.Count = 0 Then Return Nothing
        Return TryCast(Card.Grid.SelectedRows(0).DataBoundItem, T)
    End Function

    ''' <summary>Selects (and scrolls to) the first row whose object matches; clears the selection when none does.</summary>
    Protected Sub SelectWhere(Of T As Class)(match As Func(Of T, Boolean))
        Dim grid = Card.Grid
        For Each row As DataGridViewRow In grid.Rows
            Dim item = TryCast(row.DataBoundItem, T)
            If item IsNot Nothing AndAlso match(item) Then
                row.Selected = True
                grid.CurrentCell = row.Cells.Cast(Of DataGridViewCell)().FirstOrDefault(Function(c) c.Visible)
                Return
            End If
        Next
        grid.ClearSelection()
    End Sub

    ''' <summary>Enable or disable buttons here; called whenever the selection or the data changes.</summary>
    Protected Overridable Sub OnSelectionChanged()
    End Sub

    ''' <summary>Double-click or Enter on a row. Default: the floating preview of the row.</summary>
    Protected Overridable Sub OnRowActivated()
        ShowPreview()
    End Sub

    ''' <summary>Opens the floating preview of the selected row (set its look and actions in <c>Card.Preview</c>).</summary>
    Protected Sub ShowPreview()
        If Card.Grid.SelectedRows.Count > 0 Then
            Card.ShowPreview(Card.Grid.SelectedRows(0).Index)
        ElseIf Card.Grid.CurrentRow IsNot Nothing Then
            Card.ShowPreview(Card.Grid.CurrentRow.Index)
        End If
    End Sub

#End Region

    ''' <summary>Paints a signed quantity column green (+) or red (-).</summary>
    Protected Sub ColorSignedColumn(columnName As String)
        AddHandler Card.Grid.CellFormatting,
            Sub(s, e)
                If e.RowIndex < 0 OrElse e.ColumnIndex < 0 Then Return
                If Not String.Equals(Card.Grid.Columns(e.ColumnIndex).Name, columnName, StringComparison.Ordinal) Then Return
                Dim text = Convert.ToString(e.Value, Globalization.CultureInfo.InvariantCulture)
                If String.IsNullOrEmpty(text) Then Return
                Dim color = If(text.StartsWith("-", StringComparison.Ordinal), Theme.FromHex("#B91C1C"), If(text.StartsWith("+", StringComparison.Ordinal), Theme.FromHex("#15803D"), Theme.Ink))
                e.CellStyle.ForeColor = color
                e.CellStyle.SelectionForeColor = color
                e.CellStyle.Font = Theme.FontBodySemibold
            End Sub
    End Sub

    ''' <summary>The window that owns this page (for dialogs).</summary>
    Protected ReadOnly Property OwnerWindow As IWin32Window
        Get
            Return FindForm()
        End Get
    End Property

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then
            _searchTimer.Stop()
            _searchTimer.Dispose()
        End If
        MyBase.Dispose(disposing)
    End Sub

End Class
