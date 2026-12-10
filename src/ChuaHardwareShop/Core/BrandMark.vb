Option Strict On
Option Explicit On

Imports System.Drawing.Drawing2D

''' <summary>
''' The Chua Hardware logo mark (logo/ folder): a tall hexagon with a square notch cut from its
''' right side, forming a "C". Drawn as a vector path so it stays sharp at any size, on screen and
''' on paper. The app icon (taskbar, title bar, .exe) is Assets\Brand\app.ico, built from
''' logo\Chua Hardware app icon.png.
''' </summary>
Public NotInheritable Class BrandMark

    Private Sub New()
    End Sub

    ''' <summary>The brand indigo (#5B5BD6), the same as the Admin accent.</summary>
    Public Shared ReadOnly BrandColor As Color = Theme.FromHex("#5B5BD6")

    ''' <summary>Width ÷ height of the mark (640 × 921 in the 1024 px source art).</summary>
    Public Const AspectRatio As Single = 640.0F / 921.0F

    ' Outline in a 1 × 1 box, measured from logo\Chua Hardware mark.png, clockwise from the top point.
    Private Shared ReadOnly Outline As PointF() = {
        New PointF(0.5F, 0.0F),
        New PointF(1.0F, 0.1998F),
        New PointF(1.0F, 0.3149F),
        New PointF(0.6F, 0.3149F),
        New PointF(0.6F, 0.6862F),
        New PointF(1.0F, 0.6862F),
        New PointF(1.0F, 0.8013F),
        New PointF(0.5F, 1.0F),
        New PointF(0.0F, 0.8013F),
        New PointF(0.0F, 0.1998F)
    }

    Private Shared _icon As Icon

    ''' <summary>The largest rectangle with the mark's proportions, centered in <paramref name="bounds"/>.</summary>
    Public Shared Function FitBounds(bounds As RectangleF) As RectangleF
        Dim h = Math.Min(bounds.Height, bounds.Width / AspectRatio)
        Dim w = h * AspectRatio
        Return New RectangleF(bounds.X + (bounds.Width - w) / 2.0F, bounds.Y + (bounds.Height - h) / 2.0F, w, h)
    End Function

    ''' <summary>The mark's outline fitted into <paramref name="bounds"/> (kept in proportion, centered).</summary>
    Public Shared Function CreatePath(bounds As RectangleF) As GraphicsPath
        Dim r = FitBounds(bounds)
        Dim pts = Outline.Select(Function(pt) New PointF(r.X + pt.X * r.Width, r.Y + pt.Y * r.Height)).ToArray()
        Dim path As New GraphicsPath()
        path.AddPolygon(pts)
        Return path
    End Function

    ''' <summary>Fills the mark in <paramref name="color"/>, fitted into <paramref name="bounds"/>.</summary>
    Public Shared Sub Draw(g As Graphics, bounds As RectangleF, color As Color)
        Dim oldMode = g.SmoothingMode
        g.SmoothingMode = SmoothingMode.AntiAlias
        Using path = CreatePath(bounds), b As New SolidBrush(color)
            g.FillPath(b, path)
        End Using
        g.SmoothingMode = oldMode
    End Sub

    ''' <summary>
    ''' The app-icon look: a rounded tile in <paramref name="tileColor"/> with the white mark inside,
    ''' sized like logo\Chua Hardware app icon.png (mark ≈ 56 % of the tile height).
    ''' </summary>
    Public Shared Sub DrawTile(g As Graphics, tile As RectangleF, tileColor As Color, Optional radius As Single = 10.0F)
        Dim oldMode = g.SmoothingMode
        g.SmoothingMode = SmoothingMode.AntiAlias
        Using path = UiHelpers.RoundedRect(tile, radius), b As New SolidBrush(tileColor)
            g.FillPath(b, path)
        End Using
        g.SmoothingMode = oldMode
        Dim markH = tile.Height * 0.56F
        Draw(g, New RectangleF(tile.X, tile.Y + (tile.Height - markH) / 2.0F, tile.Width, markH), Color.White)
    End Sub

    ''' <summary>The app icon for window title bars and the taskbar; Nothing if the resource is missing.</summary>
    Public Shared ReadOnly Property AppIcon As Icon
        Get
            If _icon Is Nothing Then
                Using s = GetType(BrandMark).Assembly.GetManifestResourceStream("ChuaHardwareShop.app.ico")
                    If s IsNot Nothing Then _icon = New Icon(s)
                End Using
            End If
            Return _icon
        End Get
    End Property

End Class
