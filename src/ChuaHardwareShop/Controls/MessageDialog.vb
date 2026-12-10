Option Strict On
Option Explicit On

Imports System.Drawing.Drawing2D

''' <summary>What a <see cref="MessageDialog"/> is saying: picks its colour, icon and default title.</summary>
Public Enum MessageKind
    Info
    Success
    Warning
    [Error]
    ''' <summary>A Yes / No question.</summary>
    Question
    ''' <summary>A Yes / No question about something that cannot be undone (red Yes button).</summary>
    Danger
End Enum

''' <summary>
''' The app's message box (replaces the Windows MessageBox). A white card with a coloured top bar, an icon chip that
''' pops in with a ripple ring, title and message, optional "Show details" (errors) and pill buttons on a light footer.
''' It slides up and fades in over a dimmed owner window and fades out on close.
''' Keys: Enter = focused button, Esc = No / OK, Y / N on questions, Ctrl+C copies the text.
''' </summary>
Public NotInheritable Class MessageDialog
    Inherits BorderlessWindow

    Private Const DialogWidth As Integer = 480
    Private Const Pad As Integer = 28
    Private Const ChipSize As Integer = 52
    Private Const TextLeft As Integer = Pad + ChipSize + 18
    Private Const FooterHeight As Integer = 72
    Private Const TopBar As Integer = 4
    Private Const MaxMessageHeight As Integer = 340
    Private Const DetailsHeight As Integer = 110
    Private Const ShowMs As Double = 240.0
    Private Const PopMs As Double = 420.0
    Private Const RippleMs As Double = 900.0
    Private Const HideMs As Double = 130.0

    Private ReadOnly _kind As MessageKind
    Private ReadOnly _color As Color
    Private ReadOnly _title As String
    Private ReadOnly _message As String
    Private ReadOnly _details As String
    Private ReadOnly _isQuestion As Boolean
    Private ReadOnly _titleHeight As Integer
    Private ReadOnly _bodyHeight As Integer
    Private ReadOnly _messageBox As New Panel With {.BackColor = Theme.Card, .AutoScroll = False}
    Private ReadOnly _messageLabel As New Label With {.AutoSize = False, .Font = Theme.FontBody, .ForeColor = Theme.TextSecondary,
                                                      .BackColor = Theme.Card, .UseMnemonic = False}
    Private ReadOnly _detailsLink As New LinkLabel With {.Text = "Show details", .AutoSize = True, .Font = Theme.FontLabelSemibold,
                                                         .LinkBehavior = LinkBehavior.HoverUnderline, .BackColor = Theme.Card}
    Private ReadOnly _detailsBox As New TextBox With {.Multiline = True, .ReadOnly = True, .BorderStyle = BorderStyle.None,
                                                      .ScrollBars = ScrollBars.None, .Font = Theme.FontLabel, .ForeColor = Theme.TextSecondary,
                                                      .BackColor = Theme.Subtle, .Dock = DockStyle.Fill, .TabStop = False}
    Private ReadOnly _detailsHost As New Panel With {.BackColor = Theme.Subtle, .Padding = New Padding(12, 10, 8, 8), .Visible = False}
    Private ReadOnly _primary As New Button
    Private ReadOnly _secondary As New Button
    Private ReadOnly _timer As New Timer With {.Interval = 15}
    Private ReadOnly _clock As New Stopwatch()
    Private _targetTop As Integer
    Private _closing As Boolean
    Private _closeClock As New Stopwatch()
    Private _pendingResult As DialogResult = DialogResult.None
    Private _baseHeight As Integer
    Private _detailsOpen As Boolean
    Private _detailsAnimFrom As Integer
    Private _detailsAnimTo As Integer
    Private ReadOnly _detailsClock As New Stopwatch()

    Private Sub New(kind As MessageKind, title As String, message As String, details As String)
        _kind = kind
        _color = ColorFor(kind)
        _title = If(String.IsNullOrWhiteSpace(title), DefaultTitle(kind), title)
        _message = If(message, "")
        _details = If(String.IsNullOrWhiteSpace(details), Nothing, details)
        _isQuestion = kind = MessageKind.Question OrElse kind = MessageKind.Danger

        Resizable = False
        ShowInTaskbar = False
        StartPosition = FormStartPosition.Manual
        BackColor = Theme.Card
        KeyPreview = True
        Text = _title
        Opacity = 0

        ' Measure: title and message wrap in the text column; very long messages scroll.
        Dim textWidth = DialogWidth - TextLeft - Pad
        _titleHeight = TextRenderer.MeasureText(_title, Theme.FontCardTitle, New Size(textWidth, Integer.MaxValue),
                                                TextFormatFlags.WordBreak Or TextFormatFlags.NoPrefix).Height
        Dim msgHeight = If(_message.Length = 0, 0,
                           TextRenderer.MeasureText(_message, Theme.FontBody, New Size(textWidth, Integer.MaxValue),
                                                    TextFormatFlags.WordBreak Or TextFormatFlags.NoPrefix).Height + 4)
        Dim scrolls = msgHeight > MaxMessageHeight
        Dim shownMsg = Math.Min(msgHeight, MaxMessageHeight)
        Dim contentTop = TopBar + Pad - 4
        Dim textBlock = _titleHeight + If(msgHeight > 0, 8 + shownMsg, 0) + If(_details IsNot Nothing, 30, 0)
        _bodyHeight = Math.Max(ChipSize, textBlock)
        _baseHeight = contentTop + _bodyHeight + Pad - 4 + FooterHeight
        ClientSize = New Size(DialogWidth, _baseHeight)

        ' Message (a Label in a panel, so long text scrolls).
        Dim msgTop = contentTop + _titleHeight + 8
        _messageBox.SetBounds(TextLeft, msgTop, textWidth + If(scrolls, 4, 0), shownMsg)
        _messageBox.AutoScroll = scrolls
        _messageLabel.Text = _message
        _messageLabel.SetBounds(0, 0, textWidth - If(scrolls, SystemInformation.VerticalScrollBarWidth, 0), msgHeight)
        _messageBox.Controls.Add(_messageLabel)
        If msgHeight > 0 Then Controls.Add(_messageBox)

        ' Details (errors): a link that unfolds a read-only box.
        If _details IsNot Nothing Then
            _detailsLink.Location = New Point(TextLeft - 2, msgTop + shownMsg + If(msgHeight > 0, 8, 0))
            _detailsLink.LinkColor = _color
            _detailsLink.ActiveLinkColor = _color
            _detailsLink.VisitedLinkColor = _color
            _detailsBox.Text = _details
            If _details.Split(ControlChars.Lf).Length > 5 OrElse _details.Length > 400 Then _detailsBox.ScrollBars = ScrollBars.Vertical
            _detailsHost.Controls.Add(_detailsBox)
            _detailsHost.SetBounds(Pad, _baseHeight - FooterHeight - 6, DialogWidth - Pad * 2, DetailsHeight - 14)
            AddHandler _detailsLink.LinkClicked, Sub(s, e) ToggleDetails()
            Controls.Add(_detailsLink)
            Controls.Add(_detailsHost)
        End If

        ' Buttons: primary on the right, secondary (No) left of it.
        _primary.Text = If(_isQuestion, "Yes", "OK")
        _secondary.Text = "No"
        For Each b In {_primary, _secondary}
            b.Height = 40
            b.Width = Math.Max(104, TextRenderer.MeasureText(b.Text, Theme.FontBodySemibold).Width + 44)
            b.Anchor = AnchorStyles.Right Or AnchorStyles.Bottom
        Next
        UiHelpers.StyleSecondaryButton(_secondary)
        StylePrimary(_primary, _color)
        _primary.Location = New Point(DialogWidth - Pad - _primary.Width, _baseHeight - FooterHeight + (FooterHeight - 40) \ 2)
        _secondary.Location = New Point(_primary.Left - 10 - _secondary.Width, _primary.Top)
        _secondary.Visible = _isQuestion
        AddHandler _primary.Click, Sub(s, e) BeginClose(If(_isQuestion, DialogResult.Yes, DialogResult.OK))
        AddHandler _secondary.Click, Sub(s, e) BeginClose(DialogResult.No)
        Controls.Add(_primary)
        Controls.Add(_secondary)

        AddHandler _timer.Tick, AddressOf Animate
    End Sub

#Region "Showing"

    ''' <summary>
    ''' Shows the message over <paramref name="owner"/> (dimmed while it is open) and waits for an answer.
    ''' Returns OK, or Yes / No for <see cref="MessageKind.Question"/> and <see cref="MessageKind.Danger"/>.
    ''' </summary>
    Public Shared Function ShowMessage(owner As IWin32Window, kind As MessageKind, message As String,
                                          Optional title As String = Nothing, Optional details As String = Nothing) As DialogResult
        Dim ownerForm = TryCast(owner, Form)
        If ownerForm IsNot Nothing AndAlso (ownerForm.IsDisposed OrElse Not ownerForm.Visible OrElse
                                            ownerForm.WindowState = FormWindowState.Minimized) Then ownerForm = Nothing
        Using dlg As New MessageDialog(kind, title, message, details)
            dlg.PlaceOver(ownerForm)
            Dim overlay As DimOverlay = Nothing
            If ownerForm IsNot Nothing Then
                overlay = New DimOverlay(ownerForm)
                overlay.Show(ownerForm)
            End If
            Try
                Dim result = If(ownerForm Is Nothing, dlg.ShowDialog(), dlg.ShowDialog(ownerForm))
                If result = DialogResult.Cancel Then result = If(dlg._isQuestion, DialogResult.No, DialogResult.OK)
                Return result
            Finally
                If overlay IsNot Nothing Then
                    overlay.Close()
                    overlay.Dispose()
                End If
            End Try
        End Using
    End Function

    ''' <summary>Centres the dialog on the owner (slightly above the middle), else on the screen.</summary>
    Private Sub PlaceOver(ownerForm As Form)
        Dim area = If(ownerForm IsNot Nothing, ownerForm.Bounds, Screen.FromPoint(Cursor.Position).WorkingArea)
        Dim wa = Screen.FromRectangle(area).WorkingArea
        Dim x = area.X + (area.Width - Width) \ 2
        Dim y = area.Y + CInt((area.Height - Height) * 0.42)
        x = Math.Max(wa.Left, Math.Min(x, wa.Right - Width))
        y = Math.Max(wa.Top, Math.Min(y, wa.Bottom - Height))
        _targetTop = y
        Location = New Point(x, y + 18)
    End Sub

    Protected Overrides Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        ' Questions default to No (the safe answer, as the Windows box did); messages to OK.
        If _isQuestion Then _secondary.Focus() Else _primary.Focus()
        _clock.Restart()
        _timer.Start()
    End Sub

