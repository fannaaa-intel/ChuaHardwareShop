Option Strict On
Option Explicit On

''' <summary>A control that recolors itself when the module (and so the palette) changes.</summary>
Public Interface IThemeable
    Sub ApplyTheme(palette As ModulePalette)
End Interface

''' <summary>
''' One module's 60-30-10 palette (Plan.md section 7) plus colors derived from it.
''' </summary>
Public NotInheritable Class ModulePalette

    Public Sub New(m As AppModule, bg As Color, surf As Color, acc As Color)
        [Module] = m
        Background = bg
        Surface = surf
        Accent = acc
        AccentHover = Theme.Blend(acc, Color.Black, 0.12)
        AccentPressed = Theme.Blend(acc, Color.Black, 0.22)
        AccentSoft = Theme.WithAlpha(acc, 38)        ' 15 % alpha: chart fills
        HoverBorder = Theme.WithAlpha(acc, 102)      ' 40 % alpha: card hover border
        AccentTint = Theme.Blend(acc, Color.White, 0.9)
        SurfaceHover = Theme.Blend(surf, Color.White, 0.55)
        Divider = Theme.Blend(surf, Theme.Ink, 0.07)
    End Sub

    Public ReadOnly Property [Module] As AppModule

    ''' <summary>60 %: page / content background.</summary>
    Public ReadOnly Property Background As Color

    ''' <summary>30 %: sidebar, header, grid header, selection, icon chips.</summary>
    Public ReadOnly Property Surface As Color

    ''' <summary>10 %: active item, primary button, key numbers.</summary>
    Public ReadOnly Property Accent As Color

    Public ReadOnly Property AccentHover As Color
    Public ReadOnly Property AccentPressed As Color
    Public ReadOnly Property AccentSoft As Color
    Public ReadOnly Property HoverBorder As Color
    Public ReadOnly Property AccentTint As Color
    Public ReadOnly Property SurfaceHover As Color

    ''' <summary>Hairline between the 30 % areas and the content.</summary>
    Public ReadOnly Property Divider As Color

    Public ReadOnly Property Name As String
        Get
            Return [Module].ToString()
        End Get
    End Property

End Class

