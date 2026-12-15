Option Strict On
Option Explicit On

Imports System.Drawing.Drawing2D
Imports System.Globalization
Imports System.Reflection
Imports System.Runtime.CompilerServices

''' <summary>
''' Shared UI helpers (Plan.md section 7): rounded shapes, grid and button styling,
''' message boxes and peso formatting.
''' </summary>
Public NotInheritable Class UiHelpers

    Public Const AppTitle As String = "Chua Hardware Shop"

    ''' <summary>The Philippine peso sign (U+20B1).</summary>
    Public Shared ReadOnly PesoSign As String = ChrW(&H20B1)

    Private Sub New()
    End Sub

#Region "Shapes"

    ''' <summary>A rounded rectangle path. <paramref name="radius"/> is clamped to half the shorter side.</summary>
    Public Shared Function RoundedRect(bounds As RectangleF, radius As Single) As GraphicsPath
        Dim path As New GraphicsPath()
        Dim r = Math.Max(0.0F, Math.Min(radius, Math.Min(bounds.Width, bounds.Height) / 2.0F))
        If r <= 0.01F Then
            path.AddRectangle(bounds)
            Return path
        End If
        Dim d = r * 2.0F
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90)
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90)
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90)
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90)
        path.CloseFigure()
        Return path
    End Function

    Public Shared Function RoundedRect(bounds As Rectangle, radius As Integer) As GraphicsPath
        Return RoundedRect(New RectangleF(bounds.X, bounds.Y, bounds.Width, bounds.Height), CSng(radius))
    End Function

    ''' <summary>
    ''' Clips <paramref name="ctrl"/> to a rounded rectangle (Region), and keeps it clipped when it resizes.
    ''' Region edges are not anti-aliased: cards paint their own smooth corners instead.
    ''' </summary>
    Public Shared Sub RoundCorners(ctrl As Control, radius As Integer)
        If ctrl Is Nothing Then Throw New ArgumentNullException(NameOf(ctrl))
        Dim apply As Action =
            Sub()
                If ctrl.Width <= 0 OrElse ctrl.Height <= 0 Then Return
                Using path = RoundedRect(New Rectangle(0, 0, ctrl.Width, ctrl.Height), radius)
                    Dim old = ctrl.Region
                    ctrl.Region = New Region(path)
                    If old IsNot Nothing Then old.Dispose()
                End Using
            End Sub
        apply()
        AddHandler ctrl.Resize, Sub(s, e) apply()
    End Sub

    ''' <summary>The first non-transparent BackColor up the parent chain.</summary>
    Public Shared Function EffectiveBackColor(c As Control, Optional fallback As Color = Nothing) As Color
        Dim current = c
        While current IsNot Nothing
            If current.BackColor.A = 255 Then Return current.BackColor
            current = current.Parent
        End While
        Return If(fallback.IsEmpty, Theme.Current.Background, fallback)
    End Function

    ''' <summary>Turns on double buffering for controls that hide the property (DataGridView, TableLayoutPanel).</summary>
    Public Shared Sub EnableDoubleBuffer(c As Control)
        If c Is Nothing Then Return
        Dim prop = GetType(Control).GetProperty("DoubleBuffered", BindingFlags.Instance Or BindingFlags.NonPublic)
        If prop IsNot Nothing Then prop.SetValue(c, True, Nothing)
    End Sub

#End Region

