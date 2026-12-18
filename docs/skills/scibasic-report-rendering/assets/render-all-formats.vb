Imports System.IO
Imports System.Text
Imports Microsoft.VisualBasic.ApplicationServices.Report
Imports Microsoft.VisualBasic.MIME.application.pdf
Imports Microsoft.VisualBasic.MIME.Office.WordDocument
Imports Microsoft.VisualBasic.MIME.OpenXPS
Imports Microsoft.VisualBasic.MIME.RTF

''' <summary>
''' Render one Block() report to markdown, plain text, HTML, DOCX, PDF, RTF and XPS/OXPS
''' using a shared thesis-derived ReportTheme.
''' Requires Core, WordDocument, Pdf, RTF, OXPS and text/html projects (CssReportTheme not used here).
''' </summary>
Module RenderAllFormats

    Sub Main(args As String())
        Console.OutputEncoding = Encoding.UTF8

        Dim outDir As String = If(args.Length > 0, args(0), Path.Combine(AppContext.BaseDirectory, "report-output"))
        Call Directory.CreateDirectory(outDir)

        Dim blocks As Block() = ReportBlocks.Build(Path.Combine(outDir, "chart.png"))
        Dim theme As ReportTheme = (New ThesisFormatting()).ToReportTheme()

        ' Text formats: Output is an in-memory string.
        Dim mdPath As String = Path.Combine(outDir, "report.md")
        Call File.WriteAllText(mdPath, blocks.ToMarkdown(), New UTF8Encoding(False))

        Dim txtPath As String = Path.Combine(outDir, "report.txt")
        Call File.WriteAllText(txtPath, blocks.ToPlainText(), New UTF8Encoding(False))

        Dim htmlPath As String = Path.Combine(outDir, "report.html")
        Dim html As New HtmlRender With {.title = "实验数据分析报告", .Style = theme}
        Call html.Render(blocks)
        Call File.WriteAllText(htmlPath, html.Output, New UTF8Encoding(False))

        ' Binary/document formats: set prelude properties before Render/Save.
        Dim docxPath As String = Path.Combine(outDir, "report.docx")
        Dim word As New WordRender() With {
            .CssTheme = theme,
            .DocumentTitle = "实验数据分析报告",
            .TableOfContents = True,
            .Author = "sciBASIC#",
            .Title = "实验数据分析报告",
            .Tags = {"report", "block"}
        }
        Call word.Render(blocks)
        Call word.Save(docxPath)

        Dim pdfPath As String = Path.Combine(outDir, "report.pdf")
        Dim pdf As New PdfRender() With {
            .CssTheme = theme,
            .DocumentTitle = "实验数据分析报告",
            .TableOfContents = True,
            .Author = "sciBASIC#"
        }
        Call pdf.Render(blocks)
        Call pdf.Save(pdfPath)

        Dim rtfPath As String = Path.Combine(outDir, "report.rtf")
        Dim rtf As New RtfRender() With {
            .CssTheme = theme,
            .DocumentTitle = "实验数据分析报告",
            .TableOfContents = True,
            .Author = "sciBASIC#"
        }
        Call rtf.Render(blocks)
        Call Console.WriteLine($"RTF text length: {rtf.Output.Length}")
        Call rtf.Save(rtfPath)

        Dim xpsPath As String = Path.Combine(outDir, "report.oxps")
        Dim xps As New XpsRender(XpsFlavor.Oxps) With {
            .CssTheme = theme,
            .DocumentTitle = "实验数据分析报告",
            .TableOfContents = True,
            .EmbedFont = False,
            .Author = "sciBASIC#"
        }
        Call xps.Render(blocks)
        Call xps.Save(xpsPath)

        For Each path As String In {mdPath, txtPath, htmlPath, docxPath, pdfPath, rtfPath, xpsPath}
            Call Console.WriteLine($"{path} ({New FileInfo(path).Length:N0} bytes)")
        Next
    End Sub

End Module
