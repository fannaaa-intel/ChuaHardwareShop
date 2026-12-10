Option Strict On
Option Explicit On

''' <summary>
''' Tells the shell that the number of items waiting for Admin approval may have changed (a PR, PO or stock adjustment
''' was submitted, approved, rejected or cancelled), so the header badge refreshes at once. Services raise it after
''' their transaction commits; it can fire on a worker thread, so listeners marshal to the UI thread themselves.
''' </summary>
Public NotInheritable Class ApprovalNotifier

    Private Sub New()
    End Sub

    Public Shared Event Changed As EventHandler

    Public Shared Sub Raise()
        Try
            RaiseEvent Changed(Nothing, EventArgs.Empty)
        Catch ex As Exception
            ' A listener failing must never undo or hide the approval that already committed.
            Trace.TraceWarning("ApprovalNotifier listener failed: " & ex.Message)
        End Try
    End Sub

End Class
