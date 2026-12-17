Option Strict On
Option Explicit On

''' <summary>
''' Settings (Plan.md 8.1): every key of the settings table, grouped in cards (Store, Sales and VAT, Inventory, Backup,
''' then any key the app does not know as "Other"). The form is built from <see cref="AdminService.GetSettings"/>, so a new
''' setting only needs a definition there. Save sends just the changed keys; the service validates, audits and reloads
''' <see cref="AppSettings"/> so every screen uses the new values at once.
''' </summary>
Public Class ucSettings
    Inherits PageBase

    Private Const LabelColumnWidth As Integer = 300
    Private Const EditorMaxWidth As Integer = 640

    ''' <summary>One editor on the page: how to read it back and the value it had after loading.</summary>
    Private NotInheritable Class SettingEditor
        Public Definition As SettingDefinition
        Public Read As Func(Of String)
        Public Baseline As String = ""
    End Class

    Private ReadOnly _service As New AdminService()
    Private ReadOnly _editors As New List(Of SettingEditor)
    Private ReadOnly _root As New TableLayoutPanel With {.Dock = DockStyle.Fill, .ColumnCount = 1, .RowCount = 2, .BackColor = Color.Transparent,
                                                         .Padding = New Padding(20, 18, 20, 14)}
    Private ReadOnly _scroll As New Panel With {.Dock = DockStyle.Fill, .AutoScroll = True, .BackColor = Color.Transparent, .Margin = Padding.Empty}
    Private ReadOnly _stack As New TableLayoutPanel With {.Dock = DockStyle.Top, .ColumnCount = 1, .AutoSize = True,
                                                          .AutoSizeMode = AutoSizeMode.GrowAndShrink, .BackColor = Color.Transparent,
                                                          .Margin = Padding.Empty, .Padding = New Padding(0, 0, 0, 8)}
    Private ReadOnly _status As New Label With {.AutoSize = True, .Font = Theme.FontLabel, .ForeColor = Theme.Muted, .UseMnemonic = False,
                                                .Margin = New Padding(2, 16, 0, 0),
                                                .Text = "Changes apply to every screen as soon as you save."}
    Private ReadOnly _btnReload As New Button With {.Text = "Discard changes", .Height = 40, .Width = 150, .Margin = New Padding(8, 5, 0, 0)}
    Private ReadOnly _btnSave As New Button With {.Text = "Save changes", .Height = 40, .Width = 140, .Margin = New Padding(8, 5, 0, 0)}
    Private _loading As Boolean
    Private _building As Boolean

    Public Sub New()
        SuspendLayout()
        _root.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        _root.RowStyles.Add(New RowStyle(SizeType.Absolute, 58))
        _root.RowStyles.Add(New RowStyle(SizeType.Percent, 100))

        Dim toolbar As New TableLayoutPanel With {.Dock = DockStyle.Fill, .ColumnCount = 2, .RowCount = 1, .BackColor = Color.Transparent,
                                                  .Margin = New Padding(4, 0, 4, 6)}
        toolbar.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        toolbar.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        Dim actions As New FlowLayoutPanel With {.AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .WrapContents = False,
                                                 .Anchor = AnchorStyles.Right Or AnchorStyles.Top, .BackColor = Color.Transparent,
                                                 .Margin = Padding.Empty, .Padding = Padding.Empty}
        UiHelpers.StyleSecondaryButton(_btnReload)
        UiHelpers.StyleAccentButton(_btnSave)
        actions.Controls.Add(_btnReload)
        actions.Controls.Add(_btnSave)
        toolbar.Controls.Add(_status, 0, 0)
        toolbar.Controls.Add(actions, 1, 0)
        AddHandler _btnReload.Click, Sub(s, e) ReloadClicked()
        AddHandler _btnSave.Click, Sub(s, e) SaveClicked()

        _stack.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        _scroll.Controls.Add(_stack)
        _root.Controls.Add(toolbar, 0, 0)
        _root.Controls.Add(_scroll, 0, 1)
        UiHelpers.EnableDoubleBuffer(_root)
        UiHelpers.EnableDoubleBuffer(_scroll)
        ModernScroll.Attach(_scroll)
        Controls.Add(_root)
        ResumeLayout(False)
    End Sub

    Protected Overrides Sub OnLoad(e As EventArgs)
        MyBase.OnLoad(e)
        If Not DesignMode Then LoadSettings()
    End Sub

#Region "Loading and building"

    Private Async Sub LoadSettings()
        If _loading Then Return
        _loading = True
        _btnSave.Enabled = False
        _btnReload.Enabled = False
        _status.Text = "Loading…"
        Dim list As List(Of SettingDefinition) = Nothing
        Dim failure As Exception = Nothing
        Try
            list = Await Task.Run(Function() _service.GetSettings())
        Catch ex As Exception
            failure = ex
        End Try
        If IsDisposed Then Return
        _loading = False
        _btnReload.Enabled = True
        If failure IsNot Nothing Then
            _status.Text = "The settings could not be loaded."
            UiHelpers.ShowFailure("The settings could not be loaded.", failure)
            Return
        End If
        Build(list)
        UpdateDirty()
    End Sub

    Public Overrides ReadOnly Property SupportsLiveRefresh As Boolean
        Get
            Return True
        End Get
    End Property

    ''' <summary>
    ''' Auto-refresh: when nobody is editing here and another PC saved different settings, show them.
    ''' Unsaved changes are never overwritten.
    ''' </summary>
    Public Overrides Async Function RefreshLiveAsync() As Task
        If _loading OrElse _building OrElse _editors.Count = 0 OrElse ChangedValues().Count > 0 Then Return
        Dim list = Await Task.Run(Function() _service.GetSettings())
        If IsDisposed OrElse _loading OrElse _building OrElse ChangedValues().Count > 0 Then Return
        Dim same = list.Count = _editors.Count AndAlso
                   list.All(Function(d) _editors.Any(Function(ed) String.Equals(ed.Definition.Key, d.Key, StringComparison.OrdinalIgnoreCase) AndAlso
                                                                  String.Equals(If(ed.Definition.Value, ""), If(d.Value, ""), StringComparison.Ordinal)))
        If same Then Return
        Dim pos = _scroll.AutoScrollPosition
        Build(list)
        UpdateDirty()
        _scroll.AutoScrollPosition = New Point(-pos.X, -pos.Y)
    End Function

    Private Sub Build(list As List(Of SettingDefinition))
        _building = True
        _scroll.SuspendLayout()
        _stack.SuspendLayout()
        Try
            Dim old = _stack.Controls.Cast(Of Control)().ToList()
            _stack.Controls.Clear()
            For Each c In old
                c.Dispose()
            Next
            _editors.Clear()
            _stack.RowStyles.Clear()
            _stack.RowCount = 0

            For Each grp In list.GroupBy(Function(d) d.Group)
                Dim card = BuildCard(grp.Key, grp.ToList())
                _stack.RowCount += 1
                _stack.RowStyles.Add(New RowStyle(SizeType.AutoSize))
                _stack.Controls.Add(card, 0, _stack.RowCount - 1)
            Next
            For Each ed In _editors
                ed.Baseline = ed.Read()
            Next
        Finally
            _stack.ResumeLayout(True)
            _scroll.ResumeLayout(True)
            _building = False
        End Try
        _scroll.AutoScrollPosition = Point.Empty
    End Sub

    Private Shared Function GroupSubtitle(group As String) As String
        Select Case group
            Case "Store" : Return "Printed on receipts and purchase orders"
            Case "Sales and VAT" : Return "How the POS charges VAT and prints receipts"
            Case "Inventory" : Return "Stock rules and defaults for new products"
            Case "Backup" : Return "Where XAMPP's MySQL tools are and where backups go"
            Case "Other" : Return "Keys in the settings table that this version does not use"
            Case Else : Return ""
        End Select
    End Function

    Private Function BuildCard(group As String, defs As List(Of SettingDefinition)) As ShadowPanel
        Dim card As New ShadowPanel With {.HoverEnabled = False, .Anchor = AnchorStyles.Left Or AnchorStyles.Right Or AnchorStyles.Top,
                                          .Padding = New Padding(22, 16, 22, 10), .Margin = New Padding(4, 3, 4, 10)}
        Dim header As New CardHeader With {.Title = group, .Subtitle = GroupSubtitle(group)}
        Dim rows As New TableLayoutPanel With {.Dock = DockStyle.Fill, .ColumnCount = 2, .RowCount = defs.Count, .BackColor = Theme.Card,
                                               .Margin = Padding.Empty, .Padding = New Padding(0, 8, 0, 0)}
        rows.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, LabelColumnWidth))
        rows.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))

        Dim total = 0
        For i = 0 To defs.Count - 1
            Dim d = defs(i)
            Dim editor = CreateEditor(d)
            Dim helpHeight = If(String.IsNullOrEmpty(d.Help), 0,
                                TextRenderer.MeasureText(d.Help, Theme.FontLabel, New Size(LabelColumnWidth - 24, 1000),
                                                         TextFormatFlags.WordBreak).Height + 4)
            Dim h = Math.Max(editor.Height + 14, 26 + helpHeight + 10)
            rows.RowStyles.Add(New RowStyle(SizeType.Absolute, h))
            total += h

            Dim labelCell As New Panel With {.Dock = DockStyle.Fill, .BackColor = Theme.Card, .Margin = New Padding(0, 0, 16, 0)}
            Dim help As New Label With {.Text = d.Help, .Dock = DockStyle.Fill, .Font = Theme.FontLabel, .ForeColor = Theme.Muted,
                                        .UseMnemonic = False, .Padding = New Padding(2, 2, 0, 0)}
            Dim caption As New Label With {.Text = d.Label, .Dock = DockStyle.Top, .Height = 26,
                                           .Font = Theme.FontBodySemibold, .ForeColor = Theme.Ink, .UseMnemonic = False,
                                           .TextAlign = ContentAlignment.BottomLeft, .AutoEllipsis = True}
            labelCell.Controls.Add(help)
            labelCell.Controls.Add(caption)

            Dim editorHeight = editor.Height
            editor.Dock = DockStyle.Top
            editor.MaximumSize = New Size(EditorMaxWidth, editorHeight)     ' (a 0 height would clamp it to nothing)
            editor.Height = editorHeight
            Dim editorCell As New Panel With {.Dock = DockStyle.Fill, .BackColor = Theme.Card, .Margin = Padding.Empty, .Padding = New Padding(0, 4, 0, 0)}
            editorCell.Controls.Add(editor)

            rows.Controls.Add(labelCell, 0, i)
            rows.Controls.Add(editorCell, 1, i)
        Next

        card.Controls.Add(rows)
        card.Controls.Add(header)
        card.Height = ShadowPanel.ShadowInset.Vertical + card.Padding.Vertical + header.Height + rows.Padding.Vertical + total + 2
        Return card
    End Function

    ''' <summary>The input for one setting (registered in <see cref="_editors"/>); its Height is final.</summary>
    Private Function CreateEditor(d As SettingDefinition) As Control
        Dim ed As New SettingEditor With {.Definition = d}
        _editors.Add(ed)
        Dim value = If(d.Value, "")

        Select Case d.Kind
            Case SettingKind.Boolean
                Dim combo As New ModernComboBox With {.Margin = Padding.Empty}
                Dim isOn = {"1", "true", "yes", "on"}.Contains(value.Trim().ToLowerInvariant())
                combo.SetItems({"On", "Off"}, If(isOn, 0, 1))
                ed.Read = Function() If(combo.SelectedIndex = 0, "1", "0")
                AddHandler combo.SelectedIndexChanged, Sub(s, e) UpdateDirty()
                Return combo

            Case SettingKind.Choice
                Dim combo As New ModernComboBox With {.Margin = Padding.Empty}
                Dim options = d.Options.ToList()
                If value.Length > 0 AndAlso Not options.Contains(value) Then options.Add(value)   ' keep an unknown stored value visible
                combo.SetItems(options, options.IndexOf(value))
                ed.Read = Function() If(combo.SelectedItem Is Nothing, "", combo.SelectedItem.ToString())
                AddHandler combo.SelectedIndexChanged, Sub(s, e) UpdateDirty()
                Return combo

            Case SettingKind.MultiLine
                Dim box As New ModernTextBox With {.Multiline = True, .MaxLength = Math.Min(d.MaxLength, 500), .Height = 104,
                                                   .PlaceholderText = If(d.DefaultValue, "")}
                box.Text = value.Replace(vbCrLf, vbLf).Replace(vbLf, vbCrLf)
                ed.Read = Function() box.Text
                AddHandler box.TextChanged, Sub(s, e) UpdateDirty()
                Return box

            Case SettingKind.Folder
                Dim host As New TableLayoutPanel With {.ColumnCount = 2, .RowCount = 1, .Height = 50, .BackColor = Theme.Card,
                                                       .Margin = Padding.Empty, .Padding = Padding.Empty}
                host.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
                host.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 108))
                host.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
                Dim box As New ModernTextBox With {.Dock = DockStyle.Fill, .Margin = Padding.Empty, .MaxLength = d.MaxLength, .Icon = Icons.Folder,
                                                   .PlaceholderText = If(d.Key = "backup_folder", "Default: database\backups next to the app",
                                                                         If(d.DefaultValue, "")), .Text = value}
                Dim browse As New Button With {.Text = "Browse…", .Dock = DockStyle.Fill, .Margin = New Padding(8, 5, 0, 5)}
                UiHelpers.StyleSecondaryButton(browse)
                AddHandler browse.Click, Sub(s, e) BrowseFolder(box, d.Label)
                host.Controls.Add(box, 0, 0)
                host.Controls.Add(browse, 1, 0)
                ed.Read = Function() box.Text
                AddHandler box.TextChanged, Sub(s, e) UpdateDirty()
                Return host

            Case Else ' Text, Decimal
                Dim box As New ModernTextBox With {.Margin = Padding.Empty, .MaxLength = Math.Min(d.MaxLength, 500),
                                                   .PlaceholderText = If(d.DefaultValue, ""), .Text = value}
                ed.Read = Function() box.Text
                AddHandler box.TextChanged, Sub(s, e) UpdateDirty()
                Return box
        End Select
    End Function

    Private Sub BrowseFolder(box As ModernTextBox, caption As String)
        Using dlg As New FolderBrowserDialog With {.Description = caption, .ShowNewFolderButton = True}
            Dim current = box.Text.Trim()
            If current.Length > 0 AndAlso IO.Directory.Exists(current) Then dlg.SelectedPath = current
            If dlg.ShowDialog(FindForm()) = DialogResult.OK Then box.Text = dlg.SelectedPath
        End Using
    End Sub

