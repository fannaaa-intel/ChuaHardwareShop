Option Strict On
Option Explicit On

Imports System.ComponentModel

''' <summary>
''' Base of every page shown in the shell's content area. The shell sets the title, module, key
''' and read-only mode from <see cref="PageCatalog"/> before the page is shown.
''' </summary>
Public Class PageBase
    Inherits UserControl
    Implements IThemeable

    Public Sub New()
        SetStyle(ControlStyles.OptimizedDoubleBuffer Or ControlStyles.AllPaintingInWmPaint, True)
        BackColor = Theme.Current.Background
        Font = Theme.FontBody
        ForeColor = Theme.Ink
        AutoScaleMode = AutoScaleMode.None
    End Sub

    <Category("Page")>
    Public Property PageTitle As String = ""

    <Browsable(False), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)>
    Public Property PageModule As AppModule

    <Browsable(False), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)>
    Public Property PageKey As String = ""

    ''' <summary>True when the user may look but not change anything (Procurement Officer in Inventory).</summary>
    <Browsable(False), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)>
    Public Property ReadOnlyMode As Boolean

    Public Overridable Sub ApplyTheme(p As ModulePalette) Implements IThemeable.ApplyTheme
        BackColor = p.Background
    End Sub

    ''' <summary>True when the page has data that the shell's auto-refresh should reload.</summary>
    Public Overridable ReadOnly Property SupportsLiveRefresh As Boolean
        Get
            Return False
        End Get
    End Property

    ''' <summary>
    ''' Called by the shell every few seconds (never while a dialog is open). Reload quietly: no skeletons and
    ''' no message boxes, keep the selection, the scroll position and anything the user typed. A fault makes
    ''' the shell's indicator amber until the next good refresh.
    ''' </summary>
    Public Overridable Function RefreshLiveAsync() As Task
        Return Task.CompletedTask
    End Function

    ''' <summary>Asks the shell to open page <paramref name="key"/>. False when there is no shell or no access.</summary>
    Protected Function TryNavigate(key As String) As Boolean
        Dim shell = TryCast(FindForm(), frmMain)
        Return shell IsNot Nothing AndAlso shell.NavigateTo(key)
    End Function

End Class
