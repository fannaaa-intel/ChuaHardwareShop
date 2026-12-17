Option Strict On
Option Explicit On

Imports System.IO

''' <summary>
''' Backup and restore (Plan.md 8.1): where backups go, whether XAMPP's mysqldump / mysql were found, and the .sql files in
''' the backup folder. "Back up now" dumps the database; "Restore…" replaces it with the selected file after a typed
''' confirmation (a safety backup is made first) and then signs the user out, because the restored data may have other users.
''' </summary>
Public Class ucBackup
    Inherits ListPageBase

    Private ReadOnly _service As New BackupService()
    Private ReadOnly _btnBackup As Button
    Private ReadOnly _btnRestore As Button
    Private ReadOnly _btnOpen As Button
    Private ReadOnly _lblFolder As New Label With {.Dock = DockStyle.Fill, .AutoEllipsis = True, .UseMnemonic = False, .Font = Theme.FontBody,
                                                   .ForeColor = Theme.Ink, .TextAlign = ContentAlignment.MiddleLeft, .Text = "…"}
    Private ReadOnly _lblBin As New Label With {.Dock = DockStyle.Fill, .AutoEllipsis = True, .UseMnemonic = False, .Font = Theme.FontBody,
                                                .ForeColor = Theme.Ink, .TextAlign = ContentAlignment.MiddleLeft, .Text = "…"}
    Private ReadOnly _lblTools As New Label With {.AutoSize = True, .UseMnemonic = False, .Font = Theme.FontLabelSemibold,
                                                  .Anchor = AnchorStyles.Left, .Margin = New Padding(8, 0, 8, 0)}
    Private ReadOnly _lnkSettings As New LinkLabel With {.Text = "Change in Settings", .AutoSize = True, .Font = Theme.FontLabelSemibold,
                                                         .Anchor = AnchorStyles.Left, .Margin = New Padding(0, 0, 4, 0), .LinkBehavior = LinkBehavior.HoverUnderline}
    Private _folder As String = ""
    Private _toolsOk As Boolean
    Private _busy As Boolean
    Private _selectPath As String

    Public Sub New()
        Filters.Controls.Add(New Label With {
            .Text = "Backups are full copies of the database (.sql). Keep a recent one on a USB drive or another PC.",
            .AutoSize = True, .Font = Theme.FontLabel, .ForeColor = Theme.Muted, .Margin = New Padding(2, 16, 0, 0), .UseMnemonic = False})

        _btnOpen = AddButton("Open folder", False, AddressOf OpenFolder)
        _btnRestore = AddButton("Restore…", False, AddressOf Restore)
        UiHelpers.StyleDangerButton(_btnRestore)
        _btnBackup = AddButton("Back up now", True, AddressOf BackUpNow)

        BuildInfoCard()

        Card.Title = "Backups"
        Card.EmptyMessage = "No backups yet. Click ""Back up now"" to make the first one."
        Dim g = Card.Grid
        UiHelpers.AddColumn(g, "Name", "File", 300)
        UiHelpers.AddColumn(g, "CreatedAt", "Created", 150, "date")
        UiHelpers.AddColumn(g, "SizeText", "Size", 80, alignRight:=True)
    End Sub

    Private Sub BuildInfoCard()
        Dim card As New ShadowPanel With {.Dock = DockStyle.Fill, .HoverEnabled = False, .Padding = New Padding(18, 8, 14, 8)}
        Dim t As New TableLayoutPanel With {.Dock = DockStyle.Fill, .ColumnCount = 4, .RowCount = 2, .BackColor = Theme.Card,
                                            .Margin = Padding.Empty, .Padding = Padding.Empty}
        t.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 130))
        t.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        t.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        t.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        t.RowStyles.Add(New RowStyle(SizeType.Percent, 50))
        t.RowStyles.Add(New RowStyle(SizeType.Percent, 50))
        t.Controls.Add(Caption("Backup folder"), 0, 0)
        t.Controls.Add(_lblFolder, 1, 0)
        t.Controls.Add(Caption("MySQL tools"), 0, 1)
        t.Controls.Add(_lblBin, 1, 1)
        t.Controls.Add(_lblTools, 2, 1)
        t.Controls.Add(_lnkSettings, 3, 1)
        AddHandler _lnkSettings.LinkClicked, Sub(s, e) TryNavigate("admin.settings")
        card.Controls.Add(t)

        InfoRow.Controls.Add(card)
        ' 104 px card plus a 6 px gap above the backups list (the info row is docked, so padding instead of margin).
        InfoRow.Height = 110
        InfoRow.Padding = New Padding(0, 0, 0, 6)
        InfoRow.Visible = True
    End Sub

    Private Shared Function Caption(text As String) As Label
        Return New Label With {.Text = text, .Dock = DockStyle.Fill, .Font = Theme.FontLabelSemibold, .ForeColor = Theme.TextSecondary,
                               .TextAlign = ContentAlignment.MiddleLeft, .UseMnemonic = False}
    End Function

    Public Overrides Sub ApplyTheme(p As ModulePalette)
        MyBase.ApplyTheme(p)
        _lnkSettings.LinkColor = p.Accent
        _lnkSettings.ActiveLinkColor = p.AccentPressed
    End Sub

    Protected Overrides Function BeginLoad() As Func(Of Action)
        Dim current = SelectedItem(Of BackupFile)()
        Dim keep = If(_selectPath, If(current Is Nothing, Nothing, current.FullPath))
        _selectPath = Nothing
        Return Function()
                   Dim bin = BackupService.GetBinFolder()
                   Dim toolsProblem As String = Nothing
                   Try
                       BackupService.CheckBinFolder(bin)
                   Catch ex As BusinessRuleException
                       toolsProblem = ex.Message.Split({vbCrLf, vbLf}, StringSplitOptions.RemoveEmptyEntries)(0)
                   End Try
                   Dim list = _service.GetBackups()
                   Dim folder = BackupService.GetBackupFolder()
                   Return Sub()
                              _folder = folder
                              _lblFolder.Text = folder
                              _lblBin.Text = bin
                              _toolsOk = toolsProblem Is Nothing
                              _lblTools.Text = If(_toolsOk, "✓ mysqldump.exe and mysql.exe found", "⚠ " & toolsProblem)
                              _lblTools.ForeColor = If(_toolsOk, Theme.Success, Theme.Danger)
                              Card.SetList(list)
                              Card.Subtitle = If(list.Count = 0, "None in this folder",
                                                 list.Count & If(list.Count = 1, " file", " files") & ", newest first · " &
                                                 "total " & New BackupFile With {.SizeBytes = list.Sum(Function(b) b.SizeBytes)}.SizeText)
                              If keep IsNot Nothing Then SelectWhere(Of BackupFile)(Function(b) String.Equals(b.FullPath, keep, StringComparison.OrdinalIgnoreCase))
                          End Sub
               End Function
    End Function

    Protected Overrides Sub OnSelectionChanged()
        _btnBackup.Enabled = _toolsOk AndAlso Not _busy
        _btnRestore.Enabled = _toolsOk AndAlso Not _busy AndAlso SelectedItem(Of BackupFile)() IsNot Nothing
        _btnOpen.Enabled = _folder.Length > 0 AndAlso Not _busy
    End Sub

    Private Sub OpenFolder()
        If _folder.Length = 0 Then Return
        Try
            Dim selected = SelectedItem(Of BackupFile)()
            If selected IsNot Nothing AndAlso File.Exists(selected.FullPath) Then
                Process.Start("explorer.exe", "/select,""" & selected.FullPath & """")
            Else
                Process.Start("explorer.exe", """" & _folder & """")
            End If
        Catch ex As Exception
            UiHelpers.ShowFailure("The folder could not be opened.", ex)
        End Try
    End Sub

    Private Async Sub BackUpNow()
        If _busy Then Return
        Dim made As BackupFile = Nothing
        Dim failure = Await RunBusyAsync(Sub() made = _service.CreateBackup(), "Backing up…", _btnBackup)
        If IsDisposed Then Return
        If failure IsNot Nothing Then
            UiHelpers.ShowFailure("The backup was not made.", failure)
        Else
            _selectPath = made.FullPath
            UiHelpers.ShowSuccess("The backup was saved: " & made.Name & " (" & made.SizeText & ").")
        End If
        ReloadData(quiet:=True)
    End Sub

    Private Async Sub Restore()
        If _busy Then Return
        Dim item = SelectedItem(Of BackupFile)()
        If item Is Nothing Then Return
        Using dlg As New frmConfirmRestore(item)
            If dlg.ShowDialog(OwnerWindow) <> DialogResult.OK Then Return
        End Using

        Dim safety As BackupFile = Nothing
        Dim failure = Await RunBusyAsync(Sub() safety = _service.RestoreBackup(item.FullPath), "Restoring…", _btnRestore)
        If IsDisposed Then Return
        If failure IsNot Nothing Then
            UiHelpers.ShowFailure("The database was not restored.", failure)
            ReloadData(quiet:=True)
            Return
        End If

        UiHelpers.ShowSuccess("The database was restored from " & item.Name & "." & Environment.NewLine & Environment.NewLine &
                              "The data from before the restore was saved as " & safety.Name & "." & Environment.NewLine &
                              "You will now be signed out. Sign in again with an account from the restored data.")
        Dim shell = TryCast(FindForm(), frmMain)
        If shell IsNot Nothing Then shell.SignOut("database restored")
    End Sub

    ''' <summary>Runs long work on a worker thread with the whole window in a wait cursor; returns the failure or Nothing.</summary>
    Private Async Function RunBusyAsync(work As Action, busyText As String, button As Button) As Task(Of Exception)
        _busy = True
        Dim oldText = button.Text
        button.Text = busyText
        OnSelectionChanged()
        Dim form = FindForm()
        If form IsNot Nothing Then form.UseWaitCursor = True
        Card.Grid.Enabled = False
        Dim failure As Exception = Nothing
        Try
            Await Task.Run(work)
        Catch ex As Exception
            failure = ex
        End Try
        If form IsNot Nothing AndAlso Not form.IsDisposed Then form.UseWaitCursor = False
        If IsDisposed Then Return failure
        Card.Grid.Enabled = True
        button.Text = oldText
        _busy = False
        OnSelectionChanged()
        Return failure
    End Function

    ''' <summary>The strong confirmation before a restore: explains what happens and asks for the word RESTORE.</summary>
    Private NotInheritable Class frmConfirmRestore
        Inherits DialogBase

        Private Const Word As String = "RESTORE"
        Private ReadOnly _txtWord As ModernTextBox = NewTextBox("Type " & Word, 20)

        Public Sub New(item As BackupFile)
            MyBase.New("Restore the database?", item.Name & " · " & item.CreatedAt.ToString("MMM d, yyyy h:mm tt", Globalization.CultureInfo.InvariantCulture) &
                       " · " & item.SizeText, New Size(600, 396), "Restore database")
            UiHelpers.StyleDangerButton(SaveButton)
            AddNote("Everything in the database will be replaced by this backup: sales, stock, purchase orders, users and " &
                    "settings made after it was taken will be lost. Make sure nobody else is using the app." &
                    Environment.NewLine & Environment.NewLine &
                    "A safety backup of the current data is made first, so a restore can be undone. " &
                    "You will be signed out when it finishes.", 112)
            Dim grid = AddFieldGrid(1, 1)
            AddField(grid, "Type " & Word & " to confirm", _txtWord, 0, 0)
        End Sub

        Protected Overrides Sub OnShown(e As EventArgs)
            MyBase.OnShown(e)
            _txtWord.Focus()
        End Sub

        Protected Overrides Function PrepareSave() As Action
            If Not String.Equals(_txtWord.Text.Trim(), Word, StringComparison.OrdinalIgnoreCase) Then
                ErrorText = "Type " & Word & " to confirm."
                _txtWord.Focus()
                Return Nothing
            End If
            Return Sub()
                   End Sub
        End Function
    End Class

End Class