#Region "DataGridView"

    ''' <summary>Styles a grid with the current module's palette.</summary>
    Public Shared Sub StyleGrid(dgv As DataGridView)
        StyleGrid(dgv, Theme.CurrentModule)
    End Sub

    ''' <summary>
    ''' Section 7 grid: no outer border, horizontal lines only, header in the module's 30 % color,
    ''' selection in the 30 % tint with Ink text, 32 px rows.
    ''' </summary>
    Public Shared Sub StyleGrid(dgv As DataGridView, m As AppModule)
        If dgv Is Nothing Then Throw New ArgumentNullException(NameOf(dgv))
        Dim p = Theme.Palette(m)

        EnableDoubleBuffer(dgv)
        dgv.BorderStyle = BorderStyle.None
        dgv.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal
        dgv.EnableHeadersVisualStyles = False
        dgv.BackgroundColor = Theme.Card
        dgv.GridColor = Theme.GridLine
        dgv.RowHeadersVisible = False
        dgv.AllowUserToResizeRows = False
        dgv.AllowUserToAddRows = False
        dgv.SelectionMode = DataGridViewSelectionMode.FullRowSelect
        dgv.MultiSelect = False
        dgv.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
        dgv.Font = Theme.FontBody

        dgv.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None
        dgv.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing
        dgv.ColumnHeadersHeight = 38
        With dgv.ColumnHeadersDefaultCellStyle
            .BackColor = p.Surface
            .ForeColor = Theme.TextSecondary
            .SelectionBackColor = p.Surface
            .SelectionForeColor = Theme.TextSecondary
            .Font = Theme.FontLabelSemibold
            .Padding = New Padding(10, 0, 10, 0)
            .Alignment = DataGridViewContentAlignment.MiddleLeft
        End With

        With dgv.DefaultCellStyle
            .BackColor = Theme.Card
            .ForeColor = Theme.Ink
            .SelectionBackColor = p.Surface
            .SelectionForeColor = Theme.Ink
            .Font = Theme.FontBody
            .Padding = New Padding(10, 0, 10, 0)
        End With
        dgv.AlternatingRowsDefaultCellStyle.BackColor = Theme.Card

        dgv.RowTemplate.Height = 32
        For Each row As DataGridViewRow In dgv.Rows
            row.Height = 32
        Next
        KeepFillProportional(dgv)
        ModernScroll.Attach(dgv)      ' thin overlay scroll bars instead of the Windows ones
    End Sub

    Private Shared ReadOnly FillHooked As New ConditionalWeakTable(Of DataGridView, Object)

    ''' <summary>
    ''' A Fill grid that was laid out while hidden or very narrow keeps distorted column widths (the DataGridView
    ''' only adjusts them step by step). Re-entering Fill mode when the grid is shown or resized recomputes
    ''' every width from its FillWeight.
    ''' </summary>
    Private Shared Sub KeepFillProportional(dgv As DataGridView)
        Dim marker As Object = Nothing
        If FillHooked.TryGetValue(dgv, marker) Then Return
        FillHooked.Add(dgv, New Object())
        Dim refill As EventHandler =
            Sub(s, e)
                If Not dgv.Visible OrElse dgv.AutoSizeColumnsMode <> DataGridViewAutoSizeColumnsMode.Fill OrElse dgv.ClientSize.Width < 60 Then Return
                If dgv.IsCurrentCellInEditMode Then Return
                dgv.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None
                dgv.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
            End Sub
        AddHandler dgv.VisibleChanged, refill
        AddHandler dgv.SizeChanged, refill
    End Sub

    ''' <summary>
    ''' Tighter cells for wide grids (many columns at 1366 px): <paramref name="pad"/> px left and right in the cells
    ''' and headers instead of 10. Set per cell and per header cell, so a theme change (StyleGrid) does not undo it.
    ''' Columns added later are covered too.
    ''' </summary>
    Public Shared Sub CompactGrid(dgv As DataGridView, Optional pad As Integer = 5)
        If dgv Is Nothing Then Throw New ArgumentNullException(NameOf(dgv))
        Dim padding As New Padding(pad, 0, pad, 0)
        For Each col As DataGridViewColumn In dgv.Columns
            col.HeaderCell.Style.Padding = padding
        Next
        AddHandler dgv.ColumnAdded, Sub(s, e) e.Column.HeaderCell.Style.Padding = padding
        AddHandler dgv.CellFormatting, Sub(s, e) e.CellStyle.Padding = padding
    End Sub

    ''' <summary>
    ''' Paints the values of <paramref name="columnName"/> as <see cref="StatusBadge"/> pills. The tint comes from
    ''' <paramref name="kindFor"/> when given (e.g. <see cref="ProcurementStatus.BadgeKindFor"/>), else from
    ''' <see cref="StatusBadge.KindFromStatus"/>.
    ''' </summary>
    Public Shared Sub UseBadgeColumn(dgv As DataGridView, columnName As String, Optional kindFor As Func(Of String, BadgeKind) = Nothing)
        If dgv Is Nothing Then Throw New ArgumentNullException(NameOf(dgv))
        Dim resolve = If(kindFor, New Func(Of String, BadgeKind)(AddressOf StatusBadge.KindFromStatus))
        AddHandler dgv.CellPainting,
            Sub(sender As Object, e As DataGridViewCellPaintingEventArgs)
                If e.RowIndex < 0 OrElse e.ColumnIndex < 0 Then Return
                If Not String.Equals(dgv.Columns(e.ColumnIndex).Name, columnName, StringComparison.OrdinalIgnoreCase) Then Return
                e.PaintBackground(e.CellBounds, (e.State And DataGridViewElementStates.Selected) <> 0)
                Dim text = Convert.ToString(e.FormattedValue, CultureInfo.CurrentCulture)
                If Not String.IsNullOrEmpty(text) Then
                    Dim size = StatusBadge.MeasureBadge(text, Theme.FontCaptionSemibold)
                    ' Line the pill up with the header text (10 px, or less in a compact grid).
                    Dim left = Math.Max(4, Math.Min(10, e.CellStyle.Padding.Left))
                    Dim rect As New Rectangle(e.CellBounds.X + left, e.CellBounds.Y + (e.CellBounds.Height - size.Height) \ 2,
                                              Math.Min(size.Width, e.CellBounds.Width - left - 4), size.Height)
                    StatusBadge.DrawBadge(e.Graphics, rect, text, resolve(text))
                End If
                e.Handled = True
            End Sub
    End Sub