#End Region

#Region "Animation"

    Private Shared Function EaseOutCubic(t As Double) As Double
        Return 1.0 - Math.Pow(1.0 - t, 3)
    End Function

    ''' <summary>Overshoots a little before settling (the icon "pop").</summary>
    Private Shared Function EaseOutBack(t As Double) As Double
        Const c1 As Double = 1.9
        Const c3 As Double = c1 + 1.0
        Return 1.0 + c3 * Math.Pow(t - 1.0, 3) + c1 * Math.Pow(t - 1.0, 2)
    End Function

    Private Sub Animate(sender As Object, e As EventArgs)
        Dim ms = _clock.Elapsed.TotalMilliseconds
        If _closing Then
            Dim t = Math.Min(1.0, _closeClock.Elapsed.TotalMilliseconds / HideMs)
            Opacity = 1.0 - t
            Top = _targetTop + CInt(8 * t)
            If t >= 1.0 Then
                _timer.Stop()
                DialogResult = _pendingResult
            End If
            Return
        End If

        Dim show = Math.Min(1.0, ms / ShowMs)
        Dim eased = EaseOutCubic(show)
        Opacity = eased
        Top = _targetTop + CInt(18 * (1.0 - eased))

        If _detailsClock.IsRunning Then
            Dim dt = Math.Min(1.0, _detailsClock.Elapsed.TotalMilliseconds / 200.0)
            ClientSize = New Size(DialogWidth, _detailsAnimFrom + CInt((_detailsAnimTo - _detailsAnimFrom) * EaseOutCubic(dt)))
            If dt >= 1.0 Then _detailsClock.Reset()
        End If

        Invalidate(New Rectangle(0, 0, TextLeft, TopBar + Pad + ChipSize + 30))
        If ms > RippleMs AndAlso Not _detailsClock.IsRunning Then _timer.Stop()
    End Sub

    ''' <summary>Fades out, then closes with <paramref name="result"/>.</summary>
    Private Sub BeginClose(result As DialogResult)
        If _closing Then Return
        _closing = True
        _pendingResult = result
        _primary.Enabled = False
        _secondary.Enabled = False
        _closeClock.Restart()
        _timer.Start()
    End Sub

    Private Sub ToggleDetails()
        _detailsOpen = Not _detailsOpen
        _detailsLink.Text = If(_detailsOpen, "Hide details", "Show details")
        _detailsAnimFrom = ClientSize.Height
        _detailsAnimTo = _baseHeight + If(_detailsOpen, DetailsHeight, 0)
        ' The footer and buttons move down with the window bottom.
        _detailsHost.Top = _baseHeight - FooterHeight - 6
        _detailsHost.Visible = _detailsOpen
        For Each b In {_primary, _secondary}
            b.Anchor = AnchorStyles.Right Or AnchorStyles.Bottom
        Next
        _detailsClock.Restart()
        _timer.Start()
    End Sub

    Protected Overrides Sub OnResize(e As EventArgs)
        MyBase.OnResize(e)
        Invalidate()
    End Sub

