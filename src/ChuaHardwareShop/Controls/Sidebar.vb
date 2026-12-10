Option Strict On
Option Explicit On

Imports System.ComponentModel
Imports System.Drawing.Drawing2D

''' <summary>One sidebar entry: a module or a page.</summary>
Public Class SidebarItem
    Public Sub New(key As String, text As String, icon As String)
        Me.Key = key
        Me.Text = text
        Me.Icon = icon
    End Sub
    Public ReadOnly Property Key As String
    Public ReadOnly Property Text As String
    Public ReadOnly Property Icon As String
End Class

''' <summary>
''' Owner-drawn shell sidebar in the module's 30 % color (Plan.md 7): brand logo, the MODULES
''' section (only when the role has more than one module), the pages of the current module and
''' a collapse item at the bottom. 240 px wide, or 72 px collapsed (icons only, with tooltips).
''' Active module = white fill with accent text; active page = accent fill with white text.
''' </summary>
Public Class Sidebar
    Inherits Control
    Implements IThemeable

    Public Const ExpandedWidth As Integer = 240
    Public Const CollapsedWidth As Integer = 72

    Private Const BrandHeight As Integer = 72
    Private Const ItemHeight As Integer = 40
    Private Const ItemGap As Integer = 2
    Private Const SectionHeight As Integer = 30
    Private Const SidePad As Integer = 12

    Private Enum HitKind
        None
        ModuleItem
        PageItem
        Collapse
    End Enum

    Private Structure HitItem
        Public Kind As HitKind
        Public Index As Integer
        Public Bounds As Rectangle
    End Structure

    Private ReadOnly _modules As New List(Of AppModule)
    Private ReadOnly _pages As New List(Of SidebarItem)
    Private ReadOnly _hits As New List(Of HitItem)
    Private ReadOnly _tip As New ToolTip With {.InitialDelay = 200, .ShowAlways = True}
    Private _activeModule As AppModule = AppModule.Admin
    Private _activePageKey As String = ""
    Private _collapsed As Boolean
    Private _hover As HitItem
    Private _tipText As String = ""
    Private _brandTitle As String = "Chua Hardware"
    Private _brandSubtitle As String = "Shop system"

    Public Event ModuleClicked(sender As Object, m As AppModule)
    Public Event PageClicked(sender As Object, key As String)
    Public Event CollapsedChanged As EventHandler

    Public Sub New()
        SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or
                 ControlStyles.ResizeRedraw Or ControlStyles.UserPaint, True)
        SetStyle(ControlStyles.StandardDoubleClick, False)
        Dock = DockStyle.Left
        Width = ExpandedWidth
        BackColor = Theme.Current.Surface
        Font = Theme.FontBody
    End Sub

#Region "Public API"

    Public Sub SetModules(modules As IEnumerable(Of AppModule))
        _modules.Clear()
        If modules IsNot Nothing Then _modules.AddRange(modules)
        Relayout()
    End Sub

    Public Sub SetPages(pages As IEnumerable(Of SidebarItem))
        _pages.Clear()
        If pages IsNot Nothing Then _pages.AddRange(pages)
        Relayout()
    End Sub

    Public Sub SetBrand(title As String, subtitle As String)
        _brandTitle = If(title, "")
        _brandSubtitle = If(subtitle, "")
        Invalidate()
    End Sub

    <Browsable(False), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)>
    Public Property ActiveModule As AppModule
        Get
            Return _activeModule
        End Get
        Set(value As AppModule)
            _activeModule = value
            Invalidate()
        End Set
    End Property

    <Browsable(False), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)>
    Public Property ActivePageKey As String
        Get
            Return _activePageKey
        End Get
        Set(value As String)
            _activePageKey = If(value, "")
            Invalidate()
        End Set
    End Property

    <Category("Appearance"), DefaultValue(False)>
    Public Property Collapsed As Boolean
        Get
            Return _collapsed
        End Get
        Set(value As Boolean)
            If _collapsed = value Then Return
            _collapsed = value
            Width = If(value, CollapsedWidth, ExpandedWidth)
            SetTip("")
            Relayout()
            RaiseEvent CollapsedChanged(Me, EventArgs.Empty)
        End Set
    End Property

    ''' <summary>True when the MODULES section is shown (the role has more than one module).</summary>
    Public ReadOnly Property ShowsModules As Boolean
        Get
            Return _modules.Count > 1
        End Get
    End Property

    Public Sub ApplyTheme(p As ModulePalette) Implements IThemeable.ApplyTheme
        BackColor = p.Surface
        Invalidate()
    End Sub

    Public Shared Function ModuleIcon(m As AppModule) As String
        Select Case m
            Case AppModule.POS : Return Icons.PosModule
            Case AppModule.Inventory : Return Icons.InventoryModule
            Case AppModule.Procurement : Return Icons.ProcurementModule
            Case Else : Return Icons.AdminModule
        End Select
    End Function

