Option Strict On
Option Explicit On

Imports System.Threading

''' <summary>
''' App entry point. Checks the database before any window opens; if MySQL cannot be
''' reached it explains what to do and exits. Then runs the login → shell → login loop.
''' </summary>
Friend Module Program

    <STAThread>
    Friend Sub Main()
        Application.EnableVisualStyles()
        Application.SetCompatibleTextRenderingDefault(False)
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException)
        AddHandler Application.ThreadException, AddressOf OnThreadException
        AddHandler AppDomain.CurrentDomain.UnhandledException, AddressOf OnUnhandledException

        Dim problem As String = Nothing
        If Not Db.TestConnection(problem) Then
            MessageDialog.ShowMessage(Nothing, MessageKind.Warning, problem, "The database is not reachable")
            Environment.ExitCode = 1
            Return
        End If

        Dim upgradeProblem = SchemaUpgrade.Run()
        If upgradeProblem IsNot Nothing Then
            MessageDialog.ShowMessage(Nothing, MessageKind.Warning, upgradeProblem, "The database needs an update")
        End If

        Application.Run(New AppFlowContext())
    End Sub

    ''' <summary>An error on the UI thread: tell the user, log it, keep the app running.</summary>
    Private Sub OnThreadException(sender As Object, e As ThreadExceptionEventArgs)
        Trace.TraceError("UI thread exception: " & e.Exception.ToString())
        UiHelpers.ShowError("Something went wrong. The last action may not have finished.", e.Exception)
    End Sub

    ''' <summary>An error on a worker thread: the runtime ends the app after this, so log and explain.</summary>
    Private Sub OnUnhandledException(sender As Object, e As UnhandledExceptionEventArgs)
        Dim ex = TryCast(e.ExceptionObject, Exception)
        Trace.TraceError("Unhandled exception: " & If(ex IsNot Nothing, ex.ToString(), Convert.ToString(e.ExceptionObject)))
        Try
            MessageDialog.ShowMessage(Nothing, MessageKind.Error, "A serious error happened and " & UiHelpers.AppTitle & " has to close.",
                                      "The app has to close", If(ex IsNot Nothing, ex.Message, Nothing))
        Catch
            ' This can run on a worker thread where a window cannot open: fall back to the plain Windows box.
            Try
                MessageBox.Show("A serious error happened and " & UiHelpers.AppTitle & " has to close.", UiHelpers.AppTitle,
                                MessageBoxButtons.OK, MessageBoxIcon.Error)
            Catch
            End Try
            ' Nothing more can be done here.
        End Try
    End Sub

End Module

''' <summary>
''' Window flow: login → main shell. Logging out of the shell shows the login again;
''' closing either window any other way ends the app.
''' </summary>
Friend NotInheritable Class AppFlowContext
    Inherits ApplicationContext

    Public Sub New()
        ShowLogin()
    End Sub

    Private Sub ShowLogin()
        Dim login As New frmLogin()
        AddHandler login.FormClosed,
            Sub(s, e)
                Dim ok = login.LoginSucceeded AndAlso Session.IsLoggedIn
                Dim prompt = login.UsesDefaultPassword
                login.Dispose()
                If ok Then ShowMain(prompt) Else ExitThread()
            End Sub
        login.Show()
    End Sub

    Private Sub ShowMain(promptPasswordChange As Boolean)
        Dim main As New frmMain(promptPasswordChange)
        AddHandler main.FormClosed,
            Sub(s, e)
                Dim again = main.LoggedOut
                main.Dispose()
                If again Then ShowLogin() Else ExitThread()
            End Sub
        main.Show()
    End Sub

End Class
