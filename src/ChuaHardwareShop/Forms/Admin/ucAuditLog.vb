Option Strict On
Option Explicit On

Imports System.Globalization

''' <summary>
''' Audit log viewer (Plan.md 8.1): every write action, newest first, filtered by date range, user, module and text,
''' 100 rows a page. Queries run on a worker thread (<see cref="ListPageBase"/>). Double-click a row to read its details.
''' </summary>
Public Class ucAuditLog
    Inherits ListPageBase

    Private Const PageSize As Integer = 100
    Private Shared ReadOnly AllUsers As New LookupItem(0, "All users")
    Private Shared ReadOnly SystemUser As New LookupItem(-1, "System (no user)")
    Private Shared ReadOnly Modules As String() = {"All modules", "Admin", "POS", "Inventory", "Procurement", "System"}

    Private ReadOnly _service As New AdminService()
    Private ReadOnly _from As DateTimePicker
    Private ReadOnly _to As DateTimePicker
    Private ReadOnly _user As ModernComboBox
    Private ReadOnly _module As ModernComboBox
    Private ReadOnly _search As ModernTextBox
    Private ReadOnly _btnPrev As New Button With {.Text = "‹ Prev", .Width = 84, .Height = 36, .Margin = New Padding(6, 0, 0, 0)}
    Private ReadOnly _btnNext As New Button With {.Text = "Next ›", .Width = 84, .Height = 36, .Margin = New Padding(6, 0, 0, 0)}
    Private _offset As Integer
    Private _total As Integer
    Private _rowsShown As Integer
    Private _lastFilterKey As String = ""
    Private _usersLoaded As Boolean
    Private _resetting As Boolean

    Public Sub New()
        _from = AddDate("From", DateTime.Today.AddDays(-29))
        _to = AddDate("to", DateTime.Today)
        _user = AddFilter(210, AllUsers, SystemUser)
        _user.Margin = New Padding(10, 0, 8, 0)
        _module = AddFilter(140, Modules)
        _search = AddSearch("Search action or details", 230)
        AddButton("Reset", False, AddressOf ResetFilters)

        Card.Title = "Audit log"
        Card.EmptyMessage = "No audit entries match these filters."
        Dim g = Card.Grid
        UiHelpers.AddColumn(g, "CreatedAt", "When", 155, "date")
        UiHelpers.AddColumn(g, "UserText", "User", 125)
        UiHelpers.AddColumn(g, "Module", "Module", 85)
        UiHelpers.AddColumn(g, "Action", "Action", 140)
        UiHelpers.AddColumn(g, "DetailsLine", "Details", 420)

        UiHelpers.StyleSecondaryButton(_btnPrev)
        UiHelpers.StyleSecondaryButton(_btnNext)
        _btnPrev.Height = 36
        _btnNext.Height = 36
        Card.Header.Actions.Controls.Add(_btnPrev)
        Card.Header.Actions.Controls.Add(_btnNext)
        _btnPrev.Enabled = False
        _btnNext.Enabled = False
        AddHandler _btnPrev.Click, Sub(s, e) GoToPage(-1)
        AddHandler _btnNext.Click, Sub(s, e) GoToPage(1)
    End Sub

    Private Function AddDate(caption As String, value As DateTime) As DateTimePicker
        Filters.Controls.Add(New Label With {.Text = caption, .AutoSize = True, .Font = Theme.FontLabelSemibold, .ForeColor = Theme.TextSecondary,
                                             .Margin = New Padding(2, 17, 6, 0), .UseMnemonic = False})
        Dim dtp As New DateTimePicker With {.Format = DateTimePickerFormat.Custom, .CustomFormat = "MMM d, yyyy", .Width = 128,
                                            .Font = Theme.FontInput, .Margin = New Padding(0, 12, 6, 0), .MaxDate = DateTime.Today.AddYears(1),
                                            .Value = value}
        AddHandler dtp.ValueChanged,
            Sub(s, e)
                If Not _resetting Then ReloadData()
            End Sub
        Filters.Controls.Add(dtp)
        Return dtp
    End Function

    Private Sub ResetFilters()
        _resetting = True
        Try
            WithoutReload(
                Sub()
                    _from.Value = DateTime.Today.AddDays(-29)
                    _to.Value = DateTime.Today
                    _user.SelectedIndex = 0
                    _module.SelectedIndex = 0
                End Sub)
        Finally
            _resetting = False
        End Try
        If _search.Text.Length > 0 Then
            _search.Text = ""      ' reloads after the search pause
        Else
            ReloadData()
        End If
    End Sub

    Private Sub GoToPage(direction As Integer)
        Dim target = _offset + direction * PageSize
        If target < 0 OrElse (direction > 0 AndAlso target >= _total) Then Return
        _offset = target
        ReloadData()
    End Sub

    Protected Overrides Function BeginLoad() As Func(Of Action)
        Dim fromDate = _from.Value.Date
        Dim toDate = _to.Value.Date
        If fromDate > toDate Then
            Dim t = fromDate
            fromDate = toDate
            toDate = t
        End If
        Dim user = TryCast(_user.SelectedItem, LookupItem)
        Dim filter As New AuditLogFilter With {
            .FromDate = fromDate, .ToDate = toDate,
            .UserId = If(user IsNot Nothing AndAlso user.Id > 0, user.Id, CType(Nothing, Integer?)),
            .SystemOnly = user IsNot Nothing AndAlso user.Id = SystemUser.Id,
            .Module = If(_module.SelectedIndex > 0, Modules(_module.SelectedIndex), Nothing),
            .Search = NullIfBlank(_search.Text)
        }
        ' A new filter starts again at the first page.
        Dim key = String.Join("|", fromDate.ToString("yyyyMMdd", CultureInfo.InvariantCulture), toDate.ToString("yyyyMMdd", CultureInfo.InvariantCulture),
                              If(filter.UserId, 0), filter.SystemOnly, filter.Module, filter.Search)
        If key <> _lastFilterKey Then
            _offset = 0
            _lastFilterKey = key
        End If
        Dim offset = _offset
        Dim needUsers = Not _usersLoaded
        Dim keepUserId = If(user Is Nothing, 0, user.Id)

        Return Function()
                   Dim users = If(needUsers, _service.GetUserLookups(), Nothing)
                   Dim page = _service.GetAuditLog(filter, offset, PageSize)
                   Return Sub()
                              If users IsNot Nothing Then LoadUsers(users, keepUserId)
                              _offset = page.Offset
                              _total = page.Total
                              _rowsShown = page.Rows.Count
                              Card.SetList(page.Rows)
                              Card.Subtitle = Describe(page, fromDate, toDate)
                              _btnPrev.Enabled = _offset > 0
                              _btnNext.Enabled = _offset + _rowsShown < _total
                          End Sub
               End Function
    End Function

    Private Shared Function Describe(page As AuditLogPage, fromDate As DateTime, toDate As DateTime) As String
        Dim range = fromDate.ToString("MMM d", CultureInfo.InvariantCulture) & " – " &
                    toDate.ToString(If(toDate.Year = DateTime.Today.Year, "MMM d", "MMM d, yyyy"), CultureInfo.InvariantCulture)
        If page.Total = 0 Then Return range & " · no entries"
        Return range & " · " & (page.Offset + 1).ToString("#,##0", CultureInfo.InvariantCulture) & "–" &
               (page.Offset + page.Rows.Count).ToString("#,##0", CultureInfo.InvariantCulture) & " of " &
               page.Total.ToString("#,##0", CultureInfo.InvariantCulture) & ", newest first"
    End Function

    ''' <summary>Fills the user filter once (All, System, then everybody by name) without another load.</summary>
    Private Sub LoadUsers(users As List(Of LookupItem), keepId As Integer)
        _usersLoaded = True
        Dim items As New List(Of Object) From {AllUsers, SystemUser}
        items.AddRange(users)
        WithoutReload(
            Sub()
                _user.SetItems(items)
                _user.SelectWhere(Function(o) DirectCast(o, LookupItem).Id = keepId)
            End Sub)
    End Sub

    Protected Overrides Sub OnRowActivated()
        Dim row = SelectedItem(Of AuditLogEntry)()
        If row Is Nothing Then Return
        Dim nl = Environment.NewLine
        MessageDialog.ShowMessage(FindForm(), MessageKind.Info,
                                  row.CreatedAt.ToString("ddd, MMM d, yyyy h:mm:ss tt", CultureInfo.InvariantCulture) & nl &
                                  row.UserText & If(String.IsNullOrEmpty(row.Username), "", " (" & row.Username & ")") & nl & nl &
                                  If(String.IsNullOrWhiteSpace(row.Details), "(no details)", row.Details),
                                  row.Module & " · " & row.Action)
    End Sub

End Class
