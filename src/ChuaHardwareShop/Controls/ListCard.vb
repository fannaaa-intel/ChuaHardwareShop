Option Strict On
Option Explicit On

Imports System.ComponentModel
Imports System.Drawing.Drawing2D

''' <summary>One row of a <see cref="ListCard"/>.</summary>
Public Class ListCardRow
    Public Property Icon As String = Icons.Info
    ''' <summary>Glyph color; the circle behind it is a light tint of it. Empty = module accent.</summary>
    Public Property IconColor As Color = Color.Empty
    Public Property Title As String = ""
    Public Property Subtitle As String = ""
    ''' <summary>Up to two letters drawn on the tinted circle instead of <see cref="Icon"/> (a user avatar: "MS").</summary>
    Public Property Initials As String = ""
    ''' <summary>Right-aligned value, shown when there is no badge.</summary>
    Public Property Value As String = ""
    ''' <summary>Draws <see cref="Value"/> small and muted (a time such as "5 min ago") instead of bold ink.</summary>
    Public Property ValueMuted As Boolean
    ''' <summary>Right-aligned status pill. Empty = show <see cref="Value"/> instead.</summary>
    Public Property BadgeText As String = ""
    Public Property Badge As BadgeKind = BadgeKind.Neutral
    ''' <summary>Anything the page needs back in <see cref="ListCard.RowClicked"/>.</summary>
    Public Property Tag As Object
End Class

Public Class ListCardRowEventArgs
    Inherits EventArgs
    Public Sub New(row As ListCardRow, index As Integer)
        Me.Row = row
        Me.Index = index
    End Sub
    Public ReadOnly Property Row As ListCardRow
    Public ReadOnly Property Index As Integer
End Class

''' <summary>
''' Card with a title, a "View all" link and owner-drawn rows (Plan.md 7.1): tinted icon circle,
''' title + subtitle, right-aligned value or badge. Rows are 52 px high and scroll when needed.
''' </summary>
Public Class ListCard
    Inherits ShadowPanel

    Private ReadOnly _header As New CardHeader()
    Private ReadOnly _viewAll As New LinkLabel With {
        .Text = "View all", .AutoSize = True, .Font = Theme.FontLabelSemibold,
        .LinkBehavior = LinkBehavior.HoverUnderline, .Margin = New Padding(0, 2, 0, 0), .BackColor = Color.Transparent
    }
    Private ReadOnly _rowsView As New RowsView(Me)
    Private ReadOnly _empty As New EmptyState With {.Dock = DockStyle.Fill, .Visible = False, .Icon = Icons.Check}
    Private ReadOnly _rows As New List(Of ListCardRow)
    Private _isLoading As Boolean

    Public Event ViewAllClicked As EventHandler
    Public Event RowClicked As EventHandler(Of ListCardRowEventArgs)

    Public Sub New()
        Dim body As New Panel With {.Dock = DockStyle.Fill, .BackColor = Theme.Card, .Padding = New Padding(0, 6, 0, 0)}
        body.Controls.Add(_rowsView)
        body.Controls.Add(_empty)
        Controls.Add(body)
        Controls.Add(_header)
        _header.Actions.Controls.Add(_viewAll)
        AddHandler _viewAll.LinkClicked, Sub(s, e) RaiseEvent ViewAllClicked(Me, EventArgs.Empty)
        EmptyMessage = "All clear. Nothing needs attention."
        ApplyLinkColors(Theme.Current)
    End Sub

#Region "Properties"

    <Category("Appearance")>
    Public Property Title As String
        Get
            Return _header.Title
        End Get
        Set(value As String)
            _header.Title = value
        End Set
    End Property

    <Category("Appearance")>
    Public Property Subtitle As String
        Get
            Return _header.Subtitle
        End Get
        Set(value As String)
            _header.Subtitle = value
        End Set
    End Property

    ''' <summary>The title bar; put extra buttons in <c>Header.Actions</c> (they show before "View all").</summary>
    <Browsable(False)>
    Public ReadOnly Property Header As CardHeader
        Get
            Return _header
        End Get
    End Property

    <Category("Behavior"), DefaultValue(True)>
    Public Property ShowViewAll As Boolean
        Get
            Return _viewAll.Visible
        End Get
        Set(value As Boolean)
            _viewAll.Visible = value
        End Set
    End Property

    <Category("Appearance")>
    Public Property EmptyMessage As String
        Get
            Return _empty.Message
        End Get
        Set(value As String)
            _empty.Message = value
        End Set
    End Property

    <Browsable(False)>
    Public ReadOnly Property Rows As IReadOnlyList(Of ListCardRow)
        Get
            Return _rows.AsReadOnly()
        End Get
    End Property

    <Browsable(False), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)>
    Public Property IsLoading As Boolean
        Get
            Return _isLoading
        End Get
        Set(value As Boolean)
            _isLoading = value
            UpdateView()
        End Set
    End Property

