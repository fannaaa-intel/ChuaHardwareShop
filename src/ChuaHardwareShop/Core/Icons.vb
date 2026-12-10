Option Strict On
Option Explicit On

Imports System.Drawing.Text

''' <summary>
''' Icons drawn from the Windows icon font: Segoe Fluent Icons (Windows 11) or Segoe MDL2 Assets
''' (Windows 10). Both share these code points, so no image files are needed and icons stay sharp
''' at any size and in any accent color. To swap an icon, change its code point here.
''' </summary>
Public NotInheritable Class Icons

    Private Sub New()
    End Sub

    ' Navigation / modules
    Public Shared ReadOnly Dashboard As String = ChrW(&HE80F)       ' Home
    Public Shared ReadOnly MenuToggle As String = ChrW(&HE700)      ' GlobalNavigationButton
    Public Shared ReadOnly AdminModule As String = ChrW(&HE7EF)     ' Admin
    Public Shared ReadOnly PosModule As String = ChrW(&HE8C7)       ' PaymentCard
    Public Shared ReadOnly InventoryModule As String = ChrW(&HE7B8) ' Package
    Public Shared ReadOnly ProcurementModule As String = ChrW(&HE719) ' Shop

    ' Pages
    Public Shared ReadOnly People As String = ChrW(&HE716)
    Public Shared ReadOnly Settings As String = ChrW(&HE713)
    Public Shared ReadOnly AuditLog As String = ChrW(&HE8FD)        ' BulletedList
    Public Shared ReadOnly Reports As String = ChrW(&HE9D2)         ' AreaChart
    Public Shared ReadOnly Cart As String = ChrW(&HE7BF)            ' ShoppingCart
    Public Shared ReadOnly History As String = ChrW(&HE81C)
    Public Shared ReadOnly Undo As String = ChrW(&HE7A7)
    Public Shared ReadOnly Package As String = ChrW(&HE7B8)
    Public Shared ReadOnly Tag As String = ChrW(&HE8EC)
    Public Shared ReadOnly Adjust As String = ChrW(&HE8AB)          ' Switch
    Public Shared ReadOnly Damaged As String = ChrW(&HE783)         ' Error
    Public Shared ReadOnly Ledger As String = ChrW(&HE8F1)          ' Library
    Public Shared ReadOnly LowStock As String = ChrW(&HE7BA)        ' Warning
    Public Shared ReadOnly Supplier As String = ChrW(&HE779)        ' ContactInfo
    Public Shared ReadOnly Request As String = ChrW(&HE7C3)         ' Page
    Public Shared ReadOnly Order As String = ChrW(&HE8A5)           ' Document
    Public Shared ReadOnly Receive As String = ChrW(&HE896)         ' Download
    Public Shared ReadOnly Palette As String = ChrW(&HE790)         ' Color
    Public Shared ReadOnly Approvals As String = ChrW(&HE9D5)       ' CheckList
    Public Shared ReadOnly Backup As String = ChrW(&HE74E)          ' Save
    Public Shared ReadOnly Restore As String = ChrW(&HE777)         ' UpdateRestore
    Public Shared ReadOnly Folder As String = ChrW(&HE8B7)          ' Folder
    Public Shared ReadOnly Bell As String = ChrW(&HEA8F)            ' Ringer
    Public Shared ReadOnly Edit As String = ChrW(&HE70F)            ' Edit
    Public Shared ReadOnly Save As String = ChrW(&HE74E)            ' Save

    ' Actions / status
    Public Shared ReadOnly Refresh As String = ChrW(&HE72C)
    Public Shared ReadOnly Search As String = ChrW(&HE721)
    Public Shared ReadOnly Add As String = ChrW(&HE710)
    Public Shared ReadOnly Check As String = ChrW(&HE73E)
    Public Shared ReadOnly Warning As String = ChrW(&HE7BA)
    Public Shared ReadOnly Info As String = ChrW(&HE946)
    Public Shared ReadOnly Question As String = ChrW(&HE897)       ' Help
    Public Shared ReadOnly Cancel As String = ChrW(&HE711)         ' Cancel (X)
    Public Shared ReadOnly Clock As String = ChrW(&HE823)
    Public Shared ReadOnly Chart As String = ChrW(&HE9D2)
    Public Shared ReadOnly Calendar As String = ChrW(&HE787)
    Public Shared ReadOnly Empty As String = ChrW(&HE7C3)
    Public Shared ReadOnly Contact As String = ChrW(&HE77B)
    Public Shared ReadOnly Lock As String = ChrW(&HE72E)
    Public Shared ReadOnly Key As String = ChrW(&HE8D7)             ' Permissions
    Public Shared ReadOnly View As String = ChrW(&HE890)
    Public Shared ReadOnly Hide As String = ChrW(&HED1A)
    Public Shared ReadOnly SignOut As String = ChrW(&HE7E8)         ' PowerButton
    Public Shared ReadOnly ChevronDown As String = ChrW(&HE70D)
    Public Shared ReadOnly Wrench As String = ChrW(&HE90F)          ' Repair (logo)

    ' Window buttons
    Public Shared ReadOnly WindowMinimize As String = ChrW(&HE921)
    Public Shared ReadOnly WindowMaximize As String = ChrW(&HE922)
    Public Shared ReadOnly WindowRestore As String = ChrW(&HE923)
    Public Shared ReadOnly WindowClose As String = ChrW(&HE8BB)

    Private Shared ReadOnly SyncRoot As New Object()
    Private Shared ReadOnly FontCache As New Dictionary(Of Single, Font)
    Private Shared _familyName As String

    ''' <summary>"Segoe Fluent Icons" when installed (Windows 11), otherwise "Segoe MDL2 Assets".</summary>
    Public Shared ReadOnly Property FamilyName As String
        Get
            If _familyName Is Nothing Then
                Using installed As New InstalledFontCollection()
                    Dim hasFluent = installed.Families.Any(Function(f) f.Name = "Segoe Fluent Icons")
                    _familyName = If(hasFluent, "Segoe Fluent Icons", "Segoe MDL2 Assets")
                End Using
            End If
            Return _familyName
        End Get
    End Property

    ''' <summary>The icon font at <paramref name="size"/> points (cached, do not dispose).</summary>
    Public Shared Function GetFont(size As Single) As Font
        SyncLock SyncRoot
            Dim f As Font = Nothing
            If Not FontCache.TryGetValue(size, f) Then
                f = New Font(FamilyName, size, FontStyle.Regular, GraphicsUnit.Point)
                FontCache(size) = f
            End If
            Return f
        End SyncLock
    End Function

    ''' <summary>Draws <paramref name="glyph"/> centered in <paramref name="bounds"/>.</summary>
    Public Shared Sub Draw(g As Graphics, glyph As String, bounds As Rectangle, color As Color, size As Single)
        If String.IsNullOrEmpty(glyph) OrElse bounds.Width <= 0 OrElse bounds.Height <= 0 Then Return
        TextRenderer.DrawText(g, glyph, GetFont(size), bounds, color,
                              TextFormatFlags.HorizontalCenter Or TextFormatFlags.VerticalCenter Or
                              TextFormatFlags.SingleLine Or TextFormatFlags.NoPadding Or TextFormatFlags.NoPrefix)
    End Sub

End Class
