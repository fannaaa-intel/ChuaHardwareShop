Option Strict On
Option Explicit On

''' <summary>
''' App entry point. Checks the database before any window opens; if MySQL cannot be
''' reached it explains what to do and exits.
''' </summary>
Friend Module Program

    <STAThread>
    Friend Sub Main()
        Application.EnableVisualStyles()
        Application.SetCompatibleTextRenderingDefault(False)

        Dim problem As String = Nothing
        If Not Db.TestConnection(problem) Then
            MessageBox.Show(problem, "Chua Hardware Shop",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Environment.ExitCode = 1
            Return
        End If

        ' Phase 0 has no screens yet. Phase 2 replaces this with Application.Run(New frmLogin()).
        MessageBox.Show("Connected to the database." & Environment.NewLine &
                        "The login screen is added in Phase 2.",
                        "Chua Hardware Shop", MessageBoxButtons.OK, MessageBoxIcon.Information)
    End Sub

End Module
