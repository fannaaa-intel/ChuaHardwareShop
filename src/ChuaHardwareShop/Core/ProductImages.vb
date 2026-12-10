Option Strict On
Option Explicit On

Imports System.Drawing.Drawing2D
Imports System.Drawing.Imaging
Imports System.IO

''' <summary>
''' Product photos: turns an uploaded picture (file, drag and drop, clipboard) into the JPEG that is stored, keeps
''' decoded thumbnails in memory for the gallery, and paints photos and the no-photo placeholder.
''' </summary>
Public NotInheritable Class ProductImages

    ''' <summary>Picture formats Windows can read without extra codecs.</summary>
    Public Shared ReadOnly SupportedExtensions As String() = {".jpg", ".jpeg", ".jpe", ".jfif", ".png", ".bmp", ".gif", ".tif", ".tiff"}

    ''' <summary>Filter for the Open dialog.</summary>
    Public Const FileFilter As String =
        "Pictures (*.jpg; *.jpeg; *.png; *.bmp; *.gif; *.tif)|*.jpg;*.jpeg;*.jpe;*.jfif;*.png;*.bmp;*.gif;*.tif;*.tiff|All files (*.*)|*.*"

    Public Const MaxSourceBytes As Integer = 30 * 1024 * 1024   ' phone photos are 3–12 MB
    Public Const MaxSide As Integer = 800                        ' stored JPEG, longest side
    Public Const MinSide As Integer = 64
    Private Const MaxStoredBytes As Integer = 700 * 1024         ' stays under XAMPP's default 1 MB max_allowed_packet
    Private Const ThumbSide As Integer = 440

    Private Shared ReadOnly _repo As New ProductImageRepository()
    Private Shared ReadOnly _thumbs As New Dictionary(Of String, Image)
    Private Shared ReadOnly _lock As New Object()

    Private Sub New()
    End Sub

