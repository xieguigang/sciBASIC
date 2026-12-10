Imports System.Globalization
Imports System.Text

Namespace ApplicationServices.Report

    ''' <summary>
    ''' 报告文档样式主题：一份可跨输出格式（docx / pdf / rtf / xps / html）复用的版式定义。
    ''' </summary>
    ''' <remarks>
    ''' 本类型只承载样式数据，不包含任何渲染逻辑。主题可以来自代码（例如
    ''' <c>ThesisFormatting.ToReportTheme</c>），也可以由外部 CSS 文本解析得到
    ''' （见 <c>Microsoft.VisualBasic.MIME.Html.Language.CSS.Report.CssReportTheme</c>）。
    ''' 
    ''' 应用的约定：
    ''' <list type="bullet">
    ''' <item>值为 <c>Nothing</c> 的样式项表示"保持写入器内置默认值"，不会被覆盖；</item>
    ''' <item><see cref="Css"/> 保存原始 CSS 文本，仅供 <see cref="HtmlRender"/> 直出，不参与二进制格式渲染；</item>
    ''' <item>尺寸单位：<see cref="WordStyle"/> 的字号/段距/缩进为磅，<see cref="WordStyle.LineSpacing"/> 为倍数，
    ''' <see cref="TableStyle.BorderSize"/> 与三线表线宽为 1/8 磅，页面尺寸与 <see cref="TableStyle.CellPadding"/> 为 twips。</item>
    ''' </list>
    ''' </remarks>
    Public Class ReportTheme

        ''' <summary>主题名称（仅作标识）。</summary>
        Public Property Name As String = "default"

        ''' <summary>原始 CSS 文本；<see cref="HtmlRender"/> 在设置该主题时直接输出这段 CSS。</summary>
        Public Property Css As String = ""

        ' ====================================================================
        ' 页面（twips）
        ' ====================================================================

        ''' <summary>页面宽度（twips），默认 A4 宽 11906。</summary>
        Public Property PageWidth As Integer = 11906

        ''' <summary>页面高度（twips），默认 A4 高 16838。</summary>
        Public Property PageHeight As Integer = 16838

        ''' <summary>上边距（twips）。</summary>
        Public Property MarginTop As Integer = 1440

        ''' <summary>右边距（twips）。</summary>
        Public Property MarginRight As Integer = 1440

        ''' <summary>下边距（twips）。</summary>
        Public Property MarginBottom As Integer = 1440

        ''' <summary>左边距（twips）。</summary>
        Public Property MarginLeft As Integer = 1440

        ' ====================================================================
        ' 文字样式
        ' ====================================================================

        ''' <summary>文档默认样式（对应 CSS 的 <c>body</c>）。</summary>
        Public Property DefaultStyle As WordStyle

        ''' <summary>文档大标题样式（对应 CSS 的 <c>.doc-title</c>）。</summary>
        Public Property TitleStyle As WordStyle

        ''' <summary>1-6 级标题样式（对应 CSS 的 <c>h1</c>…<c>h6</c>）。</summary>
        Public Property HeadingStyles As WordStyle() = New WordStyle(5) {}

        ''' <summary>正文段落样式（对应 CSS 的 <c>p</c>）。</summary>
        Public Property BodyStyle As WordStyle

        ''' <summary>代码样式（对应 CSS 的 <c>pre</c>）。</summary>
        Public Property CodeStyle As WordStyle

        ''' <summary>引用块样式（对应 CSS 的 <c>blockquote</c>）。</summary>
        Public Property BlockquoteStyle As WordStyle

        ''' <summary>表格文字样式（对应 CSS 的 <c>td</c>）。</summary>
        Public Property TableTextStyle As WordStyle

        ''' <summary>图题/表题样式（对应 CSS 的 <c>caption</c>/<c>figcaption</c>）。</summary>
        Public Property CaptionStyle As WordStyle

        ''' <summary>参考文献条目样式（对应 CSS 的 <c>.reference</c>）。</summary>
        Public Property ReferenceStyle As WordStyle

        ''' <summary>表格样式（对应 CSS 的 <c>table</c>/<c>th</c>/<c>td</c>）。</summary>
        Public Property Table As TableStyle

        ''' <summary>是否使用三线表。</summary>
        Public Property UseThreeLineTable As Boolean = False

        ' ====================================================================
        ' 细节项（各写入器按自身能力尽力实现）
        ' ====================================================================

        ''' <summary>水平分隔线颜色（6 位十六进制）。</summary>
        Public Property HrColor As String = "BFBFBF"

        ''' <summary>水平分隔线粗细（1/8 磅）。</summary>
        Public Property HrSize As Integer = 6

        ''' <summary>代码块边框颜色（6 位十六进制）。</summary>
        Public Property CodeBorderColor As String = "D0D0D0"

        ''' <summary>代码块边框粗细（1/8 磅）。</summary>
        Public Property CodeBorderSize As Integer = 4

        ''' <summary>行内代码底色（6 位十六进制，空字符串表示无底色）。</summary>
        Public Property CodeSpanBackColor As String = "F2F2F2"

        ''' <summary>引用块左边线颜色（6 位十六进制，空字符串表示无边线）。</summary>
        Public Property QuoteBorderColor As String = "4472C4"

        ''' <summary>引用块左边线粗细（1/8 磅）。</summary>
        Public Property QuoteBorderSize As Integer = 24

        ''' <summary>引用块左缩进（twips）。</summary>
        Public Property QuoteIndent As Integer = 720

        ''' <summary>超链接颜色（6 位十六进制）。</summary>
        Public Property LinkColor As String = WordColors.LinkColor

        ''' <summary>图片段落对齐方式：left / center / right。</summary>
        Public Property ImageAlignment As String = "center"

        ''' <summary>1 级标题是否另起一页（对应 CSS 的 <c>break-before: page</c>）。</summary>
        Public Property PageBreakBeforeHeading1 As Boolean = False

        ''' <summary>
        ''' 与各写入器内置默认值完全一致的主题；应用它不会改变任何输出，
        ''' 同时作为从 CSS 解析时的"用户代理样式表"基线。
        ''' </summary>
        ''' <returns></returns>
        Public Shared Function CreateDefault() As ReportTheme
            Return New ReportTheme With {
                .Name = "default",
                .DefaultStyle = New WordStyle(),
                .TitleStyle = New WordStyle With {
                    .FontName = "Microsoft YaHei",
                    .FontNameEastAsia = "Microsoft YaHei",
                    .Size = 36,
                    .Bold = True,
                    .ForeColor = WordColors.DarkBlue,
                    .Alignment = "center",
                    .SpaceAfter = 12
                },
                .HeadingStyles = {
                    New WordStyle With {.FontName = "Microsoft YaHei", .FontNameEastAsia = "Microsoft YaHei", .Size = 24, .Bold = True, .ForeColor = WordColors.Heading1Color, .SpaceBefore = 12, .SpaceAfter = 6},
                    New WordStyle With {.FontName = "Microsoft YaHei", .FontNameEastAsia = "Microsoft YaHei", .Size = 22, .Bold = True, .ForeColor = WordColors.Heading2Color, .SpaceBefore = 10, .SpaceAfter = 6},
                    New WordStyle With {.FontName = "Microsoft YaHei", .FontNameEastAsia = "Microsoft YaHei", .Size = 20, .Bold = True, .ForeColor = WordColors.Heading3Color, .SpaceBefore = 10, .SpaceAfter = 4},
                    New WordStyle With {.FontName = "Microsoft YaHei", .FontNameEastAsia = "Microsoft YaHei", .Size = 18, .Bold = True, .ForeColor = WordColors.Heading1Color, .SpaceBefore = 8, .SpaceAfter = 4},
                    New WordStyle With {.FontName = "Microsoft YaHei", .FontNameEastAsia = "Microsoft YaHei", .Size = 16, .Bold = True, .ForeColor = WordColors.Heading2Color, .SpaceBefore = 6, .SpaceAfter = 4},
                    New WordStyle With {.FontName = "Microsoft YaHei", .FontNameEastAsia = "Microsoft YaHei", .Size = 14, .Bold = True, .ForeColor = WordColors.Heading2Color, .SpaceBefore = 6, .SpaceAfter = 2}
                },
                .BodyStyle = New WordStyle With {
                    .FontName = "Calibri",
                    .FontNameEastAsia = "Microsoft YaHei",
                    .Size = 11,
                    .LineSpacing = 1.5,
                    .SpaceAfter = 6
                },
                .CodeStyle = New WordStyle With {
                    .FontName = "Consolas",
                    .FontNameEastAsia = "Consolas",
                    .Size = 10,
                    .ForeColor = WordColors.DarkGray,
                    .BackColor = WordColors.CodeBg,
                    .SpaceBefore = 6,
                    .SpaceAfter = 6
                },
                .BlockquoteStyle = New WordStyle With {
                    .FontName = "Calibri",
                    .FontNameEastAsia = "Microsoft YaHei",
                    .Size = 11,
                    .Italic = True,
                    .ForeColor = WordColors.DarkGray,
                    .BackColor = WordColors.QuoteBg,
                    .SpaceBefore = 6,
                    .SpaceAfter = 6
                },
                .TableTextStyle = Nothing,
                .CaptionStyle = Nothing,
                .ReferenceStyle = Nothing,
                .Table = New TableStyle()
            }
        End Function

        ''' <summary>创建深拷贝。</summary>
        ''' <returns></returns>
        Public Function Clone() As ReportTheme
            Dim headings As WordStyle() = Nothing

            If HeadingStyles IsNot Nothing Then
                headings = New WordStyle(HeadingStyles.Length - 1) {}

                For i As Integer = 0 To HeadingStyles.Length - 1
                    If HeadingStyles(i) IsNot Nothing Then
                        headings(i) = HeadingStyles(i).Clone()
                    End If
                Next
            End If

            Return New ReportTheme With {
                .Name = Name,
                .Css = Css,
                .PageWidth = PageWidth,
                .PageHeight = PageHeight,
                .MarginTop = MarginTop,
                .MarginRight = MarginRight,
                .MarginBottom = MarginBottom,
                .MarginLeft = MarginLeft,
                .DefaultStyle = If(DefaultStyle Is Nothing, Nothing, DefaultStyle.Clone()),
                .TitleStyle = If(TitleStyle Is Nothing, Nothing, TitleStyle.Clone()),
                .HeadingStyles = headings,
                .BodyStyle = If(BodyStyle Is Nothing, Nothing, BodyStyle.Clone()),
                .CodeStyle = If(CodeStyle Is Nothing, Nothing, CodeStyle.Clone()),
                .BlockquoteStyle = If(BlockquoteStyle Is Nothing, Nothing, BlockquoteStyle.Clone()),
                .TableTextStyle = If(TableTextStyle Is Nothing, Nothing, TableTextStyle.Clone()),
                .CaptionStyle = If(CaptionStyle Is Nothing, Nothing, CaptionStyle.Clone()),
                .ReferenceStyle = If(ReferenceStyle Is Nothing, Nothing, ReferenceStyle.Clone()),
                .Table = If(Table Is Nothing, Nothing, Table.Clone()),
                .UseThreeLineTable = UseThreeLineTable,
                .HrColor = HrColor,
                .HrSize = HrSize,
                .CodeBorderColor = CodeBorderColor,
                .CodeBorderSize = CodeBorderSize,
                .CodeSpanBackColor = CodeSpanBackColor,
                .QuoteBorderColor = QuoteBorderColor,
                .QuoteBorderSize = QuoteBorderSize,
                .QuoteIndent = QuoteIndent,
                .LinkColor = LinkColor,
                .ImageAlignment = ImageAlignment,
                .PageBreakBeforeHeading1 = PageBreakBeforeHeading1
            }
        End Function

        ' ====================================================================
        ' CSS 序列化
        ' ====================================================================

        ''' <summary>
        ''' 把当前主题序列化为 CSS 文本。与 CSS 主题加载器互逆：加载器解析本方法输出的 CSS
        ''' 应当还原出等价的 <see cref="ReportTheme"/>。
        ''' </summary>
        ''' <returns>CSS 文本。</returns>
        Public Function ToCss() As String
            Dim css As New StringBuilder()
            Dim tt As WordStyle = If(TableTextStyle, BodyStyle)
            Dim borderPt As String = Pt(Table.BorderSize / 8.0)
            Dim borderColor As String = HexOf(Table.BorderColor)
            Dim paddingPt As String = Pt(Table.CellPadding / 20.0)

            Call css.AppendLine("@page {")
            Call css.AppendLine($"  size: {Pt(PageWidth / 20.0)} {Pt(PageHeight / 20.0)};")
            Call css.AppendLine($"  margin: {Pt(MarginTop / 20.0)} {Pt(MarginRight / 20.0)} {Pt(MarginBottom / 20.0)} {Pt(MarginLeft / 20.0)};")
            Call css.AppendLine("}")

            Call AppendRule(css, "body", DefaultStyle)
            Call AppendRule(css, ".doc-title", TitleStyle)

            If HeadingStyles IsNot Nothing Then
                For i As Integer = 0 To HeadingStyles.Length - 1
                    Call AppendRule(css, "h" & (i + 1), HeadingStyles(i))
                Next
            End If

            Call AppendRule(css, "p", BodyStyle)
            Call AppendRule(css, "pre", CodeStyle,
                            extra:={
                                "border: " & Pt(CodeBorderSize / 8.0) & " solid " & HexOf(CodeBorderColor),
                                "border-radius: 0"
                            })
            Call AppendRule(css, "code", CodeStyle,
                            extra:={"background-color: " & HexOf(CodeSpanBackColor)},
                            skipProperties:={"background-color"})
            Call AppendRule(css, "blockquote", BlockquoteStyle,
                            extra:={
                                "border: 0",
                                "border-left: " & Pt(QuoteBorderSize / 8.0) & " solid " & HexOf(QuoteBorderColor),
                                "padding-left: " & Pt(QuoteIndent / 20.0)
                            })

            Dim tableExtra As New List(Of String) From {"border-collapse: collapse"}

            If UseThreeLineTable Then
                Call tableExtra.Add("border-width: " & borderPt)
                Call tableExtra.Add("border-color: " & borderColor)
                Call tableExtra.Add("border-top: " & Pt(Table.ThreeLineOuterSize / 8.0) & " solid " & borderColor)
                Call tableExtra.Add("border-bottom: " & Pt(Table.ThreeLineOuterSize / 8.0) & " solid " & borderColor)
            Else
                Call tableExtra.Add("border: " & borderPt & " solid " & borderColor)
            End If

            Call AppendRule(css, "table", tt, tableExtra.ToArray)

            Dim thExtra As New List(Of String) From {
                "background-color: " & HexOf(Table.HeaderBackColor),
                "color: " & HexOf(Table.HeaderForeColor),
                "font-weight: " & If(Table.HeaderBold, "bold", "normal"),
                "padding: " & paddingPt
            }

            Dim tdExtra As New List(Of String) From {"padding: " & paddingPt}

            If UseThreeLineTable Then
                Call thExtra.Add("border: 0")
                Call thExtra.Add("border-bottom: " & Pt(Table.ThreeLineInnerSize / 8.0) & " solid " & borderColor)
                Call tdExtra.Add("border: 0")
            Else
                Call thExtra.Add("border: " & borderPt & " solid " & borderColor)
                Call tdExtra.Add("border: " & borderPt & " solid " & borderColor)
            End If

            Call AppendRule(css, "th", tt, thExtra.ToArray,
                            skipProperties:={"background-color", "color", "font-weight"})
            Call AppendRule(css, "td", tt, tdExtra.ToArray)
            Call AppendRule(css, "tbody tr", Nothing,
                            extra:={"background-color: " & HexOrTransparent(Table.AltRowBackColor)})

            If CaptionStyle IsNot Nothing Then
                Call AppendRule(css, "caption, figcaption", CaptionStyle)
            End If

            Call AppendRule(css, "hr", Nothing,
                            extra:={
                                "border: 0",
                                "border-top: " & Pt(HrSize / 8.0) & " solid " & HexOf(HrColor)
                            })
            Call AppendRule(css, "a", Nothing,
                            extra:={
                                "color: " & HexOf(LinkColor),
                                "text-decoration: underline"
                            })

            If ReferenceStyle IsNot Nothing Then
                Call AppendRule(css, ".reference", ReferenceStyle)
            End If

            If PageBreakBeforeHeading1 Then
                Call css.AppendLine("@media print {")
                Call css.AppendLine("  h1 { break-before: page; }")
                Call css.AppendLine("}")
            End If

            Return css.ToString()
        End Function

        Private Shared Sub AppendRule(css As StringBuilder, selector As String, style As WordStyle,
                                      Optional extra As String() = Nothing,
                                      Optional skipProperties As String() = Nothing)
            Call css.AppendLine(selector & " {")

            If style IsNot Nothing Then
                Call css.AppendLine("  font-family: " & FontFamily(style) & ";")
                Call css.AppendLine("  font-size: " & Pt(style.Size) & ";")

                If Not IsSkipped(skipProperties, "font-weight") Then
                    Call css.AppendLine("  font-weight: " & If(style.Bold, "bold", "normal") & ";")
                End If

                Call css.AppendLine("  font-style: " & If(style.Italic, "italic", "normal") & ";")
                Call css.AppendLine("  text-decoration: " & If(style.Underline, "underline", "none") & ";")

                If Not IsSkipped(skipProperties, "color") Then
                    Call css.AppendLine("  color: " & HexOf(style.ForeColor) & ";")
                End If
                If Not IsSkipped(skipProperties, "background-color") Then
                    Call css.AppendLine("  background-color: " & HexOrTransparent(style.BackColor) & ";")
                End If

                Call css.AppendLine("  text-align: " & style.Alignment & ";")
                Call css.AppendLine("  line-height: " & Num(style.LineSpacing) & ";")
                Call css.AppendLine("  margin-top: " & Pt(style.SpaceBefore) & ";")
                Call css.AppendLine("  margin-bottom: " & Pt(style.SpaceAfter) & ";")
                Call css.AppendLine("  text-indent: " & Pt(style.FirstLineIndent) & ";")
            End If

            If extra IsNot Nothing Then
                For Each line As String In extra
                    Call css.AppendLine("  " & line & ";")
                Next
            End If

            Call css.AppendLine("}")
        End Sub

        Private Shared Function IsSkipped(names As String(), name As String) As Boolean
            If names Is Nothing Then Return False

            For Each item As String In names
                If String.Equals(item, name, StringComparison.OrdinalIgnoreCase) Then Return True
            Next

            Return False
        End Function

        Private Shared Function FontFamily(style As WordStyle) As String
            Dim names As New List(Of String)

            If Not String.IsNullOrWhiteSpace(style.FontName) Then
                Call names.Add(Quote(style.FontName))
            End If
            If Not String.IsNullOrWhiteSpace(style.FontNameEastAsia) AndAlso
                Not String.Equals(style.FontName, style.FontNameEastAsia, StringComparison.OrdinalIgnoreCase) Then

                Call names.Add(Quote(style.FontNameEastAsia))
            End If

            ' 追加通用族名，保证加载器能够区分西文字体与东亚字体
            Call names.Add("serif")

            Return String.Join(", ", names)
        End Function

        Private Shared Function Quote(name As String) As String
            Return """" & name.Replace("""", "") & """"
        End Function

        Private Shared Function Pt(value As Double) As String
            Return Num(value) & "pt"
        End Function

        Private Shared Function Num(value As Double) As String
            Return value.ToString("0.####", CultureInfo.InvariantCulture)
        End Function

        Private Shared Function HexOf(colorValue As String) As String
            Return HexOrTransparent(colorValue)
        End Function

        Private Shared Function HexOrTransparent(colorValue As String) As String
            If String.IsNullOrWhiteSpace(colorValue) Then
                Return "transparent"
            End If

            Return "#" & colorValue.Trim().TrimStart("#"c)
        End Function

    End Class
End Namespace
