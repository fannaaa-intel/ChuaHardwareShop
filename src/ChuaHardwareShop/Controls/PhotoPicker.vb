Option Strict On
Option Explicit On

Imports System.ComponentModel
Imports System.Drawing.Drawing2D
Imports System.IO

''' <summary>
''' The product photo box of the product dialog. A picture can be added by clicking (file dialog), dropping a file
''' from Explorer or a browser, or pasting (Ctrl+V / right-click). Pictures are prepared off the UI thread by
''' <see cref="ProductImages.PrepareFromFile"/>; <see cref="Change"/> tells the save what to do.
''' </summary>
Public Class PhotoPicker
    Inherits Control

    Private Const Radius As Integer = 12

    Private _image As Image
    Private _change As PhotoChange = PhotoChange.Unchanged
    Private _hover As Boolean
    Private _dragOver As Boolean
    Private _busy As Boolean
    Private ReadOnly _menu As New ContextMenuStrip()
    Private ReadOnly _miChoose As ToolStripMenuItem
    Private ReadOnly _miPaste As ToolStripMenuItem
    Private ReadOnly _miRemove As ToolStripMenuItem

    ''' <summary>Raised when a picture could not be used (the dialog shows the message).</summary>
    Public Event PhotoError As EventHandler(Of PhotoErrorEventArgs)
    ''' <summary>Raised after the photo was added, replaced or removed.</summary>
    Public Event PhotoChanged As EventHandler

    Public Sub New()
        SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or ControlStyles.UserPaint Or
                 ControlStyles.ResizeRedraw Or ControlStyles.Selectable, True)
        BackColor = Theme.Card
        AllowDrop = True
        TabStop = True
        Cursor = Cursors.Hand
        _miChoose = New ToolStripMenuItem("Choose picture…", Nothing, Sub(s, e) ChooseFile())
        _miPaste = New ToolStripMenuItem("Paste picture", Nothing, Sub(s, e) PasteFromClipboard()) With {.ShortcutKeyDisplayString = "Ctrl+V"}
        _miRemove = New ToolStripMenuItem("Remove photo", Nothing, Sub(s, e) RemovePhoto())
        _menu.Items.AddRange(New ToolStripItem() {_miChoose, _miPaste, New ToolStripSeparator(), _miRemove})
        AddHandler _menu.Opening,
            Sub(s, e)
                _miPaste.Enabled = ClipboardHasPicture()
                _miRemove.Enabled = _image IsNot Nothing
            End Sub
        ContextMenuStrip = _menu
    End Sub

#Region "State"

    ''' <summary>What saving should do with the photo.</summary>
    <Browsable(False), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)>
    Public ReadOnly Property Change As PhotoChange
        Get
            Return _change
        End Get
    End Property

    <Browsable(False)>
    Public ReadOnly Property HasPhoto As Boolean
        Get
            Return _image IsNot Nothing
        End Get
    End Property

    ''' <summary>True while a picture is being prepared (the dialog should not save yet).</summary>
    <Browsable(False)>
    Public ReadOnly Property IsBusy As Boolean
        Get
            Return _busy
        End Get
    End Property

    ''' <summary>Shows the stored photo without marking it as changed.</summary>
    Public Sub ShowStored(img As Image)
        SetImage(img)
        _change = PhotoChange.Unchanged
    End Sub

    ''' <summary>Starts with a photo that will be saved (a new variation copies its main product's photo).</summary>
    Public Sub UseInitial(jpeg As Byte())
        Dim img = ProductImages.Decode(jpeg)
        If img Is Nothing Then Return
        SetImage(img)
        _change = PhotoChange.ReplaceWith(jpeg)
    End Sub

    Private Sub SetImage(img As Image)
        Dim old = _image
        _image = img
        old?.Dispose()
        Invalidate()
    End Sub

#End Region

#Region "Actions"

    ''' <summary>Opens the file dialog.</summary>
    Public Sub ChooseFile()
        If _busy Then Return
        Using dlg As New OpenFileDialog With {
            .Title = "Choose a product photo",
            .Filter = ProductImages.FileFilter,
            .Multiselect = False,
            .CheckFileExists = True,
            .RestoreDirectory = True
        }
            Dim pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)
            If Directory.Exists(pictures) Then dlg.InitialDirectory = pictures
            If dlg.ShowDialog(FindForm()) = DialogResult.OK Then LoadFromFile(dlg.FileName)
        End Using
    End Sub

    Public Sub RemovePhoto()
        If _busy OrElse _image Is Nothing Then Return
        SetImage(Nothing)
        _change = PhotoChange.RemovePhoto()
        RaiseEvent PhotoChanged(Me, EventArgs.Empty)
    End Sub

    Private Async Sub LoadFromFile(path As String)
        Await Prepare(Function() ProductImages.PrepareFromFile(path))
    End Sub

    Public Async Sub PasteFromClipboard()
        If _busy Then Return
        Try
            If Clipboard.ContainsFileDropList() Then
                Dim file = Clipboard.GetFileDropList().Cast(Of String)().FirstOrDefault()
                If file IsNot Nothing Then
                    Await Prepare(Function() ProductImages.PrepareFromFile(file))
                    Return
                End If
            End If
            If Clipboard.ContainsImage() Then
                Dim img = Clipboard.GetImage()
                If img IsNot Nothing Then
                    Await Prepare(Function()
                                      Using img
                                          Return ProductImages.PrepareFromImage(img)
                                      End Using
                                  End Function)
                    Return
                End If
            End If
            RaiseEvent PhotoError(Me, New PhotoErrorEventArgs("There is no picture on the clipboard. Copy a picture first (right-click it, Copy image)."))
        Catch ex As Runtime.InteropServices.ExternalException
            RaiseEvent PhotoError(Me, New PhotoErrorEventArgs("The clipboard is busy. Try pasting again."))
        End Try
    End Sub

    ''' <summary>Runs the conversion on a worker thread, then shows the result (or reports why it failed).</summary>
    Private Async Function Prepare(work As Func(Of Byte())) As Task
        _busy = True
        Invalidate()
        Dim jpeg As Byte() = Nothing
        Dim problem As String = Nothing
        Try
            jpeg = Await Task.Run(work)
        Catch ex As BusinessRuleException
            problem = ex.Message
        Catch ex As IOException
            problem = "The picture could not be read: " & ex.Message
        Catch ex As UnauthorizedAccessException
            problem = "Windows did not allow reading the picture: " & ex.Message
        End Try
        _busy = False
        If IsDisposed Then Return
        If problem IsNot Nothing Then
            Invalidate()
            RaiseEvent PhotoError(Me, New PhotoErrorEventArgs(problem))
            Return
        End If
        SetImage(ProductImages.Decode(jpeg))
        _change = PhotoChange.ReplaceWith(jpeg)
        RaiseEvent PhotoChanged(Me, EventArgs.Empty)
    End Function

    Private Shared Function ClipboardHasPicture() As Boolean
        Try
            Return Clipboard.ContainsImage() OrElse
                   (Clipboard.ContainsFileDropList() AndAlso Clipboard.GetFileDropList().Cast(Of String)().Any(AddressOf ProductImages.IsSupportedFile))
        Catch ex As Runtime.InteropServices.ExternalException
            Return False
        End Try
    End Function

#End Region

#Region "Mouse, keyboard, drag and drop"

    Protected Overrides Sub OnClick(e As EventArgs)
        MyBase.OnClick(e)
        Focus()
        Dim me2 = TryCast(e, MouseEventArgs)
        If me2 IsNot Nothing AndAlso me2.Button <> MouseButtons.Left Then Return
        ChooseFile()
    End Sub

    Protected Overrides Sub OnKeyDown(e As KeyEventArgs)
        MyBase.OnKeyDown(e)
        If e.Control AndAlso e.KeyCode = Keys.V Then
            PasteFromClipboard()
            e.Handled = True
        ElseIf e.KeyCode = Keys.Delete Then
            RemovePhoto()
            e.Handled = True
        ElseIf e.KeyCode = Keys.Space Then
            ChooseFile()
            e.Handled = True
        End If
    End Sub

    Protected Overrides Sub OnMouseEnter(e As EventArgs)
        MyBase.OnMouseEnter(e)
        _hover = True
        Invalidate()
    End Sub

    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        MyBase.OnMouseLeave(e)
        _hover = False
        Invalidate()
    End Sub

    Protected Overrides Sub OnGotFocus(e As EventArgs)
        MyBase.OnGotFocus(e)
        Invalidate()
    End Sub

    Protected Overrides Sub OnLostFocus(e As EventArgs)
        MyBase.OnLostFocus(e)
        Invalidate()
    End Sub

    Private Shared Function DroppedFile(data As IDataObject) As String
        If data Is Nothing OrElse Not data.GetDataPresent(DataFormats.FileDrop) Then Return Nothing
        Dim files = TryCast(data.GetData(DataFormats.FileDrop), String())
        Return files?.FirstOrDefault()
    End Function

    Protected Overrides Sub OnDragEnter(e As DragEventArgs)
        MyBase.OnDragEnter(e)
        Dim ok = Not _busy AndAlso (DroppedFile(e.Data) IsNot Nothing OrElse e.Data.GetDataPresent(DataFormats.Bitmap))
        e.Effect = If(ok, DragDropEffects.Copy, DragDropEffects.None)
        _dragOver = ok
        Invalidate()
    End Sub

    Protected Overrides Sub OnDragLeave(e As EventArgs)
        MyBase.OnDragLeave(e)
        _dragOver = False
        Invalidate()
    End Sub

    Protected Overrides Async Sub OnDragDrop(e As DragEventArgs)
        MyBase.OnDragDrop(e)
        _dragOver = False
        Invalidate()
        Dim file = DroppedFile(e.Data)
        If file IsNot Nothing Then
            Await Prepare(Function() ProductImages.PrepareFromFile(file))
        ElseIf e.Data.GetDataPresent(DataFormats.Bitmap) Then
            Dim img = TryCast(e.Data.GetData(DataFormats.Bitmap), Image)
            If img IsNot Nothing Then
                Dim copy As New Bitmap(img)
                Await Prepare(Function()
                                  Using copy
                                      Return ProductImages.PrepareFromImage(copy)
                                  End Using
                              End Function)
            End If
        End If
    End Sub

#End Region

#Region "Painting"

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g = e.Graphics
        g.Clear(Theme.Card)
        g.SmoothingMode = SmoothingMode.AntiAlias
        Dim r As New Rectangle(1, 1, Width - 3, Height - 3)
        Dim accent = Theme.Current.Accent

        Using path = UiHelpers.RoundedRect(r, Radius)
            If _image IsNot Nothing Then
                Using b As New SolidBrush(Color.White)
                    g.FillPath(b, path)
                End Using
                Dim oldClip = g.Clip
                g.SetClip(path)
                ProductImages.DrawPhoto(g, _image, r)
                If _hover OrElse _dragOver Then
                    ' "Change photo" hint along the bottom
                    Dim bar As New Rectangle(r.X, r.Bottom - 34, r.Width, 34)
                    Using b As New SolidBrush(Color.FromArgb(170, Theme.Ink))
                        g.FillRectangle(b, bar)
                    End Using
                    TextRenderer.DrawText(g, If(_dragOver, "Drop to replace", "Click to change · right-click for more"), Theme.FontCaptionSemibold, bar, Color.White,
                                          TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPrefix Or TextFormatFlags.SingleLine Or TextFormatFlags.EndEllipsis)
                End If
                g.Clip = oldClip
            Else
                Dim fill = If(_dragOver, Theme.Blend(accent, Color.White, 0.88), If(_hover, Theme.Blend(accent, Color.White, 0.95), Theme.FromHex("#F8FAFC")))
                Using b As New SolidBrush(fill)
                    g.FillPath(b, path)
                End Using
                Dim iconBox As New Rectangle(r.X, r.Y + r.Height \ 2 - 62, r.Width, 44)
                Icons.Draw(g, Icons.Add, iconBox, If(_hover OrElse _dragOver, accent, Theme.Muted), 22.0F)
                TextRenderer.DrawText(g, If(_dragOver, "Drop the picture here", "Add a photo"), Theme.FontBodySemibold,
                                      New Rectangle(r.X + 8, iconBox.Bottom + 2, r.Width - 16, 22), If(_dragOver, accent, Theme.Ink),
                                      TextFormatFlags.HorizontalCenter Or TextFormatFlags.NoPrefix Or TextFormatFlags.SingleLine)
                TextRenderer.DrawText(g, "Click, drag a file here," & Environment.NewLine & "or paste with Ctrl+V", Theme.FontCaption,
                                      New Rectangle(r.X + 8, iconBox.Bottom + 26, r.Width - 16, 34), Theme.Muted,
                                      TextFormatFlags.HorizontalCenter Or TextFormatFlags.NoPrefix Or TextFormatFlags.WordBreak)
                TextRenderer.DrawText(g, "JPG, PNG, BMP, GIF, TIFF", Theme.FontCaption,
                                      New Rectangle(r.X + 8, r.Bottom - 26, r.Width - 16, 18), Theme.BorderStrong,
                                      TextFormatFlags.HorizontalCenter Or TextFormatFlags.NoPrefix Or TextFormatFlags.SingleLine)
            End If

            If _busy Then
                Using b As New SolidBrush(Color.FromArgb(200, Color.White))
                    g.FillPath(b, path)
                End Using
                TextRenderer.DrawText(g, "Preparing photo…", Theme.FontBodySemibold, r, accent,
                                      TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPrefix)
            End If

            Dim borderColor = If(_dragOver OrElse Focused, accent, If(_hover, Theme.Current.HoverBorder, Theme.Border))
            Using pen As New Pen(borderColor, If(_dragOver OrElse Focused, 2.0F, 1.0F))
                If _image Is Nothing AndAlso Not Focused Then pen.DashStyle = DashStyle.Dash
                g.DrawPath(pen, path)
            End Using
        End Using
    End Sub

#End Region

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then
            _image?.Dispose()
            _image = Nothing
            _menu.Dispose()
        End If
        MyBase.Dispose(disposing)
    End Sub

End Class

Public NotInheritable Class PhotoErrorEventArgs
    Inherits EventArgs

    Public Sub New(message As String)
        Me.Message = message
    End Sub

    Public ReadOnly Property Message As String
End Class