#End Region

#Region "Keys"

    Protected Overrides Function ProcessDialogKey(keyData As Keys) As Boolean
        If keyData = Keys.Escape Then
            BeginClose(If(_isQuestion, DialogResult.No, DialogResult.OK))
            Return True
        End If
        Return MyBase.ProcessDialogKey(keyData)
    End Function

    Protected Overrides Sub OnKeyDown(e As KeyEventArgs)
        MyBase.OnKeyDown(e)
        If e.Control AndAlso e.KeyCode = Keys.C Then
            Try
                Clipboard.SetText(_title & Environment.NewLine & Environment.NewLine & _message &
                                  If(_details Is Nothing, "", Environment.NewLine & Environment.NewLine & _details))
            Catch ex As Runtime.InteropServices.ExternalException
                ' The clipboard is busy; nothing to do.
            End Try
            e.Handled = True
        ElseIf _isQuestion AndAlso e.KeyCode = Keys.Y Then
            BeginClose(DialogResult.Yes)
        ElseIf _isQuestion AndAlso e.KeyCode = Keys.N Then
            BeginClose(DialogResult.No)
        End If
    End Sub

#End Region

#Region "Painting"

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g = e.Graphics
        g.Clear(Theme.Card)
        g.SmoothingMode = SmoothingMode.AntiAlias
        Dim w = ClientSize.Width
        Dim h = ClientSize.Height
        Dim ms = _clock.Elapsed.TotalMilliseconds

        ' Coloured top bar, with a soft fade into the card.
        Using b As New SolidBrush(_color)
            g.FillRectangle(b, 0, 0, w, TopBar)
        End Using
        Using lg As New LinearGradientBrush(New Rectangle(0, TopBar, w, 40), Theme.WithAlpha(_color, 18), Theme.WithAlpha(_color, 0), LinearGradientMode.Vertical)
            g.FillRectangle(lg, 0, TopBar, w, 40)
        End Using

        ' Icon chip: pops in, with one ripple ring.
        Dim contentTop = TopBar + Pad - 4
        Dim center As New PointF(Pad + ChipSize / 2.0F, contentTop + ChipSize / 2.0F)
        Dim pop = If(_clock.IsRunning, EaseOutBack(Math.Min(1.0, ms / PopMs)), 1.0)
        Dim r = CSng(ChipSize / 2.0 * Math.Max(0.0, pop))
        Dim ripple = Math.Min(1.0, ms / RippleMs)
        If _clock.IsRunning AndAlso ripple < 1.0 Then
            Dim rr = CSng(ChipSize / 2.0 + 14.0 * EaseOutCubic(ripple))
            Using pen As New Pen(Theme.WithAlpha(_color, CInt(110 * (1.0 - ripple))), 2.0F)
                g.DrawEllipse(pen, center.X - rr, center.Y - rr, rr * 2, rr * 2)
            End Using
        End If
        If r > 1 Then
            Using b As New SolidBrush(Theme.Blend(_color, Color.White, 0.86))
                g.FillEllipse(b, center.X - r, center.Y - r, r * 2, r * 2)
            End Using
            Using pen As New Pen(Theme.WithAlpha(_color, 40), 1.0F)
                g.DrawEllipse(pen, center.X - r, center.Y - r, r * 2, r * 2)
            End Using
            Dim glyphSize = CSng(Math.Max(4.0, 17.0 * pop))
            g.SmoothingMode = SmoothingMode.None
            Icons.Draw(g, GlyphFor(_kind), New Rectangle(CInt(center.X - r), CInt(center.Y - r), CInt(r * 2), CInt(r * 2)), _color, glyphSize)
            g.SmoothingMode = SmoothingMode.AntiAlias
        End If

        ' Title.
        TextRenderer.DrawText(g, _title, Theme.FontCardTitle, New Rectangle(TextLeft, contentTop, w - TextLeft - Pad, _titleHeight + 2), Theme.Ink,
                              TextFormatFlags.WordBreak Or TextFormatFlags.NoPrefix Or TextFormatFlags.Left)

        ' Footer strip.
        Dim footerTop = h - FooterHeight
        Using b As New SolidBrush(Theme.HoverFill)
            g.FillRectangle(b, 0, footerTop, w, FooterHeight)
        End Using
        Using pen As New Pen(Theme.Border)
            g.DrawLine(pen, 0, footerTop, w, footerTop)
        End Using
        If _isQuestion Then
            TextRenderer.DrawText(g, "Y / N", Theme.FontCaption, New Rectangle(Pad, footerTop, 80, FooterHeight), Theme.Muted,
                                  TextFormatFlags.VerticalCenter Or TextFormatFlags.Left Or TextFormatFlags.NoPrefix)
        End If

        ' 1 px frame (the window has no border).
        g.SmoothingMode = SmoothingMode.None
        Using pen As New Pen(Theme.BorderStrong)
            g.DrawRectangle(pen, 0, 0, w - 1, h - 1)
        End Using
    End Sub