#End Region

    Public Sub SetRows(rows As IEnumerable(Of ListCardRow))
        _rows.Clear()
        If rows IsNot Nothing Then _rows.AddRange(rows)
        UpdateView()
    End Sub

    Private Sub UpdateView()
        Dim showEmpty = Not _isLoading AndAlso _rows.Count = 0
        _empty.Visible = showEmpty
        _rowsView.Visible = Not showEmpty
        _rowsView.RefreshRows()
    End Sub

    Public Overrides Sub ApplyTheme(p As ModulePalette)
        MyBase.ApplyTheme(p)
        ApplyLinkColors(p)
        _rowsView.Invalidate()
    End Sub

    Private Sub ApplyLinkColors(p As ModulePalette)
        _viewAll.LinkColor = p.Accent
        _viewAll.ActiveLinkColor = p.AccentPressed
        _viewAll.VisitedLinkColor = p.Accent
    End Sub

    Private Sub OnRowClicked(index As Integer)
        RaiseEvent RowClicked(Me, New ListCardRowEventArgs(_rows(index), index))
    End Sub

#Region "Rows view"

    ''' <summary>Owner-drawn, scrollable list of rows.</summary>
    Private NotInheritable Class RowsView
        Inherits Panel

        Private Const RowHeight As Integer = 52
        Private Const CircleSize As Integer = 36
        Private ReadOnly _owner As ListCard
        Private ReadOnly _timer As New Timer With {.Interval = 40}
        Private _hover As Integer = -1

        Public Sub New(owner As ListCard)
            _owner = owner
            SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or
                     ControlStyles.ResizeRedraw Or ControlStyles.UserPaint, True)
            Dock = DockStyle.Fill
            BackColor = Theme.Card
            AutoScroll = True
            ModernScroll.Attach(Me)
            AddHandler _timer.Tick, Sub(s, e) Invalidate()
        End Sub

        Public Sub RefreshRows()
            Dim count = If(_owner._isLoading, 0, _owner._rows.Count)
            AutoScrollMinSize = New Size(0, count * RowHeight)
            _hover = -1
            _timer.Enabled = _owner._isLoading
            Cursor = If(count > 0, Cursors.Hand, Cursors.Default)
            Invalidate()
        End Sub

        Private Function RowAt(pt As Point) As Integer
            If _owner._isLoading Then Return -1
            Dim i = (pt.Y - AutoScrollPosition.Y) \ RowHeight
            Return If(i >= 0 AndAlso i < _owner._rows.Count, i, -1)
        End Function

        Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
            MyBase.OnMouseMove(e)
            Dim i = RowAt(e.Location)
            If i <> _hover Then
                _hover = i
                Invalidate()
            End If
        End Sub

        Protected Overrides Sub OnMouseLeave(e As EventArgs)
            MyBase.OnMouseLeave(e)
            _hover = -1
            Invalidate()
        End Sub

        Protected Overrides Sub OnMouseClick(e As MouseEventArgs)
            MyBase.OnMouseClick(e)
            Dim i = RowAt(e.Location)
            If i >= 0 AndAlso e.Button = MouseButtons.Left Then _owner.OnRowClicked(i)
        End Sub

        Protected Overrides Sub OnScroll(se As ScrollEventArgs)
            MyBase.OnScroll(se)
            Invalidate()
        End Sub

        Protected Overrides Sub OnMouseWheel(e As MouseEventArgs)
            MyBase.OnMouseWheel(e)
            Invalidate()
        End Sub

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g = e.Graphics
            g.Clear(BackColor)
            Dim p = Theme.Current
            Dim w = ClientSize.Width

            If _owner._isLoading Then
                For i = 0 To 3
                    Dim y = i * RowHeight + (RowHeight - CircleSize) \ 2
                    SkeletonBlock.PaintSkeleton(g, New Rectangle(0, y, CircleSize, CircleSize), CircleSize \ 2)
                    SkeletonBlock.PaintSkeleton(g, New Rectangle(CircleSize + 12, y + 4, Math.Max(10, w \ 2 - 40), 11), 5)
                    SkeletonBlock.PaintSkeleton(g, New Rectangle(CircleSize + 12, y + 21, Math.Max(10, w \ 3 - 40), 9), 4)
                Next
                Return
            End If

            Dim offsetY = AutoScrollPosition.Y     ' TextRenderer ignores transforms: add the offset by hand.
            Dim first = Math.Max(0, -offsetY \ RowHeight)
            Dim last = Math.Min(_owner._rows.Count - 1, (-offsetY + ClientSize.Height) \ RowHeight)
            For i = first To last
                Dim row = _owner._rows(i)
                Dim top = offsetY + i * RowHeight
                Dim rect As New Rectangle(0, top, w, RowHeight)

                If i = _hover Then
                    g.SmoothingMode = SmoothingMode.AntiAlias
                    Using path = UiHelpers.RoundedRect(New RectangleF(-6, top + 2, w + 12, RowHeight - 4), 8.0F)
                        Using b As New SolidBrush(Theme.HoverFill)
                            g.FillPath(b, path)
                        End Using
                    End Using
                End If
                If i < _owner._rows.Count - 1 Then
                    Using pen As New Pen(Theme.GridLine)
                        g.DrawLine(pen, CircleSize + 12, rect.Bottom - 1, w, rect.Bottom - 1)
                    End Using
                End If

                ' Icon circle in a light tint of the icon color.
                Dim iconColor = If(row.IconColor.IsEmpty, p.Accent, row.IconColor)
                Dim circle As New Rectangle(0, top + (RowHeight - CircleSize) \ 2, CircleSize, CircleSize)
                g.SmoothingMode = SmoothingMode.AntiAlias
                Using b As New SolidBrush(Theme.Blend(iconColor, Color.White, 0.86))
                    g.FillEllipse(b, circle)
                End Using
                g.SmoothingMode = SmoothingMode.None
                If String.IsNullOrEmpty(row.Initials) Then
                    Icons.Draw(g, row.Icon, circle, iconColor, 12.0F)
                Else
                    TextRenderer.DrawText(g, row.Initials, Theme.FontLabelSemibold, circle, iconColor,
                                          TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or
                                          TextFormatFlags.SingleLine Or TextFormatFlags.NoPrefix Or TextFormatFlags.NoPadding)
                End If

                ' Right side: badge or value.
                Dim right = w
                If Not String.IsNullOrEmpty(row.BadgeText) Then
                    Dim size = StatusBadge.MeasureBadge(row.BadgeText, Theme.FontCaptionSemibold)
                    Dim badgeRect As New Rectangle(w - size.Width, top + (RowHeight - size.Height) \ 2, size.Width, size.Height)
                    StatusBadge.DrawBadge(g, badgeRect, row.BadgeText, row.Badge)
                    right = badgeRect.X - 10
                ElseIf Not String.IsNullOrEmpty(row.Value) Then
                    Dim valueFont = If(row.ValueMuted, Theme.FontCaption, Theme.FontBodySemibold)
                    Dim size = TextRenderer.MeasureText(row.Value, valueFont)
                    TextRenderer.DrawText(g, row.Value, valueFont, New Rectangle(w - size.Width, top, size.Width, RowHeight),
                                          If(row.ValueMuted, Theme.Muted, Theme.Ink),
                                          TextFormatFlags.VerticalCenter Or TextFormatFlags.Right Or TextFormatFlags.SingleLine Or TextFormatFlags.NoPrefix)
                    right = w - size.Width - 10
                End If

                Dim textX = CircleSize + 12
                Dim textW = Math.Max(0, right - textX)
                Dim flags = TextFormatFlags.Left Or TextFormatFlags.SingleLine Or TextFormatFlags.EndEllipsis Or
                            TextFormatFlags.NoPrefix Or TextFormatFlags.NoPadding
                If String.IsNullOrEmpty(row.Subtitle) Then
                    TextRenderer.DrawText(g, row.Title, Theme.FontBodySemibold, New Rectangle(textX, top, textW, RowHeight), Theme.Ink,
                                          flags Or TextFormatFlags.VerticalCenter)
                Else
                    TextRenderer.DrawText(g, row.Title, Theme.FontBodySemibold, New Rectangle(textX, top + 8, textW, 19), Theme.Ink, flags)
                    TextRenderer.DrawText(g, row.Subtitle, Theme.FontCaption, New Rectangle(textX, top + 28, textW, 17), Theme.Muted, flags)
                End If
            Next
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then
                _timer.Stop()
                _timer.Dispose()
            End If
            MyBase.Dispose(disposing)
        End Sub
    End Class

#End Region

End Class
