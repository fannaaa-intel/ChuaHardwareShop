Option Strict On
Option Explicit On

Imports System.ComponentModel

''' <summary>
''' Card title bar: title (12 pt semibold) with an optional Muted subtitle, and an
''' <see cref="Actions"/> strip on the right for chips, links or icon buttons.
''' Docks to the top of its card; 48 px high with a subtitle, 30 px without.
''' </summary>
Public Class CardHeader
    Inherits Panel

    Private _title As String = ""
    Private _subtitle As String = ""

    ''' <summary>Right-aligned strip for chips, "View all" links and icon buttons.</summary>
    Public ReadOnly Property Actions As FlowLayoutPanel

    Public Sub New()
        SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or
                 ControlStyles.ResizeRedraw Or ControlStyles.UserPaint, True)
        Dock = DockStyle.Top
        BackColor = Theme.Card
        Margin = Padding.Empty
        Actions = New FlowLayoutPanel With {
            .Dock = DockStyle.Right,
            .AutoSize = True,
            .AutoSizeMode = AutoSizeMode.GrowAndShrink,
            .WrapContents = False,
            .FlowDirection = FlowDirection.LeftToRight,
            .BackColor = Theme.Card,
            .Margin = Padding.Empty,
            .Padding = Padding.Empty
        }
        Controls.Add(Actions)
        AddHandler Actions.ControlAdded, Sub(s, e) PerformLayout()
        UpdateHeight()
    End Sub

    <Category("Appearance"), DefaultValue("")>
    Public Property Title As String
        Get
            Return _title
        End Get
        Set(value As String)
            _title = If(value, "")
            Invalidate()
        End Set
    End Property

    <Category("Appearance"), DefaultValue("")>
    Public Property Subtitle As String
        Get
            Return _subtitle
        End Get
        Set(value As String)
            _subtitle = If(value, "")
            UpdateHeight()
            Invalidate()
        End Set
    End Property

    Private Sub UpdateHeight()
        Height = If(_subtitle.Length > 0, 48, 30)
    End Sub

    ''' <summary>Centers the action strip vertically on the title block.</summary>
    Protected Overrides Sub OnLayout(e As LayoutEventArgs)
        If Actions Is Nothing Then
            MyBase.OnLayout(e)
            Return
        End If
        Dim tallest = 0
        For Each c As Control In Actions.Controls
            If c.Visible Then tallest = Math.Max(tallest, c.Height + c.Margin.Vertical)
        Next
        Dim top = Math.Max(0, (Height - tallest) \ 2 - 4)
        If Actions.Padding.Top <> top Then Actions.Padding = New Padding(0, top, 0, 0)
        MyBase.OnLayout(e)
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g = e.Graphics
        g.Clear(BackColor)
        Dim textWidth = Math.Max(0, Width - If(Actions.Visible, Actions.Width + 8, 0))
        Dim flags = TextFormatFlags.Left Or TextFormatFlags.SingleLine Or TextFormatFlags.EndEllipsis Or
                    TextFormatFlags.NoPrefix Or TextFormatFlags.NoPadding
        TextRenderer.DrawText(g, _title, Theme.FontCardTitle, New Rectangle(0, 0, textWidth, 24), Theme.Ink,
                              flags Or TextFormatFlags.VerticalCenter)
        If _subtitle.Length > 0 Then
            TextRenderer.DrawText(g, _subtitle, Theme.FontCaption, New Rectangle(0, 25, textWidth, 18), Theme.Muted,
                                  flags Or TextFormatFlags.VerticalCenter)
        End If
    End Sub

End Class
