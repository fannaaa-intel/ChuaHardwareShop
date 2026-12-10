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
        AddHandler TaskScheduler.UnobservedTaskException, AddressOf OnUnobservedTaskException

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

    ''' <summary>
    ''' Global handler for the UI thread: log it, show a friendly message, keep the app running. A broken shop rule shows
    ''' as a plain warning, a database problem explains what to check, anything else says where the log is.
    ''' </summary>
    Private Sub OnThreadException(sender As Object, e As ThreadExceptionEventArgs)
        Dim ex = e.Exception
        If TypeOf ex Is AggregateException AndAlso ex.InnerException IsNot Nothing Then ex = ex.InnerException
        If TypeOf ex Is BusinessRuleException OrElse TypeOf ex Is UnauthorizedAccessException Then
            UiHelpers.ShowWarning(ex.Message)
            Return
        End If
        ErrorLog.Write("UI thread", ex)
        Try
            UiHelpers.ShowFailure("Something went wrong and the last action may not have finished." & Environment.NewLine &
                                  "Please try again. If it keeps happening, tell the Admin (details were saved in " & ErrorLog.Folder & ").", ex,
                                  logged:=True)
        Catch
            ' The message window itself failed: nothing more to do, the error is logged.
        End Try
    End Sub

    ''' <summary>A faulted Task nobody awaited: log it and keep running (it must not close the app).</summary>
    Private Sub OnUnobservedTaskException(sender As Object, e As UnobservedTaskExceptionEventArgs)
        ErrorLog.Write("Background task", e.Exception)
        e.SetObserved()
    End Sub

    ''' <summary>An error on a worker thread: the runtime ends the app after this, so log and explain.</summary>
    Private Sub OnUnhandledException(sender As Object, e As UnhandledExceptionEventArgs)
        Dim ex = TryCast(e.ExceptionObject, Exception)
        ErrorLog.Write("Worker thread (app closing)", If(ex, New Exception(Convert.ToString(e.ExceptionObject))))
        Try
            MessageDialog.ShowMessage(Nothing, MessageKind.Error, "A serious error happened and " & UiHelpers.AppTitle & " has to close." &
                                      Environment.NewLine & "Details were saved in " & ErrorLog.Folder & ".",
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
