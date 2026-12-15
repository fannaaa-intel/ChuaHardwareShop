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

    Private ReadOnly _root As New TableLayoutPanel With {.Dock = DockStyle.Fill, .ColumnCount = 1, .RowCount = 3, .BackColor = Color.Transparent}
    Private ReadOnly _toolbar As New TableLayoutPanel With {.Dock = DockStyle.Fill, .ColumnCount = 2, .RowCount = 1, .BackColor = Color.Transparent, .Margin = New Padding(4, 0, 4, 6)}
    Private ReadOnly _searchTimer As New Timer With {.Interval = 300}
    Private _loadVersion As Integer

    Protected ReadOnly Property Filters As New FlowLayoutPanel With {
        .Dock = DockStyle.Fill, .WrapContents = False, .BackColor = Color.Transparent, .Margin = Padding.Empty, .Padding = Padding.Empty
    }
    Protected ReadOnly Property Actions As New FlowLayoutPanel With {
        .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .WrapContents = False, .Anchor = AnchorStyles.Right Or AnchorStyles.Top,
        .BackColor = Color.Transparent, .Margin = Padding.Empty, .Padding = Padding.Empty, .FlowDirection = FlowDirection.LeftToRight
    }

    ''' <summary>The grid card that fills the page.</summary>
    Protected ReadOnly Property Card As New TableCard With {.Dock = DockStyle.Fill}

    ''' <summary>Optional row between the toolbar and the card (summary strip); hidden until something is added.</summary>
    Protected ReadOnly Property InfoRow As New Panel With {.Dock = DockStyle.Fill, .BackColor = Color.Transparent, .Visible = False, .Margin = Padding.Empty}

    Public Sub New()
        SuspendLayout()
        _root.Padding = New Padding(20, 18, 20, 14)
        _root.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        _root.RowStyles.Add(New RowStyle(SizeType.Absolute, 58))
        _root.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        _root.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        _toolbar.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        _toolbar.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        _toolbar.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        _toolbar.Controls.Add(Filters, 0, 0)
        _toolbar.Controls.Add(Actions, 1, 0)
        _root.Controls.Add(_toolbar, 0, 0)
        _root.Controls.Add(InfoRow, 0, 1)
        _root.Controls.Add(Card, 0, 2)
        UiHelpers.EnableDoubleBuffer(_root)
        UiHelpers.EnableDoubleBuffer(_toolbar)
        Controls.Add(_root)
        AutoScroll = True
        ModernScroll.Attach(Me)
        AutoScrollMinSize = New Size(960, 480)

        Card.Grid.AutoGenerateColumns = False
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

    Protected Overrides Sub OnLoad(e As EventArgs)
        MyBase.OnLoad(e)
        If Not DesignMode Then
            OnSelectionChanged()
            ReloadData()
        End If
    End Sub

#Region "Toolbar builders"

    ''' <summary>A search box in the toolbar; typing reloads after a short pause.</summary>
    Protected Function AddSearch(placeholder As String, Optional width As Integer = 300) As ModernTextBox
        Dim box As New ModernTextBox With {.Icon = Icons.Search, .PlaceholderText = placeholder, .Width = width, .Margin = New Padding(0, 0, 8, 0), .MaxLength = 100}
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
        Dim combo As New ModernComboBox With {.Width = width}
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
    Protected Async Sub ReloadData(Optional quiet As Boolean = False)
        Dim query As Func(Of Action)
        Try
            query = BeginLoad()
        Catch ex As Exception
            UiHelpers.ShowFailure("The list could not be loaded.", ex)
            Return
        End Try
        If query Is Nothing Then Return

        _loadVersion += 1
        Dim version = _loadVersion
        If Not quiet Then Card.IsLoading = True
        Try
            Dim bind = Await Task.Run(query)
            If IsDisposed OrElse version <> _loadVersion Then Return
            Card.IsLoading = False
            If bind IsNot Nothing Then bind()
            OnSelectionChanged()
        Catch ex As Exception
            If IsDisposed OrElse version <> _loadVersion Then Return
            Card.IsLoading = False
            Card.SetList(Nothing)
            UiHelpers.ShowFailure("The list could not be loaded.", ex)
        End Try
    End Sub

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

    ''' <summary>Double-click or Enter on a row (usually: edit it).</summary>
    Protected Overridable Sub OnRowActivated()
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
