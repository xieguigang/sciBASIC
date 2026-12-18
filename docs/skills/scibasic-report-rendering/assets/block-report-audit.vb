Imports System.IO
Imports System.IO.Compression
Imports System.Linq
Imports System.Text
Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.ApplicationServices.Report
Imports Microsoft.VisualBasic.MIME.application.pdf
Imports Microsoft.VisualBasic.MIME.Office.WordDocument
Imports Microsoft.VisualBasic.MIME.OpenXPS
Imports Microsoft.VisualBasic.MIME.RTF

''' <summary>
''' Console audit for report document generation. Generates every format from one
''' Block() report, re-reads each output with its format reader and records results
''' through DebugAudit (repository rule for console test programs).
'''
''' Project references: Core, WordDocument, Pdf, RTF, OXPS.
''' Exit code = DebugAudit.FailureCount.
''' </summary>
Module BlockReportAudit

    Private Const Marker As String = "SCIBASIC_REPORT_AUDIT_MARKER"

    Function Main(args As String()) As Integer
        Console.OutputEncoding = Encoding.UTF8

        Dim outDir As String = If(args.Length > 0, args(0), Path.Combine(AppContext.BaseDirectory, "report-audit"))
        Call Directory.CreateDirectory(outDir)

        Call DebugAudit.Reset()
        DebugAudit.ThrowOnFailure = False
        Call DebugAudit.Mark("report audit started", outDir)

        Try
            Call RunAudit(outDir)
        Catch ex As Exception
            Call DebugAudit.Test(False, "audit crashed: " & ex.Message)
            Call DebugAudit.Mark("audit.exception", ex.ToString())
        End Try

        Call File.WriteAllText(Path.Combine(outDir, "report-audit.txt"), DebugAudit.Dump(), New UTF8Encoding(False))
        Call DebugAudit.SaveReport(Path.Combine(outDir, "report-audit.json"))
        Call Console.WriteLine(DebugAudit.Dump())
        Call Console.WriteLine($"failures: {DebugAudit.FailureCount}")

        Return DebugAudit.FailureCount
    End Function

    Private Sub RunAudit(outDir As String)
        Dim blocks As Block() = {
            New Block With {.type = "heading", .level = 1, .content = "Audit Report Title"},
            New Block With {.type = "paragraph", .content = Marker},
            New Block With {.type = "code", .language = "vbnet", .content = "Dim x As Integer = 1"},
            New Block With {.type = "list", .ordered = True, .items = {"one", "two"}},
            New Block With {
                .type = "table",
                .headers = {"Name", "Value"},
                .rows = {New String() {"AUDIT-ROW", "42"}}
            },
            New Block With {.type = "blockquote", .content = "quoted audit line"},
            New Block With {.type = "footnote", .id = "1", .content = "audit note"}
        }

        Dim theme As ReportTheme = ReportTheme.CreateDefault()
        theme.Css = "body{font-family:""AuditSerif"";}"

        ' --- text formats ---
        Dim md As String = blocks.ToMarkdown()
        Call DebugAudit.Test(md.Contains("# Audit Report Title"), "markdown heading")
        Call DebugAudit.Test(md.Contains(Marker), "markdown marker")

        Dim plain As String = blocks.ToPlainText()
        Call DebugAudit.Test(plain.Contains(Marker), "plain text marker")
        Call DebugAudit.Test(Not plain.Contains("## "), "plain text strips markdown markers")

        Dim htmlRender As New HtmlRender With {.title = "Audit Report", .Style = theme}
        Call htmlRender.Render(blocks)
        Dim html As String = htmlRender.Output
        Call DebugAudit.Test(html.Contains("<!DOCTYPE html>"), "html document header")
        Call DebugAudit.Test(html.Contains("<title>Audit Report</title>"), "html title")
        Call DebugAudit.Test(html.Contains("AuditSerif"), "html custom css from ReportTheme.Css")
        Call DebugAudit.Test(html.Contains(Marker), "html marker")

        ' --- DOCX ---
        Dim docxPath As String = Path.Combine(outDir, "audit.docx")
        Dim word As New WordRender() With {
            .CssTheme = theme,
            .DocumentTitle = "Audit Report Title",
            .TableOfContents = True,
            .Author = "audit"
        }
        Call word.Render(blocks)
        Call word.Save(docxPath)
        Call DebugAudit.Test(File.Exists(docxPath) AndAlso New FileInfo(docxPath).Length > 0, "docx file written")

        Dim docxReader As New DocxTextReader()
        Dim docxText As String = docxReader.ExtractText(docxPath)
        Call DebugAudit.Test(docxText.Contains(Marker), "docx readback marker")
        Call DebugAudit.Test(ZipContains(docxPath, "word/document.xml"), "docx has word/document.xml")

        ' --- PDF ---
        Dim pdfPath As String = Path.Combine(outDir, "audit.pdf")
        Dim pdf As New PdfRender() With {
            .CssTheme = theme,
            .DocumentTitle = "Audit Report Title",
            .Author = "audit"
        }
        Call pdf.Render(blocks)
        Call pdf.Save(pdfPath)
        Call DebugAudit.Test(File.Exists(pdfPath) AndAlso New FileInfo(pdfPath).Length > 0, "pdf file written")

        Dim pdfText As String
        Using fs As Stream = File.OpenRead(pdfPath)
            pdfText = String.Join(Environment.NewLine, PDF.GetText(fs))
        End Using
        Call DebugAudit.Test(pdfText.Contains(Marker), "pdf readback marker")

        ' --- RTF ---
        Dim rtfPath As String = Path.Combine(outDir, "audit.rtf")
        Dim rtf As New RtfRender() With {
            .CssTheme = theme,
            .DocumentTitle = "Audit Report Title",
            .Author = "audit"
        }
        Call rtf.Render(blocks)
        Call DebugAudit.Test(rtf.Output.StartsWith("{\rtf"), "rtf output is RTF text")
        Call rtf.Save(rtfPath)
        Call DebugAudit.Test(File.Exists(rtfPath), "rtf file written")

        Dim rtfReader As New RtfTextReader()
        Dim rtfText As String = rtfReader.ExtractText(rtfPath)
        Call DebugAudit.Test(rtfText.Contains(Marker), "rtf readback marker")

        ' --- XPS / OXPS ---
        Dim xpsPath As String = Path.Combine(outDir, "audit.oxps")
        Dim xps As New XpsRender(XpsFlavor.Oxps) With {
            .CssTheme = theme,
            .DocumentTitle = "Audit Report Title",
            .EmbedFont = False,
            .Author = "audit"
        }
        Call xps.Render(blocks)
        Call xps.Save(xpsPath)
        Call DebugAudit.Test(File.Exists(xpsPath) AndAlso New FileInfo(xpsPath).Length > 0, "oxps file written")
        Call DebugAudit.Test(ZipContains(xpsPath, "[Content_Types].xml"), "oxps has [Content_Types].xml")

        Dim xpsReader As New XpsTextReader()
        Dim xpsText As String = xpsReader.ExtractText(xpsPath)
        Call DebugAudit.Test(xpsText.Contains(Marker), "oxps readback marker")

        Call DebugAudit.Capture("docx.bytes", CObj(New FileInfo(docxPath).Length))
        Call DebugAudit.Capture("pdf.bytes", CObj(New FileInfo(pdfPath).Length))
        Call DebugAudit.Capture("rtf.bytes", CObj(New FileInfo(rtfPath).Length))
        Call DebugAudit.Capture("oxps.bytes", CObj(New FileInfo(xpsPath).Length))
    End Sub

    Private Function ZipContains(path As String, entryName As String) As Boolean
        Using zip As ZipArchive = ZipFile.OpenRead(path)
            Return zip.Entries.Any(Function(e) e.FullName = entryName)
        End Using
    End Function

End Module
