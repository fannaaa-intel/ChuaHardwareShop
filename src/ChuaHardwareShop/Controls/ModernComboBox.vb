Option Strict On
Option Explicit On

Imports System.ComponentModel
Imports System.Drawing.Drawing2D

''' <summary>
''' Drop-down in the same 44 px rounded box as <see cref="ModernTextBox"/> (50 px with the focus ring), so filters and
''' form fields line up. The list is the app's own <see cref="DropDownPopup"/> (animated, themed), not the Windows one;
''' the chevron turns when it opens and the border lights up on hover.
''' <para>Set <see cref="Searchable"/> to let the user type: the list filters as they type ("contains", best matches
''' first) and highlights the typed text. ↑ ↓ PgUp PgDn move, Enter picks, Esc closes; F4 / Alt+↓ open the list
''' (Space too when the box is not searchable).</para>
''' </summary>
<DefaultEvent("SelectedIndexChanged")>
Public Class ModernComboBox
    Inherits Control
    Implements IThemeable, IMessageFilter

    Private Const Ring As Integer = 3
    Private Const BoxHeight As Integer = 44
    Private Const ChevronArea As Integer = 32

    Private ReadOnly _combo As InnerComboBox
    Private _searchable As Boolean
    Private _popup As DropDownPopup
    Private _hookedForm As Form
    Private _filtering As Boolean
    Private _suppressFilter As Integer
    Private _hover As Boolean
    Private _placeholder As String = ""
    Private _chevron As Double            ' 0 = closed (pointing down), 1 = open (pointing up)
    Private _chevronTarget As Double
    Private ReadOnly _chevronTimer As New Timer With {.Interval = 15}

    Public Event SelectedIndexChanged As EventHandler

    Public Sub New()
        SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or
                 ControlStyles.ResizeRedraw Or ControlStyles.UserPaint Or ControlStyles.SupportsTransparentBackColor, True)
        BackColor = Color.Transparent
        _combo = New InnerComboBox(Me) With {
            .DropDownStyle = ComboBoxStyle.DropDownList, .FlatStyle = FlatStyle.Flat, .Font = Theme.FontInput,
            .BackColor = Theme.Card, .ForeColor = Theme.Ink, .IntegralHeight = False,
            .DrawMode = DrawMode.OwnerDrawFixed, .ItemHeight = 24
        }
        Controls.Add(_combo)
        Size = New Size(220, BoxHeight + Ring * 2)
        Margin = New Padding(0, 0, 8, 0)
        Cursor = Cursors.Hand
        AddHandler _combo.DrawItem, AddressOf Combo_DrawItem
        AddHandler _combo.GotFocus, Sub(s, e) Invalidate()
        AddHandler _combo.LostFocus,
            Sub(s, e)
                ClosePopup()
                If _searchable Then SnapToItem()
                Invalidate()
            End Sub
        AddHandler _combo.SelectedIndexChanged, Sub(s, e) RaiseEvent SelectedIndexChanged(Me, EventArgs.Empty)
        AddHandler _combo.KeyDown, AddressOf Combo_KeyDown
        AddHandler _combo.TextChanged, AddressOf Combo_TextChanged
        AddHandler _combo.MouseDown,
            Sub(s, e)
                ' Searchable: clicking the text opens the whole list (the click still places the caret).
                If _searchable AndAlso e.Button = MouseButtons.Left AndAlso Not IsDroppedDown Then OpenPopup(Nothing)
            End Sub
        AddHandler _combo.MouseEnter, Sub(s, e) SetHover(True)
        AddHandler _combo.MouseLeave, Sub(s, e) SetHover(ClientRectangle.Contains(PointToClient(MousePosition)))
        AddHandler _chevronTimer.Tick, AddressOf AnimateChevron
        UpdatePlaceholder()
    End Sub

