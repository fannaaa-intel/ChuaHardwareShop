Option Strict On
Option Explicit On

''' <summary>What plain Enter does in a <see cref="DialogBase"/> text field.</summary>
Public Enum DialogEnterKey
    ''' <summary>Enter in a text field moves to the next field (default: a half-filled form is never sent by accident).</summary>
    NextField
    ''' <summary>Enter in a text field saves (one-field prompts, Payment).</summary>
    Save
    ''' <summary>The dialog handles Enter itself.</summary>
    Custom
End Enum

''' <summary>
''' Base of the app's edit dialogs: borderless white window with a 1 px frame, title + subtitle on top,
''' a <see cref="Body"/> for the fields, and a footer with an error line, Cancel and one accent button.
'''
''' Subclasses override <see cref="PrepareSave"/>: it runs on the UI thread, checks the input and returns
''' the work to run (on a worker thread) — or Nothing to stay open. A <see cref="BusinessRuleException"/>
''' from the work is shown in the error line; the dialog closes with OK when the work succeeds.
''' </summary>
Public Class DialogBase
    Inherits BorderlessWindow

    Protected Const SidePad As Integer = 32
    Protected Const FieldHeight As Integer = 74

    Private ReadOnly _header As New Panel With {.Dock = DockStyle.Top, .Height = 92}
    Private ReadOnly _footer As New Panel With {.Dock = DockStyle.Bottom, .Height = 76}
    Private ReadOnly _title As New Label With {.Font = Theme.FontSubheader, .ForeColor = Theme.Ink, .AutoSize = False, .UseMnemonic = False}
    Private ReadOnly _subtitle As New Label With {.Font = Theme.FontLabel, .ForeColor = Theme.Muted, .AutoSize = False, .UseMnemonic = False, .AutoEllipsis = True}
    Private ReadOnly _error As New Label With {.Font = Theme.FontLabel, .ForeColor = Theme.Danger, .AutoSize = False, .UseMnemonic = False, .TextAlign = ContentAlignment.MiddleLeft}
    Private _saveText As String
    Private _busy As Boolean

    ''' <summary>Where subclasses put their fields (32 px side padding).</summary>
    Protected ReadOnly Property Body As New Panel With {.Dock = DockStyle.Fill, .Padding = New Padding(SidePad - 4, 0, SidePad - 4, 0)}
    Protected ReadOnly Property SaveButton As New Button
    Protected ReadOnly Property CloseButton As New Button With {.Text = "Cancel", .DialogResult = DialogResult.Cancel}

    Public Sub New()
        Me.New("Edit", "", New Size(520, 360))
    End Sub

    Public Sub New(title As String, subtitle As String, size As Size, Optional saveText As String = "Save")
        Text = title
        Resizable = False
        ShowInTaskbar = False
        StartPosition = FormStartPosition.CenterParent
        BackColor = Theme.Card
        ClientSize = size
        Padding = New Padding(1)
        KeyPreview = True
        _saveText = saveText

        _title.Text = title
        _subtitle.Text = subtitle
        _title.SetBounds(SidePad, 24, size.Width - SidePad * 2, 30)
        _subtitle.SetBounds(SidePad, 56, size.Width - SidePad * 2, 22)
        _header.Controls.Add(_title)
        _header.Controls.Add(_subtitle)

        SaveButton.Text = saveText
        UiHelpers.StyleSecondaryButton(CloseButton)
        UiHelpers.StyleAccentButton(SaveButton)
        Dim saveW = Math.Max(130, TextRenderer.MeasureText(saveText, Theme.FontBodySemibold).Width + 40)
        SaveButton.SetBounds(size.Width - SidePad - saveW, 18, saveW, 40)
        CloseButton.SetBounds(SaveButton.Left - 10 - 100, 18, 100, 40)
        _error.SetBounds(SidePad, 8, Math.Max(40, CloseButton.Left - SidePad - 12), 60)
        _footer.Controls.AddRange(New Control() {_error, CloseButton, SaveButton})
        AddHandler SaveButton.Click, AddressOf Save_Click

        ' Docking: the first control added docks last, so Body (Fill) first.
        Controls.Add(Body)
        Controls.Add(_footer)
        Controls.Add(_header)
        CancelButton = CloseButton
        MakeDraggable(_header)
        MakeDraggable(_title)
        MakeDraggable(_subtitle)
    End Sub

    ''' <summary>
    ''' Adds a white (secondary) button to the footer, left of Cancel ("Save as draft", "Print"). The error line
    ''' shrinks to make room. The caller handles its Click.
    ''' </summary>
    Protected Function AddFooterButton(text As String) As Button
        Dim btn As New Button With {.Text = text}
        UiHelpers.StyleSecondaryButton(btn)
        Dim w = Math.Max(110, TextRenderer.MeasureText(text, Theme.FontBodySemibold).Width + 36)
        ' (Visible is False for every child until the window is shown, so it cannot be used to filter here.)
        Dim leftmost = _footer.Controls.OfType(Of Button)().Min(Function(b) b.Left)
        btn.SetBounds(leftmost - 10 - w, 18, w, 40)
        _footer.Controls.Add(btn)
        _error.Width = Math.Max(40, btn.Left - SidePad - 12)
        Return btn
    End Function

    ''' <summary>Red line next to the buttons. Set to "" to clear it.</summary>
    Protected Property ErrorText As String
        Get
            Return _error.Text
        End Get
        Set(value As String)
            _error.Text = If(value, "")
        End Set
    End Property

    ''' <summary>The big title on top (also the window text).</summary>
    Protected Property TitleText As String
        Get
            Return _title.Text
        End Get
        Set(value As String)
            _title.Text = If(value, "")
            Text = _title.Text
        End Set
    End Property

    ''' <summary>The text of the accent button when it is not busy.</summary>
    Protected Property SaveText As String
        Get
            Return _saveText
        End Get
        Set(value As String)
            _saveText = If(value, "")
            If Not _busy Then SaveButton.Text = _saveText
        End Set
    End Property

    Protected Property Subtitle As String
        Get
            Return _subtitle.Text
        End Get
        Set(value As String)
            _subtitle.Text = If(value, "")
        End Set
    End Property

    ''' <summary>
    ''' UI thread: read and check the fields. Return the save work (runs on a worker thread), or Nothing
    ''' after setting <see cref="ErrorText"/> to keep the dialog open.
    ''' </summary>
    Protected Overridable Function PrepareSave() As Action
        Return Sub()
               End Sub
    End Function

    ''' <summary>UI thread, after the work succeeded and before the dialog closes.</summary>
    Protected Overridable Sub OnSaved()
    End Sub

    Private Async Sub Save_Click(sender As Object, e As EventArgs)
        If _busy Then Return
        ErrorText = ""
        Dim work As Action
        Try
            work = PrepareSave()
        Catch ex As BusinessRuleException
            ErrorText = ex.Message
            Return
        End Try
        If work Is Nothing Then Return

        SetBusy(True)
        Dim failure As Exception = Nothing
        Try
            Await Task.Run(work)
        Catch ex As Exception
            failure = ex
        End Try
        If IsDisposed Then Return
        SetBusy(False)

        If failure IsNot Nothing Then
            If TypeOf failure Is BusinessRuleException OrElse TypeOf failure Is UnauthorizedAccessException Then
                ErrorText = failure.Message
            Else
                UiHelpers.ShowFailure("Nothing was saved.", failure)
            End If
            Return
        End If
        OnSaved()
        DialogResult = DialogResult.OK
        Close()
    End Sub

    Private Sub SetBusy(busy As Boolean)
        _busy = busy
        SaveButton.Enabled = Not busy
        CloseButton.Enabled = Not busy
        Body.Enabled = Not busy
        SaveButton.Text = If(busy, "Saving…", _saveText)
        UseWaitCursor = busy
    End Sub

    ''' <summary>What plain Enter does in a text field. Ctrl+Enter always saves; Esc always cancels.</summary>
    Protected Property EnterKey As DialogEnterKey = DialogEnterKey.NextField

    ''' <summary>Keyboard: Esc cancels (CancelButton), Ctrl+Enter saves from any field, Enter in a text field goes to the next field (or saves, see <see cref="EnterKey"/>).</summary>
    Protected Overrides Sub OnKeyDown(e As KeyEventArgs)
        MyBase.OnKeyDown(e)
        If e.KeyCode <> Keys.Enter OrElse e.Alt OrElse e.Shift Then Return
        If e.Control Then
            e.SuppressKeyPress = True
            SaveButton.PerformClick()
            Return
        End If
        If EnterKey = DialogEnterKey.Custom Then Return
        Dim focused = FocusedLeaf()
        If Not IsPlainField(focused) Then Return
        e.SuppressKeyPress = True
        If EnterKey = DialogEnterKey.Save Then
            SaveButton.PerformClick()
        Else
            SelectNextControl(focused, True, True, True, True)
        End If
    End Sub

    Private Function FocusedLeaf() As Control
        Dim c As Control = Me
        While TypeOf c Is ContainerControl AndAlso DirectCast(c, ContainerControl).ActiveControl IsNot Nothing
            c = DirectCast(c, ContainerControl).ActiveControl
        End While
        ' ActiveControl stops at plain containers (Panel, ModernTextBox): follow the focus down.
        Dim found = True
        While found
            found = False
            For Each child As Control In c.Controls
                If child.ContainsFocus Then
                    c = child
                    found = True
                    Exit For
                End If
            Next
        End While
        Return c
    End Function

    ''' <summary>A single-line text field, number or date box that has no Enter behavior of its own.</summary>
    Private Shared Function IsPlainField(c As Control) As Boolean
        If c Is Nothing Then Return False
        Dim tb = TryCast(c, TextBoxBase)
        Dim ok = (tb IsNot Nothing AndAlso Not tb.Multiline) OrElse TypeOf c Is NumericUpDown OrElse TypeOf c Is DateTimePicker OrElse
                 (c.Parent IsNot Nothing AndAlso TypeOf c.Parent Is NumericUpDown)
        If Not ok Then Return False
        ' Controls that use Enter themselves: the lines editor (add product), combo pop-ups, grids.
        Dim p = c.Parent
        While p IsNot Nothing
            If TypeOf p Is DocumentLinesEditor OrElse TypeOf p Is ModernComboBox OrElse TypeOf p Is DataGridView Then Return False
            p = p.Parent
        End While
        Return True
    End Function

    ''' <summary>1 px frame, since the window has no border.</summary>
    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        MyBase.OnPaint(e)
        Using pen As New Pen(Theme.BorderStrong)
            e.Graphics.DrawRectangle(pen, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1)
        End Using
    End Sub

#Region "Field helpers"

    ''' <summary>A grid of equal columns and <see cref="FieldHeight"/> rows for <see cref="AddField"/>.</summary>
    Protected Function AddFieldGrid(columns As Integer, rows As Integer) As TableLayoutPanel
        Dim grid As New TableLayoutPanel With {
            .Dock = DockStyle.Top, .ColumnCount = columns, .RowCount = rows,
            .Height = rows * FieldHeight, .BackColor = Theme.Card, .Margin = Padding.Empty, .Padding = Padding.Empty
        }
        For i = 1 To columns
            grid.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100.0F / columns))
        Next
        For i = 1 To rows
            grid.RowStyles.Add(New RowStyle(SizeType.Absolute, FieldHeight))
        Next
        Body.Controls.Add(grid)
        grid.BringToFront()
        Return grid
    End Function

    ''' <summary>Puts <paramref name="caption"/> above <paramref name="input"/> in cell (col, row).</summary>
    Protected Shared Sub AddField(grid As TableLayoutPanel, caption As String, input As Control, col As Integer, row As Integer,
                                  Optional columnSpan As Integer = 1)
        Dim cell As New Panel With {.Dock = DockStyle.Fill, .Margin = New Padding(4, 0, 4, 0), .BackColor = Theme.Card}
        Dim lbl As New Label With {
            .Text = caption, .Dock = DockStyle.Top, .Height = 20, .Font = Theme.FontLabelSemibold,
            .ForeColor = Theme.TextSecondary, .UseMnemonic = False, .AutoEllipsis = True, .Padding = New Padding(2, 0, 0, 0)
        }
        input.Dock = DockStyle.Top
        input.Margin = Padding.Empty
        cell.Controls.Add(input)
        cell.Controls.Add(lbl)
        grid.Controls.Add(cell, col, row)
        If columnSpan > 1 Then grid.SetColumnSpan(cell, columnSpan)
    End Sub

    ''' <summary>A Muted note line under the fields.</summary>
    Protected Function AddNote(text As String, Optional height As Integer = 40) As Label
        Dim lbl As New Label With {
            .Text = text, .Dock = DockStyle.Top, .Height = height, .Font = Theme.FontLabel, .ForeColor = Theme.Muted,
            .UseMnemonic = False, .Padding = New Padding(6, 6, 6, 0), .BackColor = Theme.Card
        }
        Body.Controls.Add(lbl)
        lbl.BringToFront()
        Return lbl
    End Function

    Protected Shared Function NewTextBox(placeholder As String, Optional maxLength As Integer = 255) As ModernTextBox
        Return New ModernTextBox With {.PlaceholderText = placeholder, .MaxLength = maxLength}
    End Function

    ''' <summary>
    ''' Reads a decimal from <paramref name="box"/>. On failure sets <see cref="ErrorText"/>, focuses the box and returns False.
    ''' Empty text counts as <paramref name="emptyValue"/> when given.
    ''' </summary>
    Protected Function ReadDecimal(box As ModernTextBox, caption As String, ByRef value As Decimal,
                                   Optional emptyValue As Decimal? = Nothing, Optional allowNegative As Boolean = False) As Boolean
        If String.IsNullOrWhiteSpace(box.Text) AndAlso emptyValue.HasValue Then
            value = emptyValue.Value
            Return True
        End If
        If Not UiHelpers.TryParseDecimal(box.Text, value) Then
            ErrorText = caption & ": enter a number."
            box.Focus()
            Return False
        End If
        If value < 0D AndAlso Not allowNegative Then
            ErrorText = caption & " cannot be negative."
            box.Focus()
            Return False
        End If
        Return True
    End Function

#End Region

End Class
