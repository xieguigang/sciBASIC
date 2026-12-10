Imports System.IO
Imports System.IO.Compression
Imports System.Text
Imports Microsoft.VisualBasic.ApplicationServices.Debugging
Imports Microsoft.VisualBasic.ApplicationServices.Report
Imports Microsoft.VisualBasic.MIME.application.pdf
Imports Microsoft.VisualBasic.MIME.Html.Language.CSS.Report
Imports Microsoft.VisualBasic.MIME.Office.WordDocument
Imports Microsoft.VisualBasic.MIME.OpenXPS
Imports Microsoft.VisualBasic.MIME.RTF

''' <summary>
''' CSS 样式主题演示与验证：
''' <list type="number">
''' <item>把 <see cref="ThesisFormatting"/> 转换为 CSS（<c>thesis.css</c>，可供人工审查）；</item>
''' <item>用 <see cref="CssReportTheme"/> 把该 CSS 解析回 <see cref="ReportTheme"/>，
''' 并与 <see cref="ThesisFormatting.ToReportTheme"/> 逐字段比对（往返一致性断言）；</item>
''' <item>用同一份 CSS 主题生成 docx / html / pdf / rtf / xps 五种样张；</item>
''' <item>对 docx / html 产物做结构断言，并把 DebugAudit 报告写入输出目录。</item>
''' </list>
''' </remarks>
Module CssThemeDemo

    ''' <summary>执行 CSS 主题演示（输出到 <paramref name="outDir"/>）。</summary>
    Public Sub Run(outDir As String)
        Dim formatting As New ThesisFormatting()
        Dim cssPath As String = Path.Combine(outDir, "thesis.css")

        ' [1] 生成 CSS 成品
        Call File.WriteAllText(cssPath, formatting.ToCss(), New UTF8Encoding(False))
        Console.WriteLine($"  -> {cssPath}")

        ' [2] CSS → 主题，并与代码版主题比对
        Dim theme As ReportTheme = CssReportTheme.LoadFile(cssPath)
        Dim expected As ReportTheme = formatting.ToReportTheme()

        Call DebugAudit.Reset()
        DebugAudit.ThrowOnFailure = False

        Call AssertTheme(expected, theme)

        ' 把关键结果快照写入审计报告，便于审查解析结果
        Call DebugAudit.Capture("theme.page", CObj($"{theme.PageWidth}x{theme.PageHeight}; margin={theme.MarginTop}"))
        Call DebugAudit.Capture("theme.h1", CObj(DescribeStyle(theme.HeadingStyles(0))))
        Call DebugAudit.Capture("theme.h2", CObj(DescribeStyle(theme.HeadingStyles(1))))
        Call DebugAudit.Capture("theme.body", CObj(DescribeStyle(theme.BodyStyle)))
        Call DebugAudit.Capture("theme.code", CObj(DescribeStyle(theme.CodeStyle)))
        Call DebugAudit.Capture("theme.table", CObj(
            $"border={theme.Table.BorderSize}/{theme.Table.BorderColor}; threeLine={theme.UseThreeLineTable}; outer={theme.Table.ThreeLineOuterSize}; inner={theme.Table.ThreeLineInnerSize}; padding={theme.Table.CellPadding}"))

        ' [3] 五种格式样张
        Dim blocks As Block() = DemoBlocks(Path.Combine(outDir, "test_chart.png"))

        Dim docxPath As String = Path.Combine(outDir, "thesis_css.docx")
        Dim htmlPath As String = Path.Combine(outDir, "thesis_css.html")
        Dim pdfPath As String = Path.Combine(outDir, "thesis_css.pdf")
        Dim rtfPath As String = Path.Combine(outDir, "thesis_css.rtf")
        Dim xpsPath As String = Path.Combine(outDir, "thesis_css.xps")

        Dim word As New WordRender() With {.CssTheme = theme, .DocumentTitle = "CSS 样式主题样张"}
        Call word.Render(blocks)
        Call word.Save(docxPath)

        Dim html As New HtmlRender With {.title = "CSS 样式主题样张", .Style = theme}
        Call html.Render(blocks)
        Call File.WriteAllText(htmlPath, html.Output, New UTF8Encoding(False))

        Dim pdf As New PdfRender() With {.CssTheme = theme, .DocumentTitle = "CSS 样式主题样张"}
        Call pdf.Render(blocks)
        Call pdf.Save(pdfPath)

        Dim rtf As New RtfRender() With {.CssTheme = theme, .DocumentTitle = "CSS 样式主题样张"}
        Call rtf.Render(blocks)
        Call rtf.Save(rtfPath)

        Dim xps As New XpsRender() With {.CssTheme = theme, .DocumentTitle = "CSS 样式主题样张"}
        Call xps.Render(blocks)
        Call xps.Save(xpsPath)

        For Each path As String In {docxPath, htmlPath, pdfPath, rtfPath, xpsPath}
            Console.WriteLine($"  -> {path}")
        Next

        ' [4] 产物结构断言
        Call AssertDocx(docxPath)
        Call AssertHtml(htmlPath)

        ' [5] 测试报告
        Call DebugAudit.Mark("CSS 主题样张生成完成")
        Call File.WriteAllText(Path.Combine(outDir, "css_theme_report.txt"), DebugAudit.Dump(), New UTF8Encoding(False))
        Call DebugAudit.SaveReport(Path.Combine(outDir, "css_theme_report.json"))

        Console.WriteLine($"  # CSS 主题断言：{DebugAudit.FailureCount} 个失败")
    End Sub

    ' ========================================================================
    ' 往返一致性断言
    ' ========================================================================

    Private Sub AssertTheme(expected As ReportTheme, actual As ReportTheme)
        Call DebugAudit.AreEqual(expected.PageWidth, actual.PageWidth, "PageWidth")
        Call DebugAudit.AreEqual(expected.PageHeight, actual.PageHeight, "PageHeight")
        Call DebugAudit.AreEqual(expected.MarginTop, actual.MarginTop, "MarginTop")
        Call DebugAudit.AreEqual(expected.MarginRight, actual.MarginRight, "MarginRight")
        Call DebugAudit.AreEqual(expected.MarginBottom, actual.MarginBottom, "MarginBottom")
        Call DebugAudit.AreEqual(expected.MarginLeft, actual.MarginLeft, "MarginLeft")

        Call AssertStyle("DefaultStyle", expected.DefaultStyle, actual.DefaultStyle)
        Call AssertStyle("TitleStyle", expected.TitleStyle, actual.TitleStyle)
        Call AssertStyle("BodyStyle", expected.BodyStyle, actual.BodyStyle)
        Call AssertStyle("CodeStyle", expected.CodeStyle, actual.CodeStyle)
        Call AssertStyle("BlockquoteStyle", expected.BlockquoteStyle, actual.BlockquoteStyle)
        Call AssertStyle("TableTextStyle", expected.TableTextStyle, actual.TableTextStyle)
        Call AssertStyle("CaptionStyle", expected.CaptionStyle, actual.CaptionStyle)
        Call AssertStyle("ReferenceStyle", expected.ReferenceStyle, actual.ReferenceStyle)

        For i As Integer = 0 To 5
            Call AssertStyle($"Heading{i + 1}", expected.HeadingStyles(i), actual.HeadingStyles(i))
        Next

        Call DebugAudit.AreEqual(expected.UseThreeLineTable, actual.UseThreeLineTable, "UseThreeLineTable")
        Call DebugAudit.AreEqual(expected.Table.HeaderBackColor, actual.Table.HeaderBackColor, "Table.HeaderBackColor")
        Call DebugAudit.AreEqual(expected.Table.HeaderForeColor, actual.Table.HeaderForeColor, "Table.HeaderForeColor")
        Call DebugAudit.AreEqual(expected.Table.HeaderBold, actual.Table.HeaderBold, "Table.HeaderBold")
        Call DebugAudit.AreEqual(expected.Table.BorderColor, actual.Table.BorderColor, "Table.BorderColor")
        Call DebugAudit.AreEqual(expected.Table.BorderSize, actual.Table.BorderSize, "Table.BorderSize")
        Call DebugAudit.AreEqual(expected.Table.AltRowBackColor, actual.Table.AltRowBackColor, "Table.AltRowBackColor")
        Call DebugAudit.AreEqual(expected.Table.CellPadding, actual.Table.CellPadding, "Table.CellPadding")
        Call DebugAudit.AreEqual(expected.Table.ThreeLineOuterSize, actual.Table.ThreeLineOuterSize, "Table.ThreeLineOuterSize")
        Call DebugAudit.AreEqual(expected.Table.ThreeLineInnerSize, actual.Table.ThreeLineInnerSize, "Table.ThreeLineInnerSize")

        Call DebugAudit.AreEqual(expected.HrColor, actual.HrColor, "HrColor")
        Call DebugAudit.AreEqual(expected.HrSize, actual.HrSize, "HrSize")
        Call DebugAudit.AreEqual(expected.CodeBorderColor, actual.CodeBorderColor, "CodeBorderColor")
        Call DebugAudit.AreEqual(expected.CodeBorderSize, actual.CodeBorderSize, "CodeBorderSize")
        Call DebugAudit.AreEqual(expected.CodeSpanBackColor, actual.CodeSpanBackColor, "CodeSpanBackColor")
        Call DebugAudit.AreEqual(expected.QuoteBorderColor, actual.QuoteBorderColor, "QuoteBorderColor")
        Call DebugAudit.AreEqual(expected.QuoteBorderSize, actual.QuoteBorderSize, "QuoteBorderSize")
        Call DebugAudit.AreEqual(expected.QuoteIndent, actual.QuoteIndent, "QuoteIndent")
        Call DebugAudit.AreEqual(expected.LinkColor, actual.LinkColor, "LinkColor")
        Call DebugAudit.AreEqual(expected.PageBreakBeforeHeading1, actual.PageBreakBeforeHeading1, "PageBreakBeforeHeading1")
    End Sub

    Private Sub AssertStyle(name As String, expected As WordStyle, actual As WordStyle)
        If expected Is Nothing OrElse actual Is Nothing Then
            Call DebugAudit.Check(expected Is actual, name & " 存在性")
            Return
        End If

        Call DebugAudit.AreEqual(expected.FontName, actual.FontName, name & ".FontName")
        Call DebugAudit.AreEqual(expected.FontNameEastAsia, actual.FontNameEastAsia, name & ".FontNameEastAsia")
        Call DebugAudit.AreEqual(expected.Size, actual.Size, name & ".Size")
        Call DebugAudit.AreEqual(expected.Bold, actual.Bold, name & ".Bold")
        Call DebugAudit.AreEqual(expected.Italic, actual.Italic, name & ".Italic")
        Call DebugAudit.AreEqual(expected.Underline, actual.Underline, name & ".Underline")
        Call DebugAudit.AreEqual(expected.ForeColor, actual.ForeColor, name & ".ForeColor")
        Call DebugAudit.AreEqual(expected.BackColor, actual.BackColor, name & ".BackColor")
        Call DebugAudit.AreEqual(expected.Alignment, actual.Alignment, name & ".Alignment")
        Call DebugAudit.AreEqual(expected.LineSpacing, actual.LineSpacing, name & ".LineSpacing")
        Call DebugAudit.AreEqual(expected.SpaceBefore, actual.SpaceBefore, name & ".SpaceBefore")
        Call DebugAudit.AreEqual(expected.SpaceAfter, actual.SpaceAfter, name & ".SpaceAfter")
        Call DebugAudit.AreEqual(expected.FirstLineIndent, actual.FirstLineIndent, name & ".FirstLineIndent")
    End Sub

    Private Function DescribeStyle(style As WordStyle) As String
        If style Is Nothing Then Return "<nothing>"

        Return $"{style.FontName}/{style.FontNameEastAsia} {style.Size}pt bold={style.Bold} italic={style.Italic} " &
               $"color=#{style.ForeColor} align={style.Alignment} line={style.LineSpacing} indent={style.FirstLineIndent}"
    End Function

    ' ========================================================================
    ' 产物结构断言
    ' ========================================================================

    Private Sub AssertDocx(docxPath As String)
        Dim xml As String = ReadZipPart(docxPath, "word/document.xml")

        Call DebugAudit.Capture("docx.document.xml", CObj(xml.Length))
        Call DebugAudit.Check(xml.Length > 0, "docx 包含 word/document.xml")
        Call DebugAudit.Check(xml.Contains("w:sz w:val=""32"""), "docx 章标题 16pt（sz=32）")
        Call DebugAudit.Check(xml.Contains("w:sz w:val=""21"""), "docx 表格/代码 10.5pt（sz=21）")
        Call DebugAudit.Check(xml.Contains("w:ind w:firstLine=""480"""), "docx 正文首行缩进 24pt（480 twips）")
        Call DebugAudit.Check(xml.Contains("<w:tblCellMar>"), "docx 表格单元格内边距生效")
        Call DebugAudit.Check(xml.Contains("w:insideV w:val=""none"""), "docx 三线表无竖线")
        Call DebugAudit.Check(xml.Contains("w:jc w:val=""center"""), "docx 居中段落（章标题/图题）")
        Call DebugAudit.Check(xml.Contains("w:ascii=""Times New Roman"""), "docx 西文字体来自主题")
        Call DebugAudit.Check(xml.Contains("w:eastAsia=""宋体"""), "docx 中文字体来自主题")
    End Sub

    Private Sub AssertHtml(htmlPath As String)
        Dim html As String = File.ReadAllText(htmlPath)

        Call DebugAudit.Check(html.Contains("font-size: 16pt"), "html 使用 CSS 主题字号")
        Call DebugAudit.Check(Not html.Contains("max-width:960px"), "html 未使用内置默认样式")
        Call DebugAudit.Check(html.Contains("border-top: 1.5pt solid #000000"), "html 三线表顶线来自主题")
    End Sub

    Private Function ReadZipPart(path As String, part As String) As String
        If Not File.Exists(path) Then Return ""

        Using zip As ZipArchive = ZipFile.OpenRead(path)
            Dim entry As ZipArchiveEntry = zip.GetEntry(part)

            If entry Is Nothing Then Return ""

            Using reader As New StreamReader(entry.Open(), Encoding.UTF8)
                Return reader.ReadToEnd()
            End Using
        End Using
    End Function

    ' ========================================================================
    ' 样张内容
    ' ========================================================================

    Private Function DemoBlocks(imagePath As String) As Block()
        Return {
            New Block With {.type = "heading", .level = 1, .content = "第一章 绪论"},
            New Block With {
                .type = "paragraph",
                .content = "本样张由外部 CSS 样式文定义版式：章标题三号黑体居中、节标题四号宋体加粗、正文小四宋体首行缩进两字符、1.25 倍行距、两端对齐。英文字母与数字使用 Times New Roman，例如 DNA sequencing coverage 250 bp、Q30 ratio 93.2%。"
            },
            New Block With {.type = "heading", .level = 2, .content = "1.1 研究背景"},
            New Block With {
                .type = "paragraph",
                .content = "把内容（Block 块模型）与版式（CSS 样式主题）分离之后，同一份内容可以输出 docx、pdf、rtf、xps 与 html 五种格式，并保持一致的版式规范。"
            },
            New Block With {.type = "heading", .level = 3, .content = "1.1.1 样式主题的实现"},
            New Block With {
                .type = "code",
                .language = "vbnet",
                .content = "Dim theme = CssReportTheme.LoadFile(""thesis.css"")" & vbCrLf &
                           "Dim render As New WordRender() With {.CssTheme = theme}" & vbCrLf &
                           "render.Render(blocks)" & vbCrLf &
                           "render.Save(""./thesis_css.docx"")"
            },
            New Block With {
                .type = "blockquote",
                .content = "引用块在论文版式中不倾斜、无底纹、无左边线，首行缩进两个字符，与正文字号一致。"
            },
            New Block With {
                .type = "table",
                .headers = {"指标", "数值", "说明"},
                .alignments = {"left", "center", "left"},
                .rows = {
                    New String() {"样本数量", "120", "三次独立重复实验"},
                    New String() {"平均覆盖率", "93.2%", "测序深度 30×"},
                    New String() {"Q30 比例", "91.5%", "碱基质量阈值"}
                }
            },
            New Block With {.type = "heading", .level = 1, .content = "第二章 材料与方法"},
            New Block With {
                .type = "paragraph",
                .content = "图题使用五号宋体居中；表格采用三线表（上下粗线 1.5pt、表头下细线 0.75pt、无竖线）。"
            },
            New Block With {.type = "image", .url = imagePath, .alt = "图 2-1 CSS 主题样张测试图"},
            New Block With {
                .type = "list",
                .ordered = True,
                .items = {
                    "解析外部 CSS 样式文本；",
                    "映射为跨格式的 ReportTheme；",
                    "驱动各写入器输出报告。"
                }
            },
            New Block With {.type = "hr"},
            New Block With {.type = "heading", .level = 2, .content = "参考文献"},
            New Block With {
                .type = "paragraph",
                .content = "[1] 江南大学. 研究生学位论文要求及格式规范（2025 年修订）[S]. 2025."
            }
        }
    End Function

End Module