#Region "Properties"

    ''' <summary>The inner ComboBox (items, text). Its own drop-down never opens: the themed list replaces it.</summary>
    <Browsable(False)>
    Public ReadOnly Property ComboBox As ComboBox
        Get
            Return _combo
        End Get
    End Property

    <Browsable(False)>
    Public ReadOnly Property Items As ComboBox.ObjectCollection
        Get
            Return _combo.Items
        End Get
    End Property

    <Browsable(False), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)>
    Public Property SelectedIndex As Integer
        Get
            Return _combo.SelectedIndex
        End Get
        Set(value As Integer)
            _combo.SelectedIndex = value
        End Set
    End Property

    <Browsable(False), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)>
    Public Property SelectedItem As Object
        Get
            Return _combo.SelectedItem
        End Get
        Set(value As Object)
            _combo.SelectedItem = value
        End Set
    End Property

    ''' <summary>True: the user can type; the list filters to the items containing the typed text (product pickers).</summary>
    <Category("Behavior"), DefaultValue(False)>
    Public Property Searchable As Boolean
        Get
            Return _searchable
        End Get
        Set(value As Boolean)
            _searchable = value
            _combo.DropDownStyle = If(value, ComboBoxStyle.DropDown, ComboBoxStyle.DropDownList)
            _combo.AutoCompleteMode = AutoCompleteMode.None
            Cursor = If(value, Cursors.IBeam, Cursors.Hand)
            UpdatePlaceholder()
            PerformLayout()
        End Set
    End Property

    ''' <summary>Grey hint shown while nothing is picked. Empty = "Select…" / "Type to search…".</summary>
    <Category("Appearance"), DefaultValue("")>
    Public Property PlaceholderText As String
        Get
            Return _placeholder
        End Get
        Set(value As String)
            _placeholder = If(value, "")
            UpdatePlaceholder()
        End Set
    End Property

    <Browsable(False)>
    Public ReadOnly Property IsDroppedDown As Boolean
        Get
            Return _popup IsNot Nothing AndAlso _popup.Visible
        End Get
    End Property

    Private ReadOnly Property EffectivePlaceholder As String
        Get
            If _placeholder.Length > 0 Then Return _placeholder
            Return If(_searchable, "Type to search…", "Select…")
        End Get
    End Property

#End Region

#Region "Items"

    ''' <summary>Replaces the items and selects <paramref name="selectIndex"/> (-1 = none).</summary>
    Public Sub SetItems(items As IEnumerable, Optional selectIndex As Integer = 0)
        ClosePopup()
        _suppressFilter += 1
        Try
            _combo.BeginUpdate()
            Try
                _combo.Items.Clear()
                If items IsNot Nothing Then
                    For Each item In items
                        _combo.Items.Add(item)
                    Next
                End If
            Finally
                _combo.EndUpdate()
            End Try
            _combo.SelectedIndex = If(selectIndex < _combo.Items.Count, selectIndex, -1)
        Finally
            _suppressFilter -= 1
        End Try
    End Sub

    ''' <summary>Selects the first item for which <paramref name="match"/> is True. Returns False when none matches.</summary>
    Public Function SelectWhere(match As Func(Of Object, Boolean)) As Boolean
        For i = 0 To _combo.Items.Count - 1
            If match(_combo.Items(i)) Then
                _suppressFilter += 1
                Try
                    _combo.SelectedIndex = i
                Finally
                    _suppressFilter -= 1
                End Try
                Return True
            End If
        Next
        Return False
    End Function

    ''' <summary>In searchable mode: when the typed text names an item exactly, select it; otherwise clear the selection.</summary>
    Private Sub SnapToItem()
        If _combo.SelectedIndex >= 0 AndAlso String.Equals(_combo.GetItemText(_combo.SelectedItem), _combo.Text, StringComparison.OrdinalIgnoreCase) Then Return
        Dim typed = _combo.Text.Trim()
        _suppressFilter += 1
        Try
            For i = 0 To _combo.Items.Count - 1
                If String.Equals(_combo.GetItemText(_combo.Items(i)), typed, StringComparison.OrdinalIgnoreCase) Then
                    _combo.SelectedIndex = i
                    Return
                End If
            Next
            If typed.Length = 0 Then _combo.SelectedIndex = -1
        Finally
            _suppressFilter -= 1
        End Try
    End Sub

    Private Sub UpdatePlaceholder()
        ' The inner box can create its handle inside its own With-initializer, before _combo is assigned.
        If _combo Is Nothing Then Return
        If _searchable AndAlso _combo.IsHandleCreated Then
            NativeMethods.SendMessage(_combo.Handle, NativeMethods.CB_SETCUEBANNER, IntPtr.Zero, EffectivePlaceholder)
        End If
        _combo.Invalidate()
    End Sub