#End Region

#Region "Kinds"

    Private Shared Function ColorFor(kind As MessageKind) As Color
        Select Case kind
            Case MessageKind.Success : Return Theme.FromHex("#16A34A")
            Case MessageKind.Warning : Return Theme.FromHex("#D97706")
            Case MessageKind.Error, MessageKind.Danger : Return Theme.FromHex("#DC2626")
            Case Else : Return Theme.Current.Accent
        End Select
    End Function

    Private Shared Function GlyphFor(kind As MessageKind) As String
        Select Case kind
            Case MessageKind.Success : Return Icons.Check
            Case MessageKind.Warning, MessageKind.Danger : Return Icons.Warning
            Case MessageKind.Error : Return Icons.Cancel
            Case MessageKind.Question : Return Icons.Question
            Case Else : Return Icons.Info
        End Select
    End Function

    Private Shared Function DefaultTitle(kind As MessageKind) As String
        Select Case kind
            Case MessageKind.Success : Return "Done"
            Case MessageKind.Warning : Return "Please check this"
            Case MessageKind.Error : Return "Something went wrong"
            Case MessageKind.Question : Return "Please confirm"
            Case MessageKind.Danger : Return "Are you sure?"
            Case Else : Return "For your information"
        End Select
    End Function

    ''' <summary>A filled pill in <paramref name="c"/> (darker on hover / press), white text.</summary>
    Private Shared Sub StylePrimary(btn As Button, c As Color)
        btn.FlatStyle = FlatStyle.Flat
        btn.FlatAppearance.BorderSize = 0
        btn.UseVisualStyleBackColor = False
        btn.Font = Theme.FontBodySemibold
        btn.Cursor = Cursors.Hand
        Dim hover = False, pressed = False
        AddHandler btn.MouseEnter, Sub(s, e)
                                       hover = True
                                       btn.Invalidate()
                                   End Sub
        AddHandler btn.MouseLeave, Sub(s, e)
                                       hover = False
                                       pressed = False
                                       btn.Invalidate()
                                   End Sub
        AddHandler btn.MouseDown, Sub(s, e)
                                      pressed = True
                                      btn.Invalidate()
                                  End Sub
        AddHandler btn.MouseUp, Sub(s, e)
                                    pressed = False
                                    btn.Invalidate()
                                End Sub
        AddHandler btn.Paint,
            Sub(s, e)
                Dim g = e.Graphics
                g.Clear(UiHelpers.EffectiveBackColor(btn.Parent))
                g.SmoothingMode = SmoothingMode.AntiAlias
                Dim fill = If(Not btn.Enabled, Theme.Blend(c, Color.White, 0.4),
                              If(pressed, Theme.Blend(c, Color.Black, 0.18), If(hover, Theme.Blend(c, Color.Black, 0.1), c)))
                Dim rect As New RectangleF(0.5F, 0.5F, btn.Width - 1.0F, btn.Height - 1.0F)
                Using path = UiHelpers.RoundedRect(rect, 8.0F), b As New SolidBrush(fill)
                    g.FillPath(b, path)
                End Using
                If btn.Focused AndAlso btn.Enabled Then
                    Using ring = UiHelpers.RoundedRect(New RectangleF(1.5F, 1.5F, btn.Width - 3.0F, btn.Height - 3.0F), 7.0F),
                          pen As New Pen(Theme.WithAlpha(Color.White, 160), 1.5F)
                        g.DrawPath(pen, ring)
                    End Using
                End If
                TextRenderer.DrawText(g, btn.Text, btn.Font, New Rectangle(0, 0, btn.Width, btn.Height), Color.White,
                                      TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.SingleLine Or TextFormatFlags.NoPrefix)
            End Sub
    End Sub

#End Region

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then
            _timer.Stop()
            _timer.Dispose()
        End If
        MyBase.Dispose(disposing)
    End Sub

    ''' <summary>A dark, half-transparent sheet over the owner window while the message is open. Fades in.</summary>
    Private NotInheritable Class DimOverlay
        Inherits Form

        Private Const TargetOpacity As Double = 0.32
        Private ReadOnly _timer As New Timer With {.Interval = 15}
        Private ReadOnly _clock As New Stopwatch()

        Public Sub New(owner As Form)
            FormBorderStyle = FormBorderStyle.None
            ShowInTaskbar = False
            StartPosition = FormStartPosition.Manual
            BackColor = Theme.Ink
            Opacity = 0
            Bounds = owner.Bounds
            AddHandler _timer.Tick,
                Sub(s, e)
                    Dim t = Math.Min(1.0, _clock.Elapsed.TotalMilliseconds / 180.0)
                    Opacity = TargetOpacity * t
                    If t >= 1.0 Then _timer.Stop()
                End Sub
        End Sub

        Protected Overrides ReadOnly Property ShowWithoutActivation As Boolean
            Get
                Return True
            End Get
        End Property

        Protected Overrides ReadOnly Property CreateParams As CreateParams
            Get
                Dim cp = MyBase.CreateParams
                cp.ExStyle = cp.ExStyle Or NativeMethods.WS_EX_TOOLWINDOW Or NativeMethods.WS_EX_NOACTIVATE
                Return cp
            End Get
        End Property

        Protected Overrides Sub OnHandleCreated(e As EventArgs)
            MyBase.OnHandleCreated(e)
            Dim pref = NativeMethods.DWMWCP_ROUND
            Try
                NativeMethods.DwmSetWindowAttribute(Handle, NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE, pref, 4)
            Catch ex As DllNotFoundException
            Catch ex As EntryPointNotFoundException
            End Try
        End Sub

        Protected Overrides Sub OnShown(e As EventArgs)
            MyBase.OnShown(e)
            _clock.Restart()
            _timer.Start()
        End Sub

        Protected Overrides Sub WndProc(ByRef m As Message)
            If m.Msg = NativeMethods.WM_MOUSEACTIVATE Then
                m.Result = New IntPtr(NativeMethods.MA_NOACTIVATE)
                Return
            End If
            MyBase.WndProc(m)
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
