Option Strict On
Option Explicit On

Imports System.IO
Imports System.Reflection
Imports Microsoft.Reporting.WinForms

''' <summary>
''' Puts a <see cref="ReportResult"/> into its RDLC layout (embedded from Reports\*.rdlc): the "Main" data set and the
''' header parameters. The on-screen preview (ReportViewer) and the PDF export both go through <see cref="Bind"/>,
''' so the printout, the preview and the PDF are the same document.
''' </summary>
Public NotInheritable Class ReportRenderer

    Private Const ResourcePrefix As String = "ChuaHardwareShop.Reports."

    Private Sub New()
    End Sub

    ''' <summary>Loads the layout of <paramref name="result"/> into <paramref name="report"/> and binds its data and header.</summary>
    Public Shared Sub Bind(report As LocalReport, result As ReportResult)
        If report Is Nothing Then Throw New ArgumentNullException(NameOf(report))
        If result Is Nothing Then Throw New ArgumentNullException(NameOf(result))
        Using layout = OpenLayout(result.Definition.Layout)
            report.LoadReportDefinition(layout)
        End Using
        report.DisplayName = ReportService.SuggestedFileName(result)
        report.DataSources.Clear()
        report.DataSources.Add(New ReportDataSource("Main", result.Data))
        report.SetParameters(New ReportParameter() {
            New ReportParameter("StoreName", result.StoreName),
            New ReportParameter("StoreAddress", result.StoreAddress),
            New ReportParameter("StoreTin", result.StoreTin),
            New ReportParameter("ReportTitle", result.Title),
            New ReportParameter("DateRange", result.DateRangeText),
            New ReportParameter("FilterText", result.Filter.Summary),
            New ReportParameter("PrintedBy", result.PrintedBy),
            New ReportParameter("PrintedAt", result.PrintedAt.ToString("MMM d, yyyy h:mm tt", Globalization.CultureInfo.InvariantCulture)),
            New ReportParameter("AccentColor", result.AccentHex)
        })
    End Sub

    ''' <summary>The report as a PDF file. Safe to call on a worker thread.</summary>
    Public Shared Function RenderPdf(result As ReportResult) As Byte()
        Dim report As New LocalReport()
        Try
            Bind(report, result)
            Return report.Render("PDF")
        Finally
            Dim disposable = TryCast(report, IDisposable)
            If disposable IsNot Nothing Then disposable.Dispose()
        End Try
    End Function

    ''' <summary>The embedded RDLC named <paramref name="layout"/> ("SalesSummary"). The caller disposes it.</summary>
    Public Shared Function OpenLayout(layout As String) As Stream
        Dim stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourcePrefix & layout & ".rdlc")
        If stream Is Nothing Then
            Throw New FileNotFoundException("The report layout """ & layout & ".rdlc"" is missing from this build of the app.")
        End If
        Return stream
    End Function

End Class