#End Region

#Region "Saving"

    Private Function ChangedValues() As Dictionary(Of String, String)
        Dim changed As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        For Each ed In _editors
            Dim v = ed.Read()
            If Not String.Equals(v, ed.Baseline, StringComparison.Ordinal) Then changed(ed.Definition.Key) = v
        Next
        Return changed
    End Function

    Private Sub UpdateDirty()
        If _building OrElse _loading Then Return
        Dim n = ChangedValues().Count
        _btnSave.Enabled = n > 0
        _btnReload.Enabled = n > 0
        _status.Text = If(n = 0, "Changes apply to every screen as soon as you save.",
                          n & If(n = 1, " unsaved change", " unsaved changes"))
        _status.ForeColor = If(n = 0, Theme.Muted, Theme.Warning)
        _status.Font = If(n = 0, Theme.FontLabel, Theme.FontLabelSemibold)
    End Sub

    Private Sub ReloadClicked()
        If ChangedValues().Count > 0 AndAlso Not UiHelpers.Confirm("Discard your unsaved changes and load the saved settings again?") Then Return
        LoadSettings()
    End Sub

    Private Async Sub SaveClicked()
        Dim changed = ChangedValues()
        If changed.Count = 0 Then Return
        UseWaitCursor = True
        _btnSave.Enabled = False
        _btnReload.Enabled = False
        _btnSave.Text = "Saving…"
        Dim saved = 0
        Dim failure As Exception = Nothing
        Try
            saved = Await Task.Run(Function() _service.SaveSettings(changed))
        Catch ex As Exception
            failure = ex
        End Try
        If IsDisposed Then Return
        UseWaitCursor = False
        _btnSave.Text = "Save changes"
        _btnReload.Enabled = True
        If failure IsNot Nothing Then
            UpdateDirty()
            UiHelpers.ShowFailure("The settings were not saved.", failure)
            Return
        End If
        UiHelpers.ShowSuccess(If(saved = 0, "Nothing changed: the values are the same as before.",
                                 saved & If(saved = 1, " setting was saved.", " settings were saved.")))
        LoadSettings()
    End Sub

#End Region

End Class