''' <summary>
''' Design tokens (Plan.md section 7): module palettes, shared colors and fonts.
''' <see cref="Apply(AppModule, Control)"/> switches the palette and recolors every
''' <see cref="IThemeable"/> control under the shell.
''' </summary>
Public NotInheritable Class Theme

    Private Sub New()
    End Sub

#Region "Shared colors"

    Public Shared ReadOnly Ink As Color = FromHex("#0F172A")
    Public Shared ReadOnly Muted As Color = FromHex("#64748B")
    Public Shared ReadOnly Border As Color = FromHex("#E2E8F0")
    Public Shared ReadOnly BorderStrong As Color = FromHex("#CBD5E1")
    Public Shared ReadOnly CardBorder As Color = FromHex("#EEF0F4")
    Public Shared ReadOnly GridLine As Color = FromHex("#EEF0F4")
    Public Shared ReadOnly Card As Color = Color.White
    Public Shared ReadOnly Subtle As Color = FromHex("#F1F5F9")
    Public Shared ReadOnly HoverFill As Color = FromHex("#F8FAFC")
    Public Shared ReadOnly TextSecondary As Color = FromHex("#334155")
    Public Shared ReadOnly Skeleton As Color = FromHex("#EEF1F5")

    Public Shared ReadOnly Success As Color = FromHex("#16A34A")
    Public Shared ReadOnly Warning As Color = FromHex("#EAB308")
    Public Shared ReadOnly Danger As Color = FromHex("#DC2626")

#End Region

#Region "Fonts (Segoe UI: body 9.75 pt, headers 12–16 pt, KPI numbers 20 pt)"

    Public Const FontFamilyName As String = "Segoe UI"
    Public Const SemiboldFamilyName As String = "Segoe UI Semibold"

    Public Shared ReadOnly FontBody As New Font(FontFamilyName, 9.75F)
    Public Shared ReadOnly FontBodySemibold As New Font(SemiboldFamilyName, 9.75F)
    Public Shared ReadOnly FontLabel As New Font(FontFamilyName, 9.0F)
    Public Shared ReadOnly FontLabelSemibold As New Font(SemiboldFamilyName, 9.0F)
    Public Shared ReadOnly FontCaption As New Font(FontFamilyName, 8.5F)
    Public Shared ReadOnly FontCaptionSemibold As New Font(SemiboldFamilyName, 8.25F)
    Public Shared ReadOnly FontInput As New Font(FontFamilyName, 10.5F)
    Public Shared ReadOnly FontCardTitle As New Font(SemiboldFamilyName, 12.0F)
    Public Shared ReadOnly FontSubheader As New Font(SemiboldFamilyName, 14.0F)
    Public Shared ReadOnly FontPageTitle As New Font(SemiboldFamilyName, 16.0F)
    Public Shared ReadOnly FontKpi As New Font(SemiboldFamilyName, 20.0F)
    Public Shared ReadOnly FontDisplay As New Font(SemiboldFamilyName, 22.0F)

#End Region

#Region "Palettes"

    Private Shared ReadOnly Palettes As Dictionary(Of AppModule, ModulePalette) = BuildPalettes()
    Private Shared _current As ModulePalette = Palettes(AppModule.Admin)

    ''' <summary>Raised after <see cref="Apply(AppModule, Control)"/> switches the palette.</summary>
    Public Shared Event Changed As EventHandler

    Private Shared Function BuildPalettes() As Dictionary(Of AppModule, ModulePalette)
        '                                                  60 %                 30 %                 10 %
        Return New Dictionary(Of AppModule, ModulePalette) From {
            {AppModule.Admin, New ModulePalette(AppModule.Admin, FromHex("#F8F9FC"), FromHex("#EEF0FF"), FromHex("#5B5BD6"))},
            {AppModule.POS, New ModulePalette(AppModule.POS, FromHex("#FFFFFF"), FromHex("#E7F7F0"), FromHex("#059669"))},
            {AppModule.Inventory, New ModulePalette(AppModule.Inventory, FromHex("#F8FAFC"), FromHex("#E6F2FD"), FromHex("#0284C7"))},
            {AppModule.Procurement, New ModulePalette(AppModule.Procurement, FromHex("#FFFBF7"), FromHex("#FFF0E5"), FromHex("#EA580C"))}
        }
    End Function

    ''' <summary>The palette of the module the user is in now.</summary>
    Public Shared ReadOnly Property Current As ModulePalette
        Get
            Return _current
        End Get
    End Property

    Public Shared ReadOnly Property CurrentModule As AppModule
        Get
            Return _current.Module
        End Get
    End Property

    Public Shared Function Palette(m As AppModule) As ModulePalette
        Return Palettes(m)
    End Function

    ''' <summary>Switches to the palette of <paramref name="moduleName"/> ("Admin", "POS", ...) and recolors <paramref name="shell"/>.</summary>
    Public Shared Sub Apply(moduleName As String, shell As Control)
        Apply(ParseModule(moduleName), shell)
    End Sub

    ''' <summary>
    ''' Switches to the palette of <paramref name="m"/> and recolors <paramref name="shell"/>:
    ''' sidebar, header, active item, cards, charts and grids (every <see cref="IThemeable"/> under it).
    ''' </summary>
    Public Shared Sub Apply(m As AppModule, shell As Control)
        _current = Palettes(m)
        If shell IsNot Nothing Then
            shell.SuspendLayout()
            Try
                ApplyTo(shell)
            Finally
                shell.ResumeLayout(True)
            End Try
            shell.Invalidate(True)
        End If
        RaiseEvent Changed(Nothing, EventArgs.Empty)
    End Sub

    ''' <summary>Applies the current palette to <paramref name="root"/> and everything inside it.</summary>
    Public Shared Sub ApplyTo(root As Control)
        If root Is Nothing Then Return
        Dim themed = TryCast(root, IThemeable)
        If themed IsNot Nothing Then themed.ApplyTheme(_current)
        For Each child In root.Controls.Cast(Of Control)().ToArray()
            ApplyTo(child)
        Next
    End Sub

#End Region

#Region "Color math"

    ''' <summary>"#5B5BD6" -> Color.</summary>
    Public Shared Function FromHex(hex As String) As Color
        Dim h = hex.Trim().TrimStart("#"c)
        If h.Length <> 6 Then Throw New FormatException("Expected a #RRGGBB color, got """ & hex & """.")
        Return Color.FromArgb(Convert.ToInt32(h.Substring(0, 2), 16),
                              Convert.ToInt32(h.Substring(2, 2), 16),
                              Convert.ToInt32(h.Substring(4, 2), 16))
    End Function

    ''' <summary>Mixes <paramref name="other"/> into <paramref name="baseColor"/>: amount 0 = base, 1 = other.</summary>
    Public Shared Function Blend(baseColor As Color, other As Color, amount As Double) As Color
        Dim a = Math.Max(0.0, Math.Min(1.0, amount))
        Return Color.FromArgb(
            CInt(Math.Round(baseColor.R + (CInt(other.R) - baseColor.R) * a)),
            CInt(Math.Round(baseColor.G + (CInt(other.G) - baseColor.G) * a)),
            CInt(Math.Round(baseColor.B + (CInt(other.B) - baseColor.B) * a)))
    End Function

    Public Shared Function WithAlpha(c As Color, alpha As Integer) As Color
        Return Color.FromArgb(Math.Max(0, Math.Min(255, alpha)), c.R, c.G, c.B)
    End Function

    ''' <summary>
    ''' <paramref name="count"/> shades of the accent, from slightly darker to light, for doughnut slices.
    ''' </summary>
    Public Shared Function AccentShades(count As Integer, Optional palette As ModulePalette = Nothing) As Color()
        Dim p = If(palette, _current)
        If count <= 0 Then Return New Color() {}
        Dim shades(count - 1) As Color
        For i = 0 To count - 1
            ' -0.2 (20 % darker) ... +0.68 (68 % lighter)
            Dim t = If(count = 1, 0.0, -0.2 + 0.88 * i / (count - 1))
            shades(i) = If(t < 0, Blend(p.Accent, Color.Black, -t), Blend(p.Accent, Color.White, t))
        Next
        Return shades
    End Function

#End Region

End Class