#End Region

#Region "Layout"

    Private Sub Relayout()
        _hits.Clear()
        Dim x = SidePad
        Dim w = Width - SidePad * 2
        Dim y = BrandHeight

        If ShowsModules Then
            y += SectionHeight
            For i = 0 To _modules.Count - 1
                _hits.Add(New HitItem With {.Kind = HitKind.ModuleItem, .Index = i, .Bounds = New Rectangle(x, y, w, ItemHeight)})
                y += ItemHeight + ItemGap
            Next
            y += 6
        End If
        y += SectionHeight
        For i = 0 To _pages.Count - 1
            _hits.Add(New HitItem With {.Kind = HitKind.PageItem, .Index = i, .Bounds = New Rectangle(x, y, w, ItemHeight)})
            y += ItemHeight + ItemGap
        Next
        _hits.Add(New HitItem With {.Kind = HitKind.Collapse, .Bounds = New Rectangle(x, Math.Max(y + 8, Height - ItemHeight - 14), w, ItemHeight)})
        _hover = Nothing
        Invalidate()
    End Sub

    Protected Overrides Sub OnResize(e As EventArgs)
        MyBase.OnResize(e)
        Relayout()
    End Sub

    Private Function HitTest(pt As Point) As HitItem
        For Each h In _hits
            If h.Bounds.Contains(pt) Then Return h
        Next
        Return Nothing
    End Function

    Private Function ItemText(h As HitItem) As String
        Select Case h.Kind
            Case HitKind.ModuleItem : Return ModuleDisplayName(_modules(h.Index))
            Case HitKind.PageItem : Return _pages(h.Index).Text
            Case HitKind.Collapse : Return If(_collapsed, "Expand menu", "Collapse menu")
            Case Else : Return ""
        End Select
    End Function

#End Region

#Region "Mouse"

    Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
        MyBase.OnMouseMove(e)
        Dim h = HitTest(e.Location)
        If h.Kind <> _hover.Kind OrElse h.Index <> _hover.Index Then
            _hover = h
            Cursor = If(h.Kind = HitKind.None, Cursors.Default, Cursors.Hand)
            SetTip(If(_collapsed AndAlso h.Kind <> HitKind.None, ItemText(h), ""))
            Invalidate()
        End If
    End Sub

    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        MyBase.OnMouseLeave(e)
        _hover = Nothing
        SetTip("")
        Invalidate()
    End Sub

    Private Sub SetTip(text As String)
        If text = _tipText Then Return
        _tipText = text
        _tip.SetToolTip(Me, If(text.Length = 0, Nothing, text))
    End Sub

    Protected Overrides Sub OnMouseClick(e As MouseEventArgs)
        MyBase.OnMouseClick(e)
        If e.Button <> MouseButtons.Left Then Return
        Dim h = HitTest(e.Location)
        Select Case h.Kind
            Case HitKind.ModuleItem
                RaiseEvent ModuleClicked(Me, _modules(h.Index))
            Case HitKind.PageItem
                RaiseEvent PageClicked(Me, _pages(h.Index).Key)
            Case HitKind.Collapse
                Collapsed = Not _collapsed
        End Select
    End Sub

#End Region