#Region "Upload: file / image -> stored JPEG"

    ''' <summary>True when the file name ends in a supported picture extension.</summary>
    Public Shared Function IsSupportedFile(path As String) As Boolean
        Return Not String.IsNullOrEmpty(path) AndAlso
               SupportedExtensions.Contains(IO.Path.GetExtension(path).ToLowerInvariant())
    End Function

    ''' <summary>
    ''' Reads a picture file and returns the JPEG to store. Throws <see cref="BusinessRuleException"/> with a message
    ''' for the user when the file cannot be used.
    ''' </summary>
    Public Shared Function PrepareFromFile(path As String) As Byte()
        Dim ext = IO.Path.GetExtension(If(path, "")).ToLowerInvariant()
        If ext = ".webp" OrElse ext = ".heic" OrElse ext = ".heif" OrElse ext = ".avif" Then
            Throw New BusinessRuleException(ext.TrimStart("."c).ToUpperInvariant() & " pictures cannot be read here. " &
                                            "Save the picture as JPG or PNG first (open it and use Save as, or take a screenshot).")
        End If
        Dim info As New FileInfo(path)
        If Not info.Exists Then Throw New BusinessRuleException("The picture file was not found.")
        If info.Length = 0 Then Throw New BusinessRuleException("The picture file is empty.")
        If info.Length > MaxSourceBytes Then
            Throw New BusinessRuleException("The picture is too large (" & (info.Length \ (1024 * 1024)) & " MB). Use one under 30 MB.")
        End If
        Dim bytes = File.ReadAllBytes(path)
        Try
            Using ms As New MemoryStream(bytes), img = Image.FromStream(ms, True, True)
                Return PrepareFromImage(img)
            End Using
        Catch ex As ArgumentException
            Throw New BusinessRuleException(IO.Path.GetFileName(path) & " is not a picture this computer can read. Use a JPG or PNG file.")
        Catch ex As OutOfMemoryException
            Throw New BusinessRuleException(IO.Path.GetFileName(path) & " is not a picture this computer can read. Use a JPG or PNG file.")
        End Try
    End Function

    ''' <summary>
    ''' Turns any picture (from a file or the clipboard) into the stored JPEG: rotated upright (camera EXIF),
    ''' transparency on white, longest side at most <see cref="MaxSide"/> px.
    ''' </summary>
    Public Shared Function PrepareFromImage(source As Image) As Byte()
        If source Is Nothing Then Throw New BusinessRuleException("There is no picture.")
        If source.Width < MinSide OrElse source.Height < MinSide Then
            Throw New BusinessRuleException("The picture is too small (" & source.Width & " x " & source.Height &
                                            " px). Use one at least " & MinSide & " px on each side.")
        End If
        Dim rotate = OrientationFix(source)
        Dim scale = Math.Min(1.0, MaxSide / Math.Max(source.Width, source.Height))
        Dim w = Math.Max(1, CInt(Math.Round(source.Width * scale)))
        Dim h = Math.Max(1, CInt(Math.Round(source.Height * scale)))
        Using bmp As New Bitmap(w, h, PixelFormat.Format24bppRgb)
            bmp.SetResolution(96, 96)
            Using g = Graphics.FromImage(bmp)
                g.Clear(Color.White)
                g.InterpolationMode = InterpolationMode.HighQualityBicubic
                g.PixelOffsetMode = PixelOffsetMode.HighQuality
                g.SmoothingMode = SmoothingMode.HighQuality
                g.CompositingQuality = CompositingQuality.HighQuality
                Using attrs As New ImageAttributes()
                    attrs.SetWrapMode(WrapMode.TileFlipXY)   ' no dark fringe at the edges
                    g.DrawImage(source, New Rectangle(0, 0, w, h), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, attrs)
                End Using
            End Using
            If rotate <> RotateFlipType.RotateNoneFlipNone Then bmp.RotateFlip(rotate)
            For Each quality In {88L, 80L, 70L, 60L}
                Dim jpeg = EncodeJpeg(bmp, quality)
                If jpeg.Length <= MaxStoredBytes Then Return jpeg
            Next
            Throw New BusinessRuleException("The picture could not be made small enough to save. Try a simpler photo.")
        End Using
    End Function

    ''' <summary>The rotation that makes a camera photo upright (EXIF tag 0x0112).</summary>
    Private Shared Function OrientationFix(img As Image) As RotateFlipType
        Const OrientationTag As Integer = &H112
        If Not img.PropertyIdList.Contains(OrientationTag) Then Return RotateFlipType.RotateNoneFlipNone
        Dim item = img.GetPropertyItem(OrientationTag)
        If item.Value Is Nothing OrElse item.Value.Length = 0 Then Return RotateFlipType.RotateNoneFlipNone
        Select Case item.Value(0)
            Case 2 : Return RotateFlipType.RotateNoneFlipX
            Case 3 : Return RotateFlipType.Rotate180FlipNone
            Case 4 : Return RotateFlipType.Rotate180FlipX
            Case 5 : Return RotateFlipType.Rotate90FlipX
            Case 6 : Return RotateFlipType.Rotate90FlipNone
            Case 7 : Return RotateFlipType.Rotate270FlipX
            Case 8 : Return RotateFlipType.Rotate270FlipNone
            Case Else : Return RotateFlipType.RotateNoneFlipNone
        End Select
    End Function

    Private Shared Function EncodeJpeg(bmp As Bitmap, quality As Long) As Byte()
        Dim codec = ImageCodecInfo.GetImageEncoders().First(Function(c) c.FormatID = ImageFormat.Jpeg.Guid)
        Using ps As New EncoderParameters(1), ms As New MemoryStream()
            ps.Param(0) = New EncoderParameter(Imaging.Encoder.Quality, quality)
            bmp.Save(ms, codec, ps)
            Return ms.ToArray()
        End Using
    End Function

    ''' <summary>Decodes stored bytes into an image that does not depend on the stream.</summary>
    Public Shared Function Decode(bytes As Byte()) As Image
        If bytes Is Nothing OrElse bytes.Length = 0 Then Return Nothing
        Try
            Using ms As New MemoryStream(bytes), img = Image.FromStream(ms)
                Return New Bitmap(img)
            End Using
        Catch ex As ArgumentException
            Return Nothing
        End Try
    End Function

#End Region

#Region "Loading and the thumbnail cache"

    ''' <summary>The full stored photo of a product (worker thread), or Nothing.</summary>
    Public Shared Function LoadPhoto(productId As Integer) As Image
        Return Decode(_repo.GetImage(productId))
    End Function

    ''' <summary>The stored JPEG bytes of a product (worker thread), or Nothing.</summary>
    Public Shared Function LoadBytes(productId As Integer) As Byte()
        Return _repo.GetImage(productId)
    End Function

    Private Shared Function CacheKey(p As Product) As String
        Return p.ProductId.ToString(Globalization.CultureInfo.InvariantCulture) & ":" &
               If(p.ImageUpdatedAt.HasValue, p.ImageUpdatedAt.Value.Ticks.ToString(Globalization.CultureInfo.InvariantCulture), "0")
    End Function

    ''' <summary>The cached thumbnail of <paramref name="p"/>, or Nothing when it is not loaded (or there is no photo).</summary>
    Public Shared Function TryGetThumbnail(p As Product) As Image
        If p Is Nothing OrElse Not p.HasImage Then Return Nothing
        SyncLock _lock
            Dim img As Image = Nothing
            Return If(_thumbs.TryGetValue(CacheKey(p), img), img, Nothing)
        End SyncLock
    End Function

    ''' <summary>
    ''' Loads the thumbnails of <paramref name="products"/> that are not cached yet (worker thread).
    ''' Returns True when anything new was loaded.
    ''' </summary>
    Public Shared Function LoadThumbnails(products As IEnumerable(Of Product)) As Boolean
        Dim missing As List(Of Product)
        SyncLock _lock
            missing = products.Where(Function(p) p.HasImage AndAlso Not _thumbs.ContainsKey(CacheKey(p))).ToList()
        End SyncLock
        If missing.Count = 0 Then Return False
        Dim bytes = _repo.GetImages(missing.Select(Function(p) p.ProductId))
        Dim decoded As New Dictionary(Of String, Image)
        For Each p In missing
            Dim data As Byte() = Nothing
            If Not bytes.TryGetValue(p.ProductId, data) Then Continue For
            Using full = Decode(data)
                If full IsNot Nothing Then decoded(CacheKey(p)) = MakeThumbnail(full)
            End Using
        Next
        SyncLock _lock
            For Each kv In decoded
                ' Drop older versions of the same product.
                Dim prefix = kv.Key.Substring(0, kv.Key.IndexOf(":"c) + 1)
                For Each stale In _thumbs.Keys.Where(Function(k) k.StartsWith(prefix, StringComparison.Ordinal) AndAlso k <> kv.Key).ToList()
                    _thumbs(stale).Dispose()
                    _thumbs.Remove(stale)
                Next
                If Not _thumbs.ContainsKey(kv.Key) Then _thumbs(kv.Key) = kv.Value Else kv.Value.Dispose()
            Next
        End SyncLock
        Return decoded.Count > 0
    End Function

    Private Shared Function MakeThumbnail(full As Image) As Image
        Dim scale = Math.Min(1.0, ThumbSide / Math.Max(full.Width, full.Height))
        Dim w = Math.Max(1, CInt(full.Width * scale)), h = Math.Max(1, CInt(full.Height * scale))
        Dim bmp As New Bitmap(w, h, PixelFormat.Format32bppPArgb)
        Using g = Graphics.FromImage(bmp)
            g.InterpolationMode = InterpolationMode.HighQualityBicubic
            g.PixelOffsetMode = PixelOffsetMode.HighQuality
            g.DrawImage(full, 0, 0, w, h)
        End Using
        Return bmp
    End Function

