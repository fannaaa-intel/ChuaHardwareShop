Option Strict On
Option Explicit On

''' <summary>
''' Stand-in for a page that a later phase builds: a centered card that says which phase
''' delivers it and what it will do.
''' </summary>
Public Class PlaceholderPage
    Inherits PageBase

    Private ReadOnly _card As New ShadowPanel With {.HoverEnabled = False, .Size = New Size(560, 320)}
    Private ReadOnly _empty As New EmptyState With {.Dock = DockStyle.Fill}

    ''' <param name="phase">Plan.md phase that builds the page.</param>
    ''' <param name="description">One or two sentences on what the page will do.</param>
    ''' <param name="icon">Glyph from <see cref="Icons"/>.</param>
    ''' <param name="actionText">Optional button caption.</param>
    ''' <param name="action">Runs when the button is clicked.</param>
    Public Sub New(phase As Integer, description As String, icon As String,
                   Optional actionText As String = Nothing, Optional action As Action = Nothing)
        _empty.Icon = icon
        _empty.Title = "Coming in Phase " & phase
        _empty.Message = description
        If action IsNot Nothing AndAlso Not String.IsNullOrEmpty(actionText) Then
            _empty.ActionText = actionText
            AddHandler _empty.ActionClicked, Sub(s, e) action()
        End If
        _card.Padding = New Padding(24)
        _card.Controls.Add(_empty)
        Controls.Add(_card)
        AutoScroll = True
        ModernScroll.Attach(Me)
    End Sub

    ''' <summary>Placeholder without a phase-specific action.</summary>
    Public Sub New()
        Me.New(0, "This page is not built yet.", Icons.Empty)
    End Sub

    Protected Overrides Sub OnLayout(e As LayoutEventArgs)
        MyBase.OnLayout(e)
        ' PageBase's constructor sets Font, which lays out before this class's fields exist.
        If _card Is Nothing Then Return
        Dim w =Math.Min(560, Math.Max(320, ClientSize.Width - 48))
        _card.SetBounds(Math.Max(16, (ClientSize.Width - w) \ 2), Math.Max(16, (ClientSize.Height - _card.Height) \ 2 - 30), w, _card.Height)
    End Sub

    Protected Overrides Sub OnResize(e As EventArgs)
        MyBase.OnResize(e)
        PerformLayout()
    End Sub

End Class
