Option Strict On
Option Explicit On

Imports System.Drawing.Drawing2D

''' <summary>
''' Sign-in window (940×580, borderless, Admin colors). Left: animated brand panel (drifting
''' glows, rotating headlines, floating wrench). Right: the sign-in card, which slides in and
''' shakes on a wrong password. After 5 wrong tries the username is locked for a minute and a
''' countdown is shown.
''' </summary>
Public Class frmLogin
    Inherits BorderlessWindow

    Private ReadOnly _auth As New AuthService()
    Private ReadOnly _brand As New Panel With {.Dock = DockStyle.Left, .Width = 400, .BackColor = Theme.FromHex("#EEF0FF")}
    Private ReadOnly _right As New Panel With {.Dock = DockStyle.Fill}
    Private ReadOnly _card As New ShadowPanel With {.HoverEnabled = False, .Padding = New Padding(28, 26, 28, 24)}
    Private ReadOnly _txtUser As New ModernTextBox With {.Icon = Icons.Contact, .PlaceholderText = "Username", .MaxLength = 50}
    Private ReadOnly _txtPass As New ModernTextBox With {.Icon = Icons.Lock, .PlaceholderText = "Password", .IsPassword = True, .MaxLength = 100}
    Private ReadOnly _lblCaps As New Label With {.Text = "Caps Lock is on", .AutoSize = False, .Visible = False, .UseMnemonic = False}
    Private ReadOnly _lblError As New Label With {.AutoSize = False, .UseMnemonic = False}
    Private ReadOnly _btnSignIn As New GradientButton With {.Text = "Sign in"}
    Private ReadOnly _btnMin As New IconButton With {.Glyph = Icons.WindowMinimize, .GlyphSize = 9.0F, .Size = New Size(44, 32), .ToolTipText = "Minimize"}
    Private ReadOnly _btnClose As New IconButton With {.Glyph = Icons.WindowClose, .GlyphSize = 9.0F, .Size = New Size(44, 32),
                                                        .ButtonStyle = IconButtonStyle.WindowClose, .ToolTipText = "Close"}
    Private ReadOnly _lockTimer As New Timer With {.Interval = 1000}
    Private _lockedUser As String = ""
    Private _storeLine1 As String = ""
    Private _storeLine2 As String = ""
    Private _busy As Boolean

    ''' <summary>True after a successful sign-in (the session is started).</summary>
    Public Property LoginSucceeded As Boolean

    ''' <summary>True when the user signed in with a seeded default password.</summary>
    Public Property UsesDefaultPassword As Boolean

    Public Sub New()
        Theme.Apply(AppModule.Admin, Nothing)
        Text = UiHelpers.AppTitle & " – Sign in"
        Resizable = False
        ClientSize = New Size(940, 580)
        BackColor = Theme.Current.Background
        ShowInTaskbar = True
        KeyPreview = True
        BuildLayout()
        AddHandler _lockTimer.Tick, AddressOf LockTimer_Tick

        ' Animation start state: invisible window, card a little lower (see Anim_Tick).
        UiHelpers.EnableDoubleBuffer(_brand)
        _particles = MakeParticles()
        _cardHome = _card.Location
        _card.Top = _cardHome.Y + CardRise
        Opacity = 0
        AddHandler _anim.Tick, AddressOf Anim_Tick
    End Sub

#Region "Layout"

    Private Sub BuildLayout()
        Dim p = Theme.Palette(AppModule.Admin)
        _right.BackColor = p.Background

        ' Window buttons, top right.
        _btnMin.Location = New Point(540 - 44 * 2 - 6, 6)
        _btnClose.Location = New Point(540 - 44 - 6, 6)
        _btnMin.Anchor = AnchorStyles.Top Or AnchorStyles.Right
        _btnClose.Anchor = AnchorStyles.Top Or AnchorStyles.Right
        AddHandler _btnMin.Click, Sub(s, e) WindowState = FormWindowState.Minimized
        AddHandler _btnClose.Click, Sub(s, e) Close()

        ' Sign-in card, centered in the right area.
        _card.Size = New Size(400, 412)
        _card.Location = New Point((540 - _card.Width) \ 2, (580 - _card.Height) \ 2 + 8)

        Dim x = 0
        Dim w = 400 - ShadowPanel.ShadowInset.Horizontal - _card.Padding.Horizontal
        Dim top = ShadowPanel.ShadowInset.Top + _card.Padding.Top
        Dim left = ShadowPanel.ShadowInset.Left + _card.Padding.Left
        x = left

        Dim title As New Label With {.Text = "Sign in", .Font = Theme.FontSubheader, .ForeColor = Theme.Ink, .AutoSize = False,
                                     .Bounds = New Rectangle(x, top, w, 30), .BackColor = Theme.Card}
        Dim subtitle As New Label With {.Text = "Use the account the Admin gave you.", .Font = Theme.FontLabel, .ForeColor = Theme.Muted,
                                        .AutoSize = False, .Bounds = New Rectangle(x, top + 32, w, 20), .BackColor = Theme.Card}
        Dim lblUser As New Label With {.Text = "Username", .Font = Theme.FontLabelSemibold, .ForeColor = Theme.TextSecondary,
                                       .AutoSize = False, .Bounds = New Rectangle(x, top + 68, w, 18), .BackColor = Theme.Card}
        _txtUser.Bounds = New Rectangle(x - 3, top + 87, w + 6, 50)
        Dim lblPass As New Label With {.Text = "Password", .Font = Theme.FontLabelSemibold, .ForeColor = Theme.TextSecondary,
                                       .AutoSize = False, .Bounds = New Rectangle(x, top + 146, w, 18), .BackColor = Theme.Card}
        _txtPass.Bounds = New Rectangle(x - 3, top + 165, w + 6, 50)

        _lblCaps.Font = Theme.FontCaptionSemibold
        _lblCaps.ForeColor = Theme.FromHex("#854D0E")
        _lblCaps.BackColor = Theme.Card
        _lblCaps.Bounds = New Rectangle(x, top + 217, w, 18)

        _lblError.Font = Theme.FontLabel
        _lblError.ForeColor = Theme.Danger
        _lblError.BackColor = Theme.Card
        _lblError.Bounds = New Rectangle(x, top + 237, w, 36)

        _btnSignIn.Bounds = New Rectangle(x, top + 278, w, 46)
        AddHandler _btnSignIn.Click, AddressOf SignIn_Click

        _card.Controls.AddRange(New Control() {title, subtitle, lblUser, _txtUser, lblPass, _txtPass, _lblCaps, _lblError, _btnSignIn})
        _right.Controls.Add(_card)
        _right.Controls.Add(_btnMin)
        _right.Controls.Add(_btnClose)

        Controls.Add(_right)
        Controls.Add(_brand)
        AcceptButton = _btnSignIn

        AddHandler _brand.Paint, AddressOf Brand_Paint
        AddHandler _card.Paint, AddressOf Card_Paint
        MakeDraggable(_brand)
        MakeDraggable(_right)
        AddHandler _txtPass.TextBox.KeyUp, Sub(s, e) UpdateCapsHint()
        AddHandler _txtPass.TextBox.GotFocus, Sub(s, e) UpdateCapsHint()
        AddHandler _txtPass.TextBox.LostFocus, Sub(s, e) _lblCaps.Visible = False
        AddHandler _txtUser.TextChanged, Sub(s, e) ClearErrorUnlessLocked()
        AddHandler _txtPass.TextChanged, Sub(s, e) ClearErrorUnlessLocked()
    End Sub

    Protected Overrides Sub OnLoad(e As EventArgs)
        MyBase.OnLoad(e)
        Try
            _storeLine1 = AppSettings.StoreName
            _storeLine2 = AppSettings.StoreAddress
        Catch ex As Exception
            ' The settings table is optional here: the brand panel just leaves the address out.
            Trace.TraceWarning("Store details not loaded: " & ex.Message)
        End Try
        _brand.Invalidate()
    End Sub

    Protected Overrides Sub OnShown(e As EventArgs)
        MyBase.OnShown(e)
        _txtUser.Focus()
        _entranceStartMs = _clock.ElapsedMilliseconds
        _anim.Start()
    End Sub

#Region "Animation"

    ' Headlines that take turns on the brand panel: {first line (Ink), second line (accent)}.
    Private Shared ReadOnly Hooks As String()() = {
        New String() {"Keep the shelves full", "and the counter moving."},
        New String() {"Every nail, bolt and peso,", "counted."},
        New String() {"From the delivery truck", "to the receipt."},
        New String() {"Low on cement?", "You'll know first."}
    }
    Private Const HookMs As Long = 4200          ' each headline stays this long
    Private Const HookFadeMs As Long = 650       ' cross-fade / slide between headlines
    Private Const EntranceMs As Long = 420       ' window fade-in and card slide-up
    Private Const ShakeMs As Long = 420          ' card shake after a wrong password
    Private Const CardRise As Integer = 26       ' the card starts this many px lower

    Private Shared ReadOnly HookFont As New Font(Theme.SemiboldFamilyName, 22.0F)
    Private ReadOnly _clock As Stopwatch = Stopwatch.StartNew()
    Private ReadOnly _anim As New Timer With {.Interval = 16}
    Private _entranceStartMs As Long = -1
    Private _shakeStartMs As Long = -1
    Private _exitStartMs As Long = -1
    Private _cardHome As Point
    Private _mouseX As Double                    ' smoothed pointer position, -1..1
    Private _mouseY As Double
    Private _particles As Particle()

    Private Const ExitMs As Long = 320           ' fade-out after a successful sign-in
    Private Const SuccessHoldMs As Long = 550    ' how long the green check shows first

    Private Shared ReadOnly Violet As Color = Theme.FromHex("#A78BFA")
    Private Shared ReadOnly Sky As Color = Theme.FromHex("#38BDF8")

    ''' <summary>A hardware icon floating up the brand panel.</summary>
    Private Structure Particle
        Public Glyph As String
        Public X As Single          ' base x
        Public Speed As Single      ' px per second, upward
        Public Size As Single       ' icon font size (pt)
        Public Phase As Single      ' start offset, px
        Public Depth As Single      ' 0.3 (far) .. 1 (near): parallax strength and opacity
        Public Spin As Single       ' degrees per second
        Public Tint As Color
    End Structure

    Private Shared Function MakeParticles() As Particle()
        Dim rnd As New Random(42)
        Dim glyphs = {Icons.Settings, Icons.Wrench, Icons.Package, Icons.Tag, Icons.Settings, Icons.Adjust, Icons.Cart, Icons.Settings, Icons.Package, Icons.Wrench}
        Dim list As New List(Of Particle)
        For i = 0 To glyphs.Length - 1
            Dim depth = CSng(0.3 + rnd.NextDouble() * 0.7)
            list.Add(New Particle With {
                .Glyph = glyphs(i),
                .X = CSng(20 + (i * 37 + rnd.Next(0, 30)) Mod 360),
                .Speed = 8.0F + 16.0F * depth,
                .Size = 9.0F + 13.0F * depth,
                .Phase = CSng(rnd.Next(0, 700)),
                .Depth = depth,
                .Spin = CSng(If(glyphs(i) = Icons.Settings, 30, 8) * If(rnd.Next(2) = 0, -1, 1)),
                .Tint = If(i Mod 3 = 0, Violet, If(i Mod 3 = 1, Theme.Palette(AppModule.Admin).Accent, Sky))
            })
        Next
        Return list.ToArray()
    End Function

    ''' <summary>A slowly turning gradient border around the sign-in card.</summary>
    Private Sub Card_Paint(sender As Object, e As PaintEventArgs)
        Dim g = e.Graphics
        g.SmoothingMode = SmoothingMode.AntiAlias
        Dim card = _card.CardBounds
        Dim angle = CSng((_clock.ElapsedMilliseconds / 22.0) Mod 360)
        Dim accent = Theme.Palette(AppModule.Admin).Accent
        Using path = UiHelpers.RoundedRect(New RectangleF(card.X, card.Y, card.Width, card.Height), 12.0F)
            Using b As New LinearGradientBrush(card, Color.White, Color.White, angle)
                Dim blend As New ColorBlend(4) With {
                    .Colors = {Theme.WithAlpha(accent, 200), Theme.WithAlpha(Violet, 40), Theme.WithAlpha(Sky, 190), Theme.WithAlpha(accent, 40)},
                    .Positions = {0.0F, 0.35F, 0.7F, 1.0F}}
                b.InterpolationColors = blend
                Using pen As New Pen(b, 1.5F)
                    g.DrawPath(pen, path)
                End Using
            End Using
        End Using
    End Sub

    Private Shared Function EaseOut(t As Double) As Double
        Dim c = Math.Max(0.0, Math.Min(1.0, t))
        Return 1.0 - Math.Pow(1.0 - c, 3)
    End Function

    ''' <summary>One frame: window fade-in, card slide/shake, busy dots and the brand panel.</summary>
    Private Sub Anim_Tick(sender As Object, e As EventArgs)
        If WindowState = FormWindowState.Minimized Then Return
        Dim nowMs = _clock.ElapsedMilliseconds

        Dim x = _cardHome.X
        Dim y = _cardHome.Y
        If _entranceStartMs >= 0 Then
            Dim t = EaseOut((nowMs - _entranceStartMs) / CDbl(EntranceMs))
            Opacity = Math.Max(0.01, t)
            y += CInt(Math.Round((1.0 - t) * CardRise))
            If t >= 1.0 Then
                _entranceStartMs = -1
                Opacity = 1.0
            End If
        End If
        If _shakeStartMs >= 0 Then
            Dim t = (nowMs - _shakeStartMs) / CDbl(ShakeMs)
            If t >= 1.0 Then
                _shakeStartMs = -1
            Else
                x += CInt(Math.Round(Math.Sin(t * Math.PI * 6) * 10 * (1.0 - t)))
            End If
        End If
        If _card.Location <> New Point(x, y) Then _card.Location = New Point(x, y)

        ' Success: hold the green check for a moment, then fade the window out and close.
        If _exitStartMs >= 0 AndAlso nowMs >= _exitStartMs Then
            Dim t = EaseOut((nowMs - _exitStartMs) / CDbl(ExitMs))
            Opacity = Math.Max(0.0, 1.0 - t)
            y -= CInt(Math.Round(t * 18))
            If _card.Location <> New Point(x, y) Then _card.Location = New Point(x, y)
            If t >= 1.0 Then
                _exitStartMs = -1
                _anim.Stop()
                DialogResult = DialogResult.OK
                Close()
                Return
            End If
        End If

        ' Parallax: ease toward the pointer position (-1..1 around the window centre).
        Dim pt = PointToClient(Control.MousePosition)
        Dim tx = Math.Max(-1.0, Math.Min(1.0, (pt.X - ClientSize.Width / 2.0) / (ClientSize.Width / 2.0)))
        Dim ty = Math.Max(-1.0, Math.Min(1.0, (pt.Y - ClientSize.Height / 2.0) / (ClientSize.Height / 2.0)))
        _mouseX += (tx - _mouseX) * 0.06
        _mouseY += (ty - _mouseY) * 0.06

        _brand.Invalidate()
        _card.Invalidate(False)
    End Sub

    ''' <summary>Shakes the card sideways: "no, try again".</summary>
    Private Sub ShakeCard()
        _shakeStartMs = _clock.ElapsedMilliseconds
    End Sub

    ''' <summary>A soft round glow: color in the middle, fading to nothing at the edge.</summary>
    Private Shared Sub PaintGlow(g As Graphics, center As PointF, radius As Single, c As Color)
        Using path As New GraphicsPath()
            path.AddEllipse(center.X - radius, center.Y - radius, radius * 2, radius * 2)
            Using b As New PathGradientBrush(path)
                b.CenterColor = c
                b.SurroundColors = {Color.FromArgb(0, c)}
                g.FillPath(b, path)
            End Using
        End Using
    End Sub

    ''' <summary>The headline of index <paramref name="i"/>, drawn with alpha and a vertical offset.</summary>
    Private Shared Sub PaintHook(g As Graphics, i As Integer, alpha As Double, offsetY As Single, accent As Color, fmt As StringFormat)
        Dim a = CInt(Math.Round(255 * Math.Max(0.0, Math.Min(1.0, alpha))))
        If a <= 0 Then Return
        Using ink As New SolidBrush(Color.FromArgb(a, Theme.Ink)), acc As New SolidBrush(Color.FromArgb(a, accent))
            g.DrawString(Hooks(i)(0), HookFont, ink, 42.0F, 194.0F + offsetY, fmt)
            g.DrawString(Hooks(i)(1), HookFont, acc, 42.0F, 236.0F + offsetY, fmt)
        End Using
    End Sub

#End Region

    Private Sub Brand_Paint(sender As Object, e As PaintEventArgs)
        Dim g = e.Graphics
        Dim p = Theme.Palette(AppModule.Admin)
        Dim flags = TextFormatFlags.Left Or TextFormatFlags.NoPrefix Or TextFormatFlags.NoPadding Or TextFormatFlags.WordBreak
        Dim ms = _clock.ElapsedMilliseconds
        Dim w = _brand.Width
        Dim h = _brand.Height

        Dim mx = CSng(_mouseX)
        Dim my = CSng(_mouseY)

        ' Background: a soft three-color gradient whose angle slowly swings.
        Using bg As New LinearGradientBrush(New Rectangle(0, 0, w, h), Color.White, Color.White, CSng(45 + 25 * Math.Sin(ms / 5200.0)))
            Dim blend As New ColorBlend(3) With {
                .Colors = {Theme.FromHex("#EEF0FF"), Theme.FromHex("#F5EFFF"), Theme.FromHex("#EAF5FF")},
                .Positions = {0.0F, 0.55F, 1.0F}}
            bg.InterpolationColors = blend
            g.FillRectangle(bg, 0, 0, w, h)
        End Using

        ' Drifting glows on slow loops; nearer ones follow the pointer more (parallax).
        g.SmoothingMode = SmoothingMode.AntiAlias
        PaintGlow(g, New PointF(CSng(70 + 50 * Math.Sin(ms / 3100.0)) + mx * 14, CSng(150 + 40 * Math.Cos(ms / 2700.0)) + my * 10), 230, Theme.WithAlpha(p.Accent, 58))
        PaintGlow(g, New PointF(CSng(w - 60 + 40 * Math.Cos(ms / 3600.0)) + mx * 26, CSng(h - 120 + 45 * Math.Sin(ms / 2900.0)) + my * 18), 250, Theme.WithAlpha(Violet, 54))
        PaintGlow(g, New PointF(CSng(w - 40 + 30 * Math.Sin(ms / 4300.0)) + mx * 36, CSng(60 + 30 * Math.Cos(ms / 3300.0)) + my * 24), 150, Theme.WithAlpha(Sky, 44))

        ' Floating hardware: gears, bolts and boxes rising slowly, spinning, swaying, with depth.
        g.TextRenderingHint = Drawing.Text.TextRenderingHint.AntiAlias
        Using centerFmt As New StringFormat With {.Alignment = StringAlignment.Center, .LineAlignment = StringAlignment.Center}
            For Each pt In _particles
                Dim travel = h + 80.0F
                Dim py = h + 40.0F - CSng((ms / 1000.0 * pt.Speed + pt.Phase) Mod travel)
                Dim partX = pt.X + CSng(8 * Math.Sin(ms / 1500.0 + pt.Phase)) + mx * 30 * pt.Depth
                py += my * 20 * pt.Depth
                ' Fade in at the bottom and out at the top.
                Dim edge = Math.Min(1.0F, Math.Min((h + 40.0F - py) / 120.0F, (py + 40.0F) / 120.0F))
                Dim alpha = CInt(Math.Max(0.0F, edge) * (22 + 40 * pt.Depth))
                If alpha <= 0 Then Continue For
                Dim st = g.Save()
                g.TranslateTransform(partX, py)
                g.RotateTransform(CSng((ms / 1000.0 * pt.Spin) Mod 360))
                Using b As New SolidBrush(Theme.WithAlpha(pt.Tint, alpha))
                    g.DrawString(pt.Glyph, Icons.GetFont(pt.Size), b, 0, 0, centerFmt)
                End Using
                g.Restore(st)
            Next
        End Using

        ' Wrench watermark, gently rocking and floating.
        Dim state = g.Save()
        g.TranslateTransform(w - 80 + mx * 18, h - 190 + CSng(6 * Math.Sin(ms / 1700.0)) + my * 12)
        g.RotateTransform(CSng(-8 + 6 * Math.Sin(ms / 2300.0)))
        Using wb As New SolidBrush(Theme.WithAlpha(p.Accent, 20)), center As New StringFormat With {.Alignment = StringAlignment.Center, .LineAlignment = StringAlignment.Center}
            g.TextRenderingHint = Drawing.Text.TextRenderingHint.AntiAlias
            g.DrawString(Icons.Wrench, Icons.GetFont(150.0F), wb, 0, 0, center)
        End Using
        g.Restore(state)

        ' Logo and name, small, at the top.
        Dim logo As New Rectangle(44, 44, 40, 40)
        g.SmoothingMode = SmoothingMode.AntiAlias
        Using path = UiHelpers.RoundedRect(New RectangleF(logo.X, logo.Y, logo.Width, logo.Height), 10.0F)
            Using b As New SolidBrush(p.Accent)
                g.FillPath(b, path)
            End Using
        End Using
        Icons.Draw(g, Icons.Wrench, logo, Color.White, 15.0F)
        TextRenderer.DrawText(g, "Chua Hardware Shop", Theme.FontBodySemibold, New Rectangle(logo.Right + 12, logo.Y, 260, logo.Height), Theme.Ink,
                              TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.SingleLine Or TextFormatFlags.NoPrefix)

        ' Live chip: pulsing dot + greeting + the time, ticking with the clock.
        Dim nowTime = DateTime.Now
        Dim chipText = DashboardLayout.GreetingFor(nowTime) & "  ·  " & nowTime.ToString("ddd, MMM d  ·  h:mm tt", Globalization.CultureInfo.InvariantCulture)
        Dim chipTextW = TextRenderer.MeasureText(chipText, Theme.FontCaptionSemibold, Size.Empty, TextFormatFlags.NoPadding).Width
        Dim chip As New RectangleF(44, 110, chipTextW + 40, 28)
        g.SmoothingMode = SmoothingMode.AntiAlias
        Using path = UiHelpers.RoundedRect(chip, 14.0F)
            Using b As New SolidBrush(Color.FromArgb(190, Color.White))
                g.FillPath(b, path)
            End Using
            Using pen As New Pen(Theme.WithAlpha(p.Accent, 40))
                g.DrawPath(pen, path)
            End Using
        End Using
        Dim dot As New PointF(chip.X + 16, chip.Y + chip.Height / 2)
        Dim pulse = (ms Mod 1600) / 1600.0                     ' a ring grows and fades every 1.6 s
        Using ringBrush As New SolidBrush(Theme.WithAlpha(Theme.Success, CInt(110 * (1 - pulse))))
            Dim r = CSng(4 + 7 * pulse)
            g.FillEllipse(ringBrush, dot.X - r, dot.Y - r, r * 2, r * 2)
        End Using
        Using dotBrush As New SolidBrush(Theme.Success)
            g.FillEllipse(dotBrush, dot.X - 4, dot.Y - 4, 8.0F, 8.0F)
        End Using
        TextRenderer.DrawText(g, chipText, Theme.FontCaptionSemibold, New Rectangle(CInt(chip.X) + 28, CInt(chip.Y), chipTextW + 6, CInt(chip.Height)),
                              Theme.TextSecondary, TextFormatFlags.VerticalCenter Or TextFormatFlags.Left Or TextFormatFlags.NoPadding Or TextFormatFlags.SingleLine)

        ' The hook: accent bar, then headlines that take turns (slide up + cross-fade).
        Dim index = CInt((ms \ HookMs) Mod Hooks.Length)
        Dim phase = ms Mod HookMs
        Using bar As New SolidBrush(p.Accent)
            ' The bar stretches as each new headline arrives.
            Dim barW = 36.0F * CSng(If(phase < HookFadeMs, 0.4 + 0.6 * EaseOut(phase / CDbl(HookFadeMs)), 1.0))
            g.FillRectangle(bar, 44.0F, 176.0F, barW, 4.0F)
        End Using
        g.TextRenderingHint = Drawing.Text.TextRenderingHint.AntiAliasGridFit
        Using fmt = CType(StringFormat.GenericTypographic.Clone(), StringFormat)
            Dim headline As New Rectangle(0, 186, w, 92)
            g.SetClip(headline)
            If phase < HookFadeMs AndAlso ms >= HookMs Then
                ' First half: the old headline rises and fades out. Second half: the new one rises in.
                Dim raw = phase / CDbl(HookFadeMs)
                If raw < 0.5 Then
                    Dim t = EaseOut(raw * 2)
                    Dim previous = (index + Hooks.Length - 1) Mod Hooks.Length
                    PaintHook(g, previous, 1.0 - t, CSng(-16 * t), p.Accent, fmt)
                Else
                    Dim t = EaseOut((raw - 0.5) * 2)
                    PaintHook(g, index, t, CSng(16 * (1.0 - t)), p.Accent, fmt)
                End If
            Else
                PaintHook(g, index, 1.0, 0.0F, p.Accent, fmt)
            End If
            g.ResetClip()
        End Using
        g.SmoothingMode = SmoothingMode.None
        TextRenderer.DrawText(g, "Sign in to pick up right where the shop left off.", Theme.FontBody,
                              New Rectangle(44, 294, 310, 44), Theme.TextSecondary, flags)

        ' Progress pills: one per headline; the current one fills up while it is shown.
        g.SmoothingMode = SmoothingMode.AntiAlias
        Dim px = 44.0F
        For i = 0 To Hooks.Length - 1
            Dim pillW = If(i = index, 28.0F, 8.0F)
            Using track = UiHelpers.RoundedRect(New RectangleF(px, 334.0F, pillW, 6.0F), 3.0F)
                Using b As New SolidBrush(Theme.WithAlpha(p.Accent, 45))
                    g.FillPath(b, track)
                End Using
            End Using
            If i = index Then
                Dim fillW = Math.Max(6.0F, pillW * CSng(phase / CDbl(HookMs)))
                Using fill = UiHelpers.RoundedRect(New RectangleF(px, 334.0F, fillW, 6.0F), 3.0F)
                    Using b As New SolidBrush(p.Accent)
                        g.FillPath(b, fill)
                    End Using
                End Using
            End If
            px += pillW + 6.0F
        Next
        g.SmoothingMode = SmoothingMode.None

        ' Store details at the bottom.
        If _storeLine1.Length > 0 OrElse _storeLine2.Length > 0 Then
            Using pen As New Pen(Theme.WithAlpha(p.Accent, 40))
                g.DrawLine(pen, 44, _brand.Height - 84, _brand.Width - 44, _brand.Height - 84)
            End Using
            TextRenderer.DrawText(g, _storeLine1, Theme.FontLabelSemibold, New Rectangle(44, _brand.Height - 70, 320, 18), Theme.TextSecondary, flags)
            TextRenderer.DrawText(g, _storeLine2, Theme.FontCaption, New Rectangle(44, _brand.Height - 50, 320, 32), Theme.Muted, flags)
        End If
    End Sub

#End Region

#Region "Sign in"

    ''' <summary>Enter in the username box moves to the password box while the password is empty.</summary>
    Protected Overrides Function ProcessCmdKey(ByRef msg As Message, keyData As Keys) As Boolean
        If keyData = Keys.Enter AndAlso _txtUser.ContainsFocus AndAlso _txtPass.Text.Length = 0 Then
            _txtPass.Focus()
            Return True
        End If
        Return MyBase.ProcessCmdKey(msg, keyData)
    End Function

    Private Async Sub SignIn_Click(sender As Object, e As EventArgs)
        If _busy Then Return
        Dim username = _txtUser.Text.Trim()
        If username.Length = 0 Then
            ShowError("Enter your username.")
            _txtUser.Focus()
            Return
        End If
        If _txtPass.Text.Length = 0 Then
            ShowError("Enter your password.")
            _txtPass.Focus()
            Return
        End If
        If AuthService.GetLockRemaining(username) > TimeSpan.Zero Then
            StartLockCountdown(username)
            Return
        End If

        SetBusy(True)
        Dim result As LoginResult = Nothing
        Dim failure As Exception = Nothing
        Try
            result = Await _auth.LoginAsync(username, _txtPass.Text)
        Catch ex As Exception
            failure = ex
        End Try
        If IsDisposed Then Return
        SetBusy(False)

        If failure IsNot Nothing Then
            ShowError("Could not sign in: the database did not answer. Check that MySQL is running in XAMPP.")
            Trace.TraceError("Login failed: " & failure.ToString())
            Return
        End If

        If result.Success Then
            LoginSucceeded = True
            UsesDefaultPassword = result.UsesDefaultPassword
            ' Green check on the button, then Anim_Tick fades the window out and closes it.
            _busy = True
            _txtUser.Enabled = False
            _txtPass.Enabled = False
            _btnSignIn.IsSuccess = True
            _exitStartMs = _clock.ElapsedMilliseconds + SuccessHoldMs
            If Not _anim.Enabled Then
                DialogResult = DialogResult.OK
                Close()
            End If
            Return
        End If

        If result.LockedUntilUtc.HasValue Then
            StartLockCountdown(username)
        Else
            ShowError(result.Message)
        End If
        ShakeCard()
        _txtPass.Text = ""
        _txtPass.Focus()
    End Sub

    Private Sub SetBusy(busy As Boolean)
        _busy = busy
        _btnSignIn.IsBusy = busy                ' spinner + "Signing in"
        _btnSignIn.Enabled = Not busy
        _txtUser.Enabled = Not busy
        _txtPass.Enabled = Not busy
        UseWaitCursor = busy
    End Sub

    Private Sub ShowError(message As String)
        _lblError.ForeColor = Theme.Danger
        _lblError.Text = message
    End Sub

    Private Sub ClearErrorUnlessLocked()
        If Not _lockTimer.Enabled Then _lblError.Text = ""
        If _lockTimer.Enabled AndAlso Not String.Equals(_txtUser.Text.Trim(), _lockedUser, StringComparison.OrdinalIgnoreCase) Then
            StopLockCountdown()
        End If
    End Sub

    Private Sub UpdateCapsHint()
        _lblCaps.Visible = _txtPass.ContainsFocus AndAlso Control.IsKeyLocked(Keys.CapsLock)
    End Sub

#End Region

#Region "Lock countdown"

    Private Sub StartLockCountdown(username As String)
        _lockedUser = username
        _lockTimer.Start()
        LockTimer_Tick(Nothing, EventArgs.Empty)
    End Sub

    Private Sub StopLockCountdown()
        _lockTimer.Stop()
        _lockedUser = ""
        _btnSignIn.Enabled = True
        _lblError.Text = ""
    End Sub

    Private Sub LockTimer_Tick(sender As Object, e As EventArgs)
        Dim remaining = AuthService.GetLockRemaining(_lockedUser)
        If remaining <= TimeSpan.Zero Then
            StopLockCountdown()
            _lblError.ForeColor = Theme.TextSecondary
            _lblError.Text = "You can try again now."
            Return
        End If
        _lblError.ForeColor = Theme.Danger
        _lblError.Text = AuthService.LockMessage(remaining)
        _btnSignIn.Enabled = False
    End Sub

#End Region

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then
            _anim.Stop()
            _anim.Dispose()
            _lockTimer.Stop()
            _lockTimer.Dispose()
        End If
        MyBase.Dispose(disposing)
    End Sub

End Class