#End Region

#Region "Painting"

    ' Calm, distinct hues for the no-photo placeholder, picked by category.
    Private Shared ReadOnly PlaceholderHues As Color() = {
        Theme.FromHex("#0EA5E9"), Theme.FromHex("#6366F1"), Theme.FromHex("#10B981"), Theme.FromHex("#F59E0B"),
        Theme.FromHex("#EC4899"), Theme.FromHex("#8B5CF6"), Theme.FromHex("#14B8A6"), Theme.FromHex("#F97316")
    }

    ''' <summary>The color that stands for a category (placeholder tiles, category dots).</summary>
    Public Shared Function CategoryColor(categoryId As Integer) As Color
        Return PlaceholderHues(Math.Abs(categoryId - 1) Mod PlaceholderHues.Length)
    End Function

    ''' <summary>
    ''' Draws <paramref name="img"/> into <paramref name="rect"/>: it fills the area when the shapes are close,
    ''' otherwise it fits inside with a margin (tall tanks, wide pipe rolls), so nothing important is cut off.
    ''' </summary>
    Public Shared Sub DrawPhoto(g As Graphics, img As Image, rect As Rectangle)
        If img Is Nothing OrElse rect.Width <= 0 OrElse rect.Height <= 0 Then Return
        Dim oldMode = g.InterpolationMode
        g.InterpolationMode = InterpolationMode.HighQualityBicubic
        Dim imgRatio = img.Width / CDbl(img.Height)
        Dim boxRatio = rect.Width / CDbl(rect.Height)
        Dim diff = Math.Max(imgRatio, boxRatio) / Math.Min(imgRatio, boxRatio)
        If diff <= 1.3 Then
            ' cover: crop the source to the box shape
            Dim src As RectangleF
            If imgRatio > boxRatio Then
                Dim sw = img.Height * boxRatio
                src = New RectangleF(CSng((img.Width - sw) / 2), 0, CSng(sw), img.Height)
            Else
                Dim sh = img.Width / boxRatio
                src = New RectangleF(0, CSng((img.Height - sh) / 2), img.Width, CSng(sh))
            End If
            g.DrawImage(img, rect, src, GraphicsUnit.Pixel)
        Else
            ' contain, with a small margin
            Dim inner = Rectangle.Inflate(rect, -8, -8)
            Dim scale = Math.Min(inner.Width / CDbl(img.Width), inner.Height / CDbl(img.Height))
            Dim w = CInt(img.Width * scale), h = CInt(img.Height * scale)
            g.DrawImage(img, New Rectangle(inner.X + (inner.Width - w) \ 2, inner.Y + (inner.Height - h) \ 2, w, h))
        End If
        g.InterpolationMode = oldMode
    End Sub

    ''' <summary>Two letters for a product without a photo: "Portland Cement Type 1" -> "PC".</summary>
    Public Shared Function Monogram(name As String) As String
        Dim words = If(name, "").Split({" "c, "-"c, "/"c}, StringSplitOptions.RemoveEmptyEntries).
                    Where(Function(w) Char.IsLetter(w(0))).ToList()
        If words.Count = 0 Then Return "?"
        If words.Count = 1 Then Return words(0).Substring(0, Math.Min(2, words(0).Length)).ToUpperInvariant()
        Return (words(0)(0) & words(1)(0)).ToString().ToUpperInvariant()
    End Function

    ''' <summary>The no-photo tile: a soft gradient in the category color with the product's monogram.</summary>
    Public Shared Sub DrawPlaceholder(g As Graphics, rect As Rectangle, categoryId As Integer, productName As String,
                                      Optional caption As String = "No photo yet")
        If rect.Width <= 0 OrElse rect.Height <= 0 Then Return
        Dim hue = CategoryColor(categoryId)
        Using lg As New LinearGradientBrush(rect, Theme.Blend(hue, Color.White, 0.86), Theme.Blend(hue, Color.White, 0.7), 45.0F)
            g.FillRectangle(lg, rect)
        End Using
        ' a soft circle behind the letters
        Dim d = CInt(Math.Min(rect.Width, rect.Height) * 0.5)
        Dim circle As New Rectangle(rect.X + (rect.Width - d) \ 2, rect.Y + (rect.Height - d) \ 2 - 8, d, d)
        Dim oldMode = g.SmoothingMode
        g.SmoothingMode = SmoothingMode.AntiAlias
        Using b As New SolidBrush(Color.FromArgb(150, Color.White))
            g.FillEllipse(b, circle)
        End Using
        g.SmoothingMode = oldMode
        Using f As New Font(Theme.SemiboldFamilyName, Math.Max(10.0F, d / 3.2F), FontStyle.Regular, GraphicsUnit.Pixel)
            TextRenderer.DrawText(g, Monogram(productName), f, circle, Theme.Blend(hue, Color.Black, 0.25),
                                  TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPrefix Or TextFormatFlags.SingleLine)
        End Using
        If Not String.IsNullOrEmpty(caption) AndAlso rect.Height > 110 Then
            TextRenderer.DrawText(g, caption, Theme.FontCaption, New Rectangle(rect.X, circle.Bottom + 6, rect.Width, 18),
                                  Theme.Blend(hue, Color.Black, 0.35),
                                  TextFormatFlags.HorizontalCenter Or TextFormatFlags.NoPrefix Or TextFormatFlags.SingleLine)
        End If
    End Sub

#End Region

End Class