#End Region

#Region "Buttons"

    Private Enum ButtonVariant
        Accent
        Secondary
        Danger
    End Enum

    Private NotInheritable Class ButtonState
        Public [Variant] As ButtonVariant
        Public [Module] As AppModule?
        Public Hover As Boolean
        Public Pressed As Boolean
    End Class

    Private Shared ReadOnly ButtonStates As New ConditionalWeakTable(Of Button, ButtonState)

    ''' <summary>
    ''' The one primary button per screen: accent fill, white text, 8 px radius, 40 px high.
    ''' Leave <paramref name="m"/> empty to follow the current module.
    ''' </summary>
    Public Shared Sub StyleAccentButton(btn As Button, Optional m As AppModule? = Nothing)
        StyleButton(btn, ButtonVariant.Accent, m)
    End Sub

    ''' <summary>A destructive primary action (Reject, Restore): red fill, white text.</summary>
    Public Shared Sub StyleDangerButton(btn As Button)
        StyleButton(btn, ButtonVariant.Danger, Nothing)
    End Sub

    ''' <summary>Every other button: white with a 1 px border.</summary>
    Public Shared Sub StyleSecondaryButton(btn As Button)
        StyleButton(btn, ButtonVariant.Secondary, Nothing)
    End Sub

    Private Shared Sub StyleButton(btn As Button, kind As ButtonVariant, m As AppModule?)
        If btn Is Nothing Then Throw New ArgumentNullException(NameOf(btn))
        Dim state As ButtonState = Nothing
        If Not ButtonStates.TryGetValue(btn, state) Then
            state = New ButtonState()
            ButtonStates.Add(btn, state)
            AddHandler btn.MouseEnter, Sub(s, e) SetButtonState(btn, hover:=True, pressed:=Nothing)
            AddHandler btn.MouseLeave, Sub(s, e) SetButtonState(btn, hover:=False, pressed:=False)
            AddHandler btn.MouseDown, Sub(s, e) SetButtonState(btn, hover:=Nothing, pressed:=e.Button = MouseButtons.Left)
            AddHandler btn.MouseUp, Sub(s, e) SetButtonState(btn, hover:=Nothing, pressed:=False)
            AddHandler btn.EnabledChanged, Sub(s, e) btn.Invalidate()
            AddHandler btn.Paint, AddressOf PaintButton
        End If
        state.Variant = kind
        state.Module = m

        btn.FlatStyle = FlatStyle.Flat
        btn.FlatAppearance.BorderSize = 0
        btn.UseVisualStyleBackColor = False
        btn.Font = Theme.FontBodySemibold
        btn.Cursor = Cursors.Hand
        If btn.Height < 36 Then btn.Height = 40
        btn.Invalidate()
    End Sub

    Private Shared Sub SetButtonState(btn As Button, hover As Boolean?, pressed As Boolean?)
        Dim state As ButtonState = Nothing
        If Not ButtonStates.TryGetValue(btn, state) Then Return
        If hover.HasValue Then state.Hover = hover.Value
        If pressed.HasValue Then state.Pressed = pressed.Value
        btn.Invalidate()
    End Sub

    ''' <summary>Paints the whole button with anti-aliased corners (Region corners would be jagged).</summary>
    Private Shared Sub PaintButton(sender As Object, e As PaintEventArgs)
        Dim btn = DirectCast(sender, Button)
        Dim state As ButtonState = Nothing
        If Not ButtonStates.TryGetValue(btn, state) Then Return

        Dim g = e.Graphics
        g.Clear(EffectiveBackColor(btn.Parent))
        g.SmoothingMode = SmoothingMode.AntiAlias

        Dim p = If(state.Module.HasValue, Theme.Palette(state.Module.Value), Theme.Current)
        Dim rect As New RectangleF(0.5F, 0.5F, btn.Width - 1.0F, btn.Height - 1.0F)
        Dim radius = Math.Min(8.0F, rect.Height / 2.0F)
        Dim fill As Color
        Dim border As Color = Color.Empty
        Dim fore As Color

        If state.Variant = ButtonVariant.Accent OrElse state.Variant = ButtonVariant.Danger Then
            Dim baseColor = If(state.Variant = ButtonVariant.Danger, Theme.Danger, p.Accent)
            fore = Color.White
            If Not btn.Enabled Then
                fill = Theme.Blend(baseColor, Color.White, 0.45)
            ElseIf state.Pressed Then
                fill = If(state.Variant = ButtonVariant.Danger, Theme.Blend(baseColor, Color.Black, 0.2), p.AccentPressed)
            ElseIf state.Hover Then
                fill = If(state.Variant = ButtonVariant.Danger, Theme.Blend(baseColor, Color.Black, 0.1), p.AccentHover)
            Else
                fill = baseColor
            End If
        Else
            fore = If(btn.Enabled, Theme.Ink, Theme.Muted)
            fill = If(state.Pressed, Theme.Subtle, If(state.Hover AndAlso btn.Enabled, Theme.HoverFill, Theme.Card))
            border = If(state.Hover AndAlso btn.Enabled, p.HoverBorder, Theme.Border)
        End If

        Using path = RoundedRect(rect, radius)
            Using b As New SolidBrush(fill)
                g.FillPath(b, path)
            End Using
            If Not border.IsEmpty Then
                Using pen As New Pen(border, 1.0F)
                    g.DrawPath(pen, path)
                End Using
            End If
        End Using

        If btn.Focused AndAlso btn.Enabled Then
            Using ring = RoundedRect(New RectangleF(1.5F, 1.5F, btn.Width - 3.0F, btn.Height - 3.0F), radius - 1)
                Using pen As New Pen(If(state.Variant <> ButtonVariant.Secondary, Theme.WithAlpha(Color.White, 150), p.HoverBorder), 1.5F)
                    g.DrawPath(pen, ring)
                End Using
            End Using
        End If

        TextRenderer.DrawText(g, btn.Text, btn.Font, New Rectangle(0, 0, btn.Width, btn.Height), fore,
                              TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or
                              TextFormatFlags.SingleLine Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix)
    End Sub

#End Region

#Region "Messages"

    ''' <summary>"Done"-style messages ("… was posted", "… is approved") show as Success (green), the rest as Info.</summary>
    Private Shared ReadOnly SuccessPattern As New System.Text.RegularExpressions.Regex(
        "\b(was|were|has been|have been) (created|posted|saved|converted|processed|sent|approved|voided|rejected|cancelled|changed|updated|added)\b|" &
        "\bis (now|approved)\b|^Approved\.|\bwas processed\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase Or System.Text.RegularExpressions.RegexOptions.Compiled)

    ''' <summary>Questions about something that cannot be taken back show in red ("Are you sure?").</summary>
    Private Shared ReadOnly DangerPattern As New System.Text.RegularExpressions.Regex(
        "cannot be undone|\b(void|write off|reject|cancel|deactivate|delete|remove|discard|log out|sign out)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase Or System.Text.RegularExpressions.RegexOptions.Compiled)

    ''' <summary>The window a message belongs to (dimmed while it shows), or Nothing.</summary>
    Private Shared Function MessageOwner() As IWin32Window
        Return Form.ActiveForm
    End Function

    ''' <summary>The app's own title means "no title given": the dialog then picks one from the kind.</summary>
    Private Shared Function TitleOrDefault(title As String) As String
        Return If(String.IsNullOrWhiteSpace(title) OrElse title = AppTitle, Nothing, title)
    End Function

    ''' <summary>Information. Messages that report a finished action ("… was posted") show as Success.</summary>
    Public Shared Sub ShowInfo(message As String, Optional title As String = AppTitle)
        Dim kind = If(SuccessPattern.IsMatch(If(message, "")), MessageKind.Success, MessageKind.Info)
        MessageDialog.ShowMessage(MessageOwner(), kind, message, TitleOrDefault(title))
    End Sub

    ''' <summary>A finished action (green check).</summary>
    Public Shared Sub ShowSuccess(message As String, Optional title As String = AppTitle)
        MessageDialog.ShowMessage(MessageOwner(), MessageKind.Success, message, TitleOrDefault(title))
    End Sub

    Public Shared Sub ShowWarning(message As String, Optional title As String = AppTitle)
        MessageDialog.ShowMessage(MessageOwner(), MessageKind.Warning, message, TitleOrDefault(title))
    End Sub

    ''' <summary>Shows an error. When <paramref name="ex"/> is given its message goes under "Show details".</summary>
    Public Shared Sub ShowError(message As String, Optional ex As Exception = Nothing, Optional title As String = AppTitle)
        Dim details = If(ex Is Nothing, Nothing, ex.Message & Environment.NewLine & Environment.NewLine & "(" & ex.GetType().Name & ")")
        MessageDialog.ShowMessage(MessageOwner(), MessageKind.Error, message, TitleOrDefault(title), details)
    End Sub

    ''' <summary>Yes/No question; No is the default button. Returns True for Yes. Irreversible actions show in red.</summary>
    Public Shared Function Confirm(message As String, Optional title As String = AppTitle) As Boolean
        Dim kind = If(DangerPattern.IsMatch(If(message, "")), MessageKind.Danger, MessageKind.Question)
        Return MessageDialog.ShowMessage(MessageOwner(), kind, message, TitleOrDefault(title)) = DialogResult.Yes
    End Function

    ''' <summary>
    ''' Reports a failed action. A broken shop rule (<see cref="BusinessRuleException"/>) or a missing
    ''' permission is a warning with just its message; anything else is an error with details.
    ''' </summary>
    Public Shared Sub ShowFailure(whatFailed As String, ex As Exception, Optional logged As Boolean = False)
        If TypeOf ex Is AggregateException AndAlso ex.InnerException IsNot Nothing Then ex = ex.InnerException
        If TypeOf ex Is BusinessRuleException OrElse TypeOf ex Is UnauthorizedAccessException Then
            ShowWarning(ex.Message)
            Return
        End If
        ' Unexpected: keep the full details for the Admin (ErrorLog), show the user a plain message.
        If Not logged Then ErrorLog.Write(whatFailed, ex)
        If TypeOf ex Is MySqlConnector.MySqlException Then
            ShowError(whatFailed & Environment.NewLine & Environment.NewLine &
                      Db.DescribeFailure(DirectCast(ex, MySqlConnector.MySqlException)))
        Else
            ShowError(whatFailed, ex)
        End If
    End Sub

#End Region

#Region "Formatting"

    ''' <summary>1234.5 -> "₱1,234.50"; -20 -> "-₱20.00".</summary>
    Public Shared Function FormatPeso(amount As Decimal, Optional decimals As Integer = 2) As String
        Dim format = If(decimals <= 0, "#,##0", "#,##0." & New String("0"c, decimals))
        Dim text = PesoSign & Math.Abs(amount).ToString(format, CultureInfo.InvariantCulture)
        Return If(amount < 0, "-" & text, text)
    End Function

    ''' <summary>Short peso for tight spaces: ₱950, ₱12.4K, ₱1.25M.</summary>
    Public Shared Function FormatPesoCompact(amount As Decimal) As String
        Dim value = Math.Abs(amount)
        Dim text As String
        If value >= 1000000D Then
            text = (value / 1000000D).ToString("0.##", CultureInfo.InvariantCulture) & "M"
        ElseIf value >= 10000D Then
            text = (value / 1000D).ToString("0.#", CultureInfo.InvariantCulture) & "K"
        Else
            text = value.ToString("#,##0", CultureInfo.InvariantCulture)
        End If
        Return If(amount < 0, "-", "") & PesoSign & text
    End Function

    ''' <summary>Quantities are DECIMAL(12,3): 18 -> "18", 2.5 -> "2.5", 1234.125 -> "1,234.125".</summary>
    Public Shared Function FormatQty(qty As Decimal) As String
        Return qty.ToString("#,##0.###", CultureInfo.InvariantCulture)
    End Function

    ''' <summary>Signed quantity for ledgers: "+12", "-3.5", "0".</summary>
    Public Shared Function FormatQtySigned(qty As Decimal) As String
        Return If(qty > 0, "+", "") & FormatQty(qty)
    End Function

    ''' <summary>"just now", "5 min ago", "3 h ago", "yesterday", "4 days ago", then "Nov 2" / "Nov 2, 2025".</summary>
    Public Shared Function TimeAgo(time As DateTime, Optional now As DateTime? = Nothing) As String
        Dim current = If(now, DateTime.Now)
        Dim span = current - time
        If span.TotalSeconds < 60 Then Return "just now"
        If span.TotalMinutes < 60 Then Return CInt(Math.Floor(span.TotalMinutes)) & " min ago"
        If span.TotalHours < 24 AndAlso time.Date = current.Date Then Return CInt(Math.Floor(span.TotalHours)) & " h ago"
        Dim days = (current.Date - time.Date).Days
        If days = 1 Then Return "yesterday"
        If days < 7 Then Return days & " days ago"
        Return time.ToString(If(time.Year = current.Year, "MMM d", "MMM d, yyyy"), CultureInfo.InvariantCulture)
    End Function

    ''' <summary>Parses "1,234.50", "12", " 2.5 ". Empty text fails.</summary>
    Public Shared Function TryParseDecimal(text As String, ByRef value As Decimal) As Boolean
        value = 0D
        If String.IsNullOrWhiteSpace(text) Then Return False
        Dim cleaned = text.Trim().Replace(PesoSign, "")
        Return Decimal.TryParse(cleaned, NumberStyles.Number, CultureInfo.InvariantCulture, value)
    End Function

#End Region

#Region "Grid columns"

    ''' <summary>
    ''' Adds a bound text column. Set the grid's AutoGenerateColumns to False first.
    ''' <paramref name="format"/>: "qty" (0.###), "peso" (₱#,##0.00), "date" (MMM d, yyyy h:mm tt) or a .NET format.
    ''' </summary>
    Public Shared Function AddColumn(dgv As DataGridView, dataPropertyName As String, header As String,
                                     Optional fillWeight As Single = 100.0F, Optional format As String = Nothing,
                                     Optional alignRight As Boolean = False, Optional name As String = Nothing) As DataGridViewTextBoxColumn
        If dgv Is Nothing Then Throw New ArgumentNullException(NameOf(dgv))
        Dim col As New DataGridViewTextBoxColumn With {
            .DataPropertyName = dataPropertyName,
            .HeaderText = header,
            .Name = If(name, dataPropertyName),
            .FillWeight = fillWeight,
            .ReadOnly = True,
            .SortMode = DataGridViewColumnSortMode.NotSortable
        }
        Select Case If(format, "").ToLowerInvariant()
            Case "" : ' as is
            Case "qty" : col.DefaultCellStyle.Format = "#,##0.###"
            Case "peso" : col.DefaultCellStyle.Format = PesoSign & "#,##0.00"
            Case "date" : col.DefaultCellStyle.Format = "MMM d, yyyy h:mm tt"
            Case Else : col.DefaultCellStyle.Format = format
        End Select
        col.DefaultCellStyle.FormatProvider = CultureInfo.InvariantCulture
        If alignRight Then
            col.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight
            col.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight
        End If
        dgv.Columns.Add(col)
        Return col
    End Function

#End Region

End Class
