Option Strict On
Option Explicit On

''' <summary>
''' Admin → Reports (Plan.md 8.1 and section 9): every report of every module as cards, grouped by module.
''' Each module also has its own Reports page with just its reports (<see cref="ucReportCenter"/>).
''' </summary>
Public Class ucReports
    Inherits ucReportCenter

    Public Sub New()
        MyBase.New(Nothing)
    End Sub

End Class