#Region "Painting"

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g = e.Graphics
        Dim p = Theme.Current
        g.Clear(p.Surface)

        ' Divider on the right edge.
        Using pen As New Pen(p.Divider)
            g.DrawLine(pen, Width - 1, 0, Width - 1, Height)
        End Using

        PaintBrand(g, p)

        Dim y = BrandHeight
        If ShowsModules Then
            PaintSection(g, "MODULES", y)
        End If
        For Each h In _hits
            Select Case h.Kind
                Case HitKind.ModuleItem
                    Dim m = _modules(h.Index)
                    PaintItem(g, p, h, ModuleIcon(m), ModuleDisplayName(m), If(m = _activeModule, ItemState.ActiveModule, ItemState.Normal))
                Case HitKind.PageItem
                    If h.Index = 0 Then PaintSection(g, ModuleDisplayName(_activeModule).ToUpperInvariant(), h.Bounds.Y - SectionHeight)
                    Dim page = _pages(h.Index)
                    Dim active = String.Equals(page.Key, _activePageKey, StringComparison.OrdinalIgnoreCase)
                    PaintItem(g, p, h, page.Icon, page.Text, If(active, ItemState.ActivePage, ItemState.Normal))
                Case HitKind.Collapse
                    PaintItem(g, p, h, Icons.MenuToggle, "Collapse", ItemState.Normal)
            End Select
        Next
    End Sub

    Private Enum ItemState
        Normal
        ActiveModule
        ActivePage
    End Enum

    Private Sub PaintBrand(g As Graphics, p As ModulePalette)
        Dim logo As New Rectangle(If(_collapsed, (Width - 40) \ 2, SidePad + 6), (BrandHeight - 40) \ 2, 40, 40)
        g.SmoothingMode = SmoothingMode.AntiAlias
        Using path = UiHelpers.RoundedRect(New RectangleF(logo.X, logo.Y, logo.Width, logo.Height), 10.0F)
            Using b As New SolidBrush(p.Accent)
                g.FillPath(b, path)
            End Using
        End Using
        g.SmoothingMode = SmoothingMode.None
        Icons.Draw(g, Icons.Wrench, logo, Color.White, 15.0F)
        If _collapsed Then Return

        Dim textX = logo.Right + 12
        Dim textW = Math.Max(0, Width - textX - SidePad)
        Dim flags = TextFormatFlags.Left Or TextFormatFlags.SingleLine Or TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix Or TextFormatFlags.NoPadding
        TextRenderer.DrawText(g, _brandTitle, Theme.FontBodySemibold, New Rectangle(textX, logo.Y + 2, textW, 20), Theme.Ink, flags)
        TextRenderer.DrawText(g, _brandSubtitle, Theme.FontCaption, New Rectangle(textX, logo.Y + 22, textW, 16), Theme.Muted, flags)
    End Sub

    Private Sub PaintSection(g As Graphics, text As String, top As Integer)
        If _collapsed Then
            Using pen As New Pen(Theme.Current.Divider)
                g.DrawLine(pen, SidePad + 8, top + SectionHeight \ 2, Width - SidePad - 8, top + SectionHeight \ 2)
            End Using
            Return
        End If
        TextRenderer.DrawText(g, text, Theme.FontCaptionSemibold, New Rectangle(SidePad + 12, top, Width - SidePad * 2 - 12, SectionHeight),
                              Theme.Muted, TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.SingleLine Or
                              TextFormatFlags.NoPrefix Or TextFormatFlags.EndEllipsis)
    End Sub

    Private Sub PaintItem(g As Graphics, p As ModulePalette, h As HitItem, icon As String, text As String, state As ItemState)
        Dim r = h.Bounds
        Dim hovered = (h.Kind = _hover.Kind AndAlso h.Index = _hover.Index AndAlso _hover.Kind <> HitKind.None)
        Dim fill = Color.Empty
        Dim fore = Theme.TextSecondary
        Dim iconColor = Theme.Muted
        Select Case state
            Case ItemState.ActivePage
                fill = If(hovered, p.AccentHover, p.Accent)
                fore = Color.White
                iconColor = Color.White
            Case ItemState.ActiveModule
                fill = Color.White
                fore = p.Accent
                iconColor = p.Accent
            Case Else
                If hovered Then
                    fill = Theme.WithAlpha(Color.White, 150)
                    fore = Theme.Ink
                    iconColor = p.Accent
                End If
        End Select

        If Not fill.IsEmpty Then
            g.SmoothingMode = SmoothingMode.AntiAlias
            Using path = UiHelpers.RoundedRect(New RectangleF(r.X, r.Y, r.Width, r.Height), 8.0F)
                Using b As New SolidBrush(fill)
                    g.FillPath(b, path)
                End Using
                If state = ItemState.ActiveModule Then
                    Using pen As New Pen(Theme.WithAlpha(p.Accent, 40))
                        g.DrawPath(pen, path)
                    End Using
                End If
            End Using
            g.SmoothingMode = SmoothingMode.None
        End If

        Dim iconRect = If(_collapsed, r, New Rectangle(r.X + 8, r.Y, 28, r.Height))
        Icons.Draw(g, icon, iconRect, iconColor, 11.5F)
        If Not _collapsed Then
            Dim font = If(state = ItemState.Normal, Theme.FontBody, Theme.FontBodySemibold)
            TextRenderer.DrawText(g, text, font, New Rectangle(r.X + 44, r.Y, r.Width - 52, r.Height), fore,
                                  TextFormatFlags.Left Or TextFormatFlags.VerticalCenter Or TextFormatFlags.SingleLine Or
                                  TextFormatFlags.EndEllipsis Or TextFormatFlags.NoPrefix)
        End If
    End Sub

#End Region

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then _tip.Dispose()
        MyBase.Dispose(disposing)
    End Sub

End Class