#End Region

#Region "The list"

    ''' <summary>
    ''' Opens (or refreshes) the list. <paramref name="filter"/> Nothing = every item, the selected one highlighted;
    ''' text = only the items that contain it, those starting with it first.
    ''' </summary>
    Private Sub OpenPopup(filter As String)
        If Not Enabled OrElse Not Visible OrElse Not IsHandleCreated Then Return
        Dim form = FindForm()
        If form Is Nothing Then Return
        If _popup Is Nothing Then
            _popup = New DropDownPopup()
            AddHandler _popup.Picked, Sub(s, index) Commit(index)
        End If

        Dim all As New List(Of PopupEntry)
        For i = 0 To _combo.Items.Count - 1
            all.Add(New PopupEntry(i, _combo.GetItemText(_combo.Items(i))))
        Next
        Dim f = If(filter, "").Trim()
        _filtering = f.Length > 0
        Dim entries = all
        If _filtering Then
            entries = all.Where(Function(x) x.Text.IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0) _
                         .OrderBy(Function(x) If(x.Text.StartsWith(f, StringComparison.OrdinalIgnoreCase), 0, 1)) _
                         .ThenBy(Function(x) x.Index).ToList()
        End If
        Dim empty = If(_filtering, "No matches for """ & f & """", "No items to choose from")
        _popup.SetContent(entries, _combo.SelectedIndex, If(_filtering, f, Nothing), empty)
        _popup.Open(RectangleToScreen(BoxRect), form)

        If _hookedForm Is Nothing Then
            _hookedForm = form
            AddHandler form.Deactivate, AddressOf Form_Changed
            AddHandler form.Move, AddressOf Form_Changed
            AddHandler form.Resize, AddressOf Form_Changed
            Application.AddMessageFilter(Me)
        End If
        SetChevron(open:=True)
    End Sub

    Private Sub Form_Changed(sender As Object, e As EventArgs)
        ClosePopup()
    End Sub

    Public Sub ClosePopup()
        If _popup IsNot Nothing Then _popup.CloseList()
        _filtering = False
        If _hookedForm IsNot Nothing Then
            RemoveHandler _hookedForm.Deactivate, AddressOf Form_Changed
            RemoveHandler _hookedForm.Move, AddressOf Form_Changed
            RemoveHandler _hookedForm.Resize, AddressOf Form_Changed
            Application.RemoveMessageFilter(Me)
            _hookedForm = Nothing
        End If
        SetChevron(open:=False)
    End Sub

    Private Sub TogglePopup()
        If IsDroppedDown Then ClosePopup() Else OpenPopup(Nothing)
    End Sub

    ''' <summary>Picks item <paramref name="index"/>, closes the list and puts its text in the box.</summary>
    Private Sub Commit(index As Integer)
        ClosePopup()
        If index < 0 OrElse index >= _combo.Items.Count Then Return
        _suppressFilter += 1
        Try
            If _combo.SelectedIndex <> index Then _combo.SelectedIndex = index
            If _searchable Then
                ' Typing may have changed the text without changing the selection: put the item's text back.
                _combo.Text = _combo.GetItemText(_combo.Items(index))
                _combo.SelectionStart = _combo.Text.Length
                _combo.SelectionLength = 0
            End If
        Finally
            _suppressFilter -= 1
        End Try
        If Not _combo.Focused Then _combo.Focus()
    End Sub

    ''' <summary>Enter: pick the highlighted row (the Enter then still reaches the form, e.g. to move to the next field).</summary>
    Friend Sub CommitHighlighted()
        If _popup Is Nothing Then Return
        Dim index = _popup.HighlightedItem
        If index >= 0 Then Commit(index) Else ClosePopup()
    End Sub

    ''' <summary>A click anywhere outside the box and the list closes it.</summary>
    Public Function PreFilterMessage(ByRef m As Message) As Boolean Implements IMessageFilter.PreFilterMessage
        Select Case m.Msg
            Case NativeMethods.WM_LBUTTONDOWN, NativeMethods.WM_RBUTTONDOWN, NativeMethods.WM_MBUTTONDOWN,
                 NativeMethods.WM_NCLBUTTONDOWN, NativeMethods.WM_NCRBUTTONDOWN
                If IsDroppedDown Then
                    Dim pt = MousePosition
                    If Not _popup.Bounds.Contains(pt) AndAlso Not RectangleToScreen(ClientRectangle).Contains(pt) Then ClosePopup()
                End If
        End Select
        Return False
    End Function

    ''' <summary>Mouse wheel over the open box scrolls the list (the combo has the focus, so it gets the wheel).</summary>
    Friend Function HandleWheel(delta As Integer) As Boolean
        If Not IsDroppedDown Then Return False
        _popup.ScrollBy(-Math.Sign(delta) * DropDownPopup.RowHeight * 2)
        Return True
    End Function

    Friend Sub OnInnerClicked()
        If Not _combo.Focused Then _combo.Focus()
        TogglePopup()
    End Sub

#End Region

#Region "Keyboard"

    Private Sub Combo_KeyDown(sender As Object, e As KeyEventArgs)
        Dim open = IsDroppedDown
        If e.KeyCode = Keys.F4 OrElse (e.Alt AndAlso (e.KeyCode = Keys.Down OrElse e.KeyCode = Keys.Up)) Then
            Swallow(e)
            TogglePopup()
            Return
        End If
        If open Then
            Select Case e.KeyCode
                Case Keys.Down : Swallow(e) : _popup.MoveHighlight(1) : Return
                Case Keys.Up : Swallow(e) : _popup.MoveHighlight(-1) : Return
                Case Keys.PageDown : Swallow(e) : _popup.MoveHighlight(_popup.PageRows) : Return
                Case Keys.PageUp : Swallow(e) : _popup.MoveHighlight(-_popup.PageRows) : Return
                Case Keys.Home, Keys.End
                    If Not _searchable Then
                        Swallow(e)
                        _popup.MoveToEdge(e.KeyCode = Keys.End)
                        Return
                    End If
                Case Keys.Space
                    If Not _searchable Then
                        Swallow(e)
                        CommitHighlighted()
                        Return
                    End If
            End Select
        Else
            If (e.KeyCode = Keys.Space AndAlso Not _searchable) OrElse (e.KeyCode = Keys.Down AndAlso _searchable) Then
                Swallow(e)
                OpenPopup(Nothing)
                Return
            End If
        End If
        OnKeyDown(e)    ' let the page see the rest (Enter to move on, Del …)
    End Sub

    Private Shared Sub Swallow(e As KeyEventArgs)
        e.Handled = True
        e.SuppressKeyPress = True
    End Sub

    Private Sub Combo_TextChanged(sender As Object, e As EventArgs)
        If Not _searchable OrElse _suppressFilter > 0 OrElse Not _combo.Focused Then Return
        OpenPopup(_combo.Text)
    End Sub

#End Region

#Region "Painting and layout"

    Private Sub SetHover(value As Boolean)
        If _hover = value Then Return
        _hover = value
        Invalidate()
    End Sub

    Protected Overrides Sub OnMouseEnter(e As EventArgs)
        MyBase.OnMouseEnter(e)
        SetHover(True)
    End Sub

    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        MyBase.OnMouseLeave(e)
        SetHover(_combo.ClientRectangle.Contains(_combo.PointToClient(MousePosition)))
    End Sub

    Private Sub SetChevron(open As Boolean)
        _chevronTarget = If(open, 1.0, 0.0)
        If _chevron <> _chevronTarget Then _chevronTimer.Start()
        Invalidate()
    End Sub

    Private Sub AnimateChevron(sender As Object, e As EventArgs)
        _chevron += (_chevronTarget - _chevron) * 0.32
        If Math.Abs(_chevronTarget - _chevron) < 0.02 Then
            _chevron = _chevronTarget
            _chevronTimer.Stop()
        End If
        Invalidate(New Rectangle(Width - ChevronArea - Ring - 4, 0, ChevronArea + Ring + 4, Height))
    End Sub

    ''' <summary>The edit part: the selected item's text (or the grey placeholder), never the Windows blue highlight.</summary>
    Private Sub Combo_DrawItem(sender As Object, e As DrawItemEventArgs)
        Dim back = If(_combo.Enabled, Theme.Card, Theme.HoverFill)
        Using b As New SolidBrush(back)
            e.Graphics.FillRectangle(b, e.Bounds)
        End Using
        Dim isEmpty = e.Index < 0 OrElse e.Index >= _combo.Items.Count
        Dim text = If(isEmpty, EffectivePlaceholder, _combo.GetItemText(_combo.Items(e.Index)))
        Dim color = If(isEmpty OrElse Not _combo.Enabled, Theme.Muted, Theme.Ink)
        TextRenderer.DrawText(e.Graphics, text, _combo.Font, e.Bounds, color,
                              TextFormatFlags.VerticalCenter Or TextFormatFlags.Left Or TextFormatFlags.SingleLine Or
                              TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix Or TextFormatFlags.NoPadding)
    End Sub

    Public Sub ApplyTheme(p As ModulePalette) Implements IThemeable.ApplyTheme
        Invalidate()
    End Sub

    Protected Overrides Sub OnGotFocus(e As EventArgs)
        MyBase.OnGotFocus(e)
        _combo.Focus()
    End Sub

    ''' <summary>Clicks on the box around the text (and on the chevron) open the list.</summary>
    Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
        MyBase.OnMouseDown(e)
        If e.Button = MouseButtons.Left Then OnInnerClicked()
    End Sub

    Protected Overrides Sub OnEnabledChanged(e As EventArgs)
        MyBase.OnEnabledChanged(e)
        If Not Enabled Then ClosePopup()
        _combo.Enabled = Enabled
        _combo.BackColor = If(Enabled, Theme.Card, Theme.HoverFill)
        Invalidate()
    End Sub

    Protected Overrides Sub OnVisibleChanged(e As EventArgs)
        MyBase.OnVisibleChanged(e)
        If Not Visible Then ClosePopup()
    End Sub

    Private ReadOnly Property BoxRect As Rectangle
        Get
            Return New Rectangle(Ring, Ring, Math.Max(0, Width - Ring * 2 - 1), Math.Max(0, Height - Ring * 2 - 1))
        End Get
    End Property

    Protected Overrides Sub OnLayout(e As LayoutEventArgs)
        MyBase.OnLayout(e)
        If _combo Is Nothing Then Return
        Dim box = BoxRect
        Dim h = _combo.Height
        ' The Windows arrow button is cut off by the region; the painted chevron replaces it.
        Dim button = SystemInformation.VerticalScrollBarWidth + 2
        Dim w = Math.Max(20, box.Width - 12 - ChevronArea + button)
        _combo.SetBounds(box.X + 12, box.Y + (box.Height - h) \ 2, w, h)
        Dim old = _combo.Region
        _combo.Region = New Region(New Rectangle(1, 1, Math.Max(1, w - button - 2), Math.Max(1, h - 2)))
        If old IsNot Nothing Then old.Dispose()
    End Sub

    Protected Overrides Sub OnResize(e As EventArgs)
        MyBase.OnResize(e)
        ClosePopup()
        PerformLayout()
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g = e.Graphics
        g.Clear(UiHelpers.EffectiveBackColor(Me))
        g.SmoothingMode = SmoothingMode.AntiAlias
        Dim p = Theme.Current
        Dim box = BoxRect
        Dim boxF As New RectangleF(box.X + 0.5F, box.Y + 0.5F, box.Width - 1.0F, box.Height - 1.0F)
        Dim focused = _combo.Focused OrElse IsDroppedDown
        Dim lit = focused OrElse (_hover AndAlso Enabled)

        If focused Then
            Using ring = UiHelpers.RoundedRect(New RectangleF(boxF.X - 2.5F, boxF.Y - 2.5F, boxF.Width + 5, boxF.Height + 5), 12.5F),
                  pen As New Pen(Theme.WithAlpha(p.Accent, 45), 3.0F)
                g.DrawPath(pen, ring)
            End Using
        End If
        Using path = UiHelpers.RoundedRect(boxF, 10.0F)
            Using b As New SolidBrush(If(Enabled, Theme.Card, Theme.HoverFill))
                g.FillPath(b, path)
            End Using
            Dim border = If(focused, p.Accent, If(_hover AndAlso Enabled, p.HoverBorder, Theme.BorderStrong))
            Using pen As New Pen(border, If(focused, 1.5F, 1.0F))
                g.DrawPath(pen, path)
            End Using
        End Using

        ' Chevron: a "v" that turns into a "^" as the list opens.
        Dim cx = box.Right - ChevronArea / 2.0F - 2
        Dim cy = box.Y + box.Height / 2.0F
        Dim state = g.Save()
        g.TranslateTransform(cx, cy)
        g.RotateTransform(CSng(180.0 * _chevron))
        Dim chevronColor = If(Not Enabled, Theme.BorderStrong, If(lit, p.Accent, Theme.Muted))
        Using pen As New Pen(chevronColor, 1.8F) With {.StartCap = LineCap.Round, .EndCap = LineCap.Round, .LineJoin = LineJoin.Round}
            g.DrawLines(pen, {New PointF(-4.5F, -2.0F), New PointF(0.0F, 2.5F), New PointF(4.5F, -2.0F)})
        End Using
        g.Restore(state)
    End Sub

#End Region

    Protected Overrides Sub OnHandleDestroyed(e As EventArgs)
        ClosePopup()
        MyBase.OnHandleDestroyed(e)
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then
            ClosePopup()
            _chevronTimer.Stop()
            _chevronTimer.Dispose()
            If _popup IsNot Nothing Then _popup.Dispose()
        End If
        MyBase.Dispose(disposing)
    End Sub

    ''' <summary>
    ''' The real ComboBox inside. It never opens its own (Windows) list: clicks, F4 and CB_SHOWDROPDOWN open the themed
    ''' list instead, the wheel scrolls it, and Esc / Enter go to it while it is open.
    ''' </summary>
    Private NotInheritable Class InnerComboBox
        Inherits ComboBox

        Private ReadOnly _owner As ModernComboBox

        Public Sub New(owner As ModernComboBox)
            _owner = owner
        End Sub

        Protected Overrides Sub OnHandleCreated(e As EventArgs)
            MyBase.OnHandleCreated(e)
            _owner.UpdatePlaceholder()
        End Sub

        Protected Overrides Sub WndProc(ByRef m As Message)
            Select Case m.Msg
                Case NativeMethods.WM_LBUTTONDOWN, NativeMethods.WM_LBUTTONDBLCLK
                    ' A list-only box: the whole box opens the themed list. (A searchable box's text is a child
                    ' edit window, so its clicks never come here and place the caret as usual.)
                    If DropDownStyle = ComboBoxStyle.DropDownList Then
                        _owner.OnInnerClicked()
                        Return
                    End If
                Case NativeMethods.CB_SHOWDROPDOWN
                    If m.WParam <> IntPtr.Zero Then _owner.OpenPopup(Nothing)
                    m.Result = New IntPtr(1)
                    Return
                Case NativeMethods.WM_MOUSEWHEEL
                    Dim hi = CInt((m.WParam.ToInt64() >> 16) And &HFFFFL)
                    If hi > 32767 Then hi -= 65536
                    If _owner.HandleWheel(hi) Then Return
            End Select
            MyBase.WndProc(m)
        End Sub

        Protected Overrides Function ProcessDialogKey(keyData As Keys) As Boolean
            If _owner.IsDroppedDown Then
                Select Case keyData
                    Case Keys.Escape
                        _owner.ClosePopup()
                        Return True                 ' do not close the dialog
                    Case Keys.Enter
                        _owner.CommitHighlighted()
                        Return False                ' the page still sees Enter (e.g. move to the next field)
                    Case Keys.Tab, Keys.Tab Or Keys.Shift
                        _owner.ClosePopup()
                End Select
            End If
            Return MyBase.ProcessDialogKey(keyData)
        End Function
    End Class

End Class
