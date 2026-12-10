#Region "Microsoft.VisualBasic::e2ea3f229886b5140098401fe99732c8, mime\applicationvnd.openxmlformats-officedocument.wordprocessingml.document\docx\WordDocument.vb"

' Author:
' 
'       asuka (amethyst.asuka@gcmodeller.org)
'       xie (genetics@smrucc.org)
'       xieguigang (xie.guigang@live.com)
' 
' Copyright (c) 2018 GPL3 Licensed
' 
' 
' GNU GENERAL PUBLIC LICENSE (GPL3)
' 
' 
' This program is free software: you can redistribute it and/or modify
' it under the terms of the GNU General Public License as published by
' the Free Software Foundation, either version 3 of the License, or
' (at your option) any later version.
' 
' This program is distributed in the hope that it will be useful,
' but WITHOUT ANY WARRANTY; without even the implied warranty of
' MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
' GNU General Public License for more details.
' 
' You should have received a copy of the GNU General Public License
' along with this program. If not, see <http://www.gnu.org/licenses/>.



' /********************************************************************************/

' Summaries:


' Code Statistics:

'   Total Lines: 1721
'    Code Lines: 1207 (70.13%)
' Comment Lines: 278 (16.15%)
'    - Xml Docs: 49.64%
' 
'   Blank Lines: 236 (13.71%)
'     File Size: 86.15 KB


' Module OOXMLNamespaces
' 
' 
' 
' Class WordDocument
' 
'     Properties: ApplicationName, Author, Description, Subject, Tags
'                 Title
' 
'     Constructor: (+1 Overloads) Sub New
' 
'     Function: AddHeaderFooterPart, Blockquote, BlockquoteStyle, BuildSectionPr, CaptionStyle
'               CodeBlock, CodeStyle, DefaultStyle, DefinitionList, DocTitle
'               EndSection, FooterPageNumbers, Formula, GetAlign, GetBlockquoteStyle
'               GetBodyXml, GetCodeStyle, GetDefaultStyle, GetFinalSectionPr, GetHeaderFooterParts
'               GetHeadingStyles, GetImages, GetMargins, GetPageHeight, GetPageWidth
'               GetParagraphStyle, GetTableStyle, GetTitleStyle, GetUseEvenOddHeaders, H1
'               H2, H3, H4, H5, H6
'               HeaderEven, HeaderOdd, Heading, HeadingStyle, Hr
'               IDW_Blockquote, IDW_BlockquoteStyle, IDW_CodeBlock, IDW_CodeStyle, IDW_DefaultStyle
'               IDW_DefinitionList, IDW_DocTitle, IDW_H1, IDW_H2, IDW_H3
'               IDW_H4, IDW_H5, IDW_H6, IDW_Heading, IDW_HeadingStyle
'               IDW_Hr, IDW_Image, IDW_List, IDW_PageBreak, IDW_PageSetup
'               IDW_PageSetupA4, IDW_PageSetupLetter, IDW_Paragraph, IDW_Paragraph2, IDW_ParagraphStyle
'               IDW_Table1, IDW_Table2, IDW_Table3, IDW_TableAutoFitContents1, IDW_TableAutoFitContents2
'               IDW_TableAutoFitWindow1, IDW_TableAutoFitWindow2, IDW_TableStyle, IDW_TaskList, IDW_TitleStyle
'               IDW_Toc, IDW_WriteBlocks, Image, JcVal, List
'               NextRelId, PageBreak, PageSetup, PageSetupA4, PageSetupLetter
'               (+2 Overloads) Paragraph, ParagraphStyle, PtToTwip, (+3 Overloads) Table, (+2 Overloads) TableAutoFitContents
'               (+2 Overloads) TableAutoFitWindow, TableStyle, TableTextStyle, TaskList, ThreeLineTable
'               TitleStyle, Toc, ToEmu, ToJagged1D, ToJagged2D
'               UnescapeMarkdown, WriteAutoFitTable, WriteBlocks, XEsc
' 
'     Sub: AppendInlineRuns, AppendRunXml, ParseInlineRuns, ResolveImageExtent, Save
'          WriteBlock
'     Class HeaderFooterPart
' 
'         Properties: Kind, RelId, Xml
' 
'     Class SectionDef
' 
'         Properties: FooterRelId, HeaderEvenRelId, HeaderOddRelId, PageNumFmt, PageNumStart
' 
'     Class ImageEntry
' 
'         Properties: Data, Extension, HeightEmu, RelId, WidthEmu
' 
'     Class InlineRun
' 
' 
' 
' 
' 
' /********************************************************************************/

#End Region

' ============================================================================
' WordDocument.vb - Word 文档生成器主类
'
' 流式 API 设计：
'   Dim docx As New WordDocument(author:="张三", title:="报告", tags:={"报告"})
'   docx.HeadingStyle(1, New WordStyle With {.ForeColor = "0000FF", .Size = 25})
'       .ParagraphStyle(New WordStyle With {.Size = 12})
'       .Title("文档标题")
'       .Toc()
'       .H1("第一章 概述")
'       .H2("1.1 背景")
'       .Paragraph("正文内容...")
'       .Table({"列1", "列2"}, {{"a", "b"}, {"c", "d"}})
'       .Image("chart.png", caption:="图1")
'       .PageBreak()
'       .Save("output.docx")
'
' 内部维护一个 StringBuilder 收集 body XML 片段，
' Save 时由 DocxPackager 组装完整的 .docx 包。
' ============================================================================

Imports System.Drawing
Imports System.IO
Imports System.Text
Imports Microsoft.VisualBasic.ApplicationServices.Report
Imports Microsoft.VisualBasic.Imaging.BitmapImage
Imports Microsoft.VisualBasic.MIME.application.xml.MathML
Imports std = System.Math

' OOXML 命名空间（与 DocxPackager 中的定义保持一致）
Friend Module OOXMLNamespaces
    Friend Const NS_W As String = "http://schemas.openxmlformats.org/wordprocessingml/2006/main"
    Friend Const NS_R As String = "http://schemas.openxmlformats.org/officeDocument/2006/relationships"
End Module

''' <summary>
''' Word 文档生成器。
''' 支持通过流式 API 构建 docx 文档，包括标题、段落、表格、图片、
''' 目录(TOC)、分页符、代码块、引用、列表等。
''' </summary>
Public Class WordDocument : Implements IDocumentWriter

    ' === 元数据 ===
    Public Property Author As String = "" Implements IDocumentWriter.Author
    Public Property Title As String = "" Implements IDocumentWriter.Title
    Public Property Subject As String = "" Implements IDocumentWriter.Subject
    Public Property Description As String = "" Implements IDocumentWriter.Description
    Public Property Tags As String() = {} Implements IDocumentWriter.Tags
    Public Property ApplicationName As String = "VB.NET WordDocument Generator" Implements IDocumentWriter.ApplicationName

    ' === 页面设置 (twips) ===
    Private _pageWidth As Integer = 11906   ' A4 宽
    Private _pageHeight As Integer = 16838  ' A4 高
    Private _marginTop As Integer = 1440    ' 1 英寸
    Private _marginRight As Integer = 1440
    Private _marginBottom As Integer = 1440
    Private _marginLeft As Integer = 1440

    ' === 样式 ===
    Private _defaultStyle As New WordStyle()
    Private _headingStyles(5) As WordStyle  ' 索引 0-5 对应 H1-H6
    Private _paragraphStyle As WordStyle
    Private _tableStyle As New TableStyle()
    Private _codeStyle As WordStyle
    Private _blockquoteStyle As WordStyle
    Private _titleStyle As WordStyle
    Private _tableTextStyle As WordStyle    ' 表格文字样式（Nothing 时回退 _paragraphStyle）
    Private _captionStyle As WordStyle      ' 图注/题注样式（Nothing 时使用内置默认样式）
    Private _threeLineTable As Boolean = False ' True 时 Table 使用三线表（国际通行学术表格）

    ' === CSS 主题细节项 ===
    Private _hrColor As String = "BFBFBF"
    Private _hrSize As Integer = 6
    Private _codeBorderColor As String = "D0D0D0"
    Private _codeBorderSize As Integer = 4
    Private _codeSpanBackColor As String = "F2F2F2"
    Private _quoteBorderColor As String = "4472C4"
    Private _quoteBorderSize As Integer = 24
    Private _quoteIndent As Integer = 720
    Private _linkColor As String = WordColors.LinkColor
    Private _imageAlignment As String = "center"
    Private _pageBreakBeforeH1 As Boolean = False
    Private _themeApplied As Boolean = False
    Private _writtenBlocks As Integer = 0

    ' === 内部状态 ===
    Private _body As New StringBuilder()
    Private _images As New List(Of ImageEntry)()
    Private _imageRelIdCounter As Integer = 2  ' rId1=styles, rId2=settings
    Private _imageIdCounter As Integer = 0

    ' === 页眉页脚 / 多节 ===
    Private _headerFooterParts As New List(Of HeaderFooterPart)()
    Private _hfPartCache As New Dictionary(Of String, String)()
    Private _sections As New List(Of SectionDef)()
    Private _curSection As New SectionDef()
    Private _useEvenOddHeaders As Boolean = False

    ''' <summary>页眉/页脚部件信息（word/headerN.xml 或 word/footerN.xml）。</summary>
    Friend Class HeaderFooterPart
        Public Property RelId As String
        Public Property Kind As String      ' "header" / "footer"
        Public Property Xml As String       ' 部件完整 XML
    End Class

    ''' <summary>
    ''' 节属性定义。每个节可独立设置奇偶页页眉与页脚页码格式；
    ''' sectPr 位于节末（段落级 sectPr 或文档末尾的 body 级 sectPr）。
    ''' </summary>
    Friend Class SectionDef
        Public Property HeaderOddRelId As String = ""   ' 奇数页页眉（evenAndOddHeaders 开启时 default 类型即奇数页）
        Public Property HeaderEvenRelId As String = ""  ' 偶数页页眉
        Public Property FooterRelId As String = ""      ' 页脚（居中 PAGE 页码域，格式由 pgNumType 决定）
        Public Property PageNumFmt As String = ""       ' 页码格式：upperRoman（前置部分）/ decimal（正文）；空=不指定
        Public Property PageNumStart As Integer = 0     ' 页码起始号；0=续前节
    End Class

    ''' <summary>图像嵌入信息。</summary>
    Friend Class ImageEntry
        Public Property RelId As String
        Public Property Extension As String
        Public Property Data As Byte()
        Public Property WidthEmu As Integer
        Public Property HeightEmu As Integer
    End Class

    ' === 构造函数 ===

    Public Sub New(Optional author As String = "",
                   Optional title As String = "",
                   Optional tags As String() = Nothing,
                   Optional subject As String = "",
                   Optional description As String = "")
        Me.Author = author
        Me.Title = title
        If tags IsNot Nothing Then Me.Tags = tags
        Me.Subject = subject
        Me.Description = description

        ' 默认标题样式
        _headingStyles(0) = New WordStyle With {.FontName = "Microsoft YaHei", .FontNameEastAsia = "Microsoft YaHei", .Size = 24, .Bold = True, .ForeColor = WordColors.Heading1Color, .SpaceBefore = 12, .SpaceAfter = 6}
        _headingStyles(1) = New WordStyle With {.FontName = "Microsoft YaHei", .FontNameEastAsia = "Microsoft YaHei", .Size = 22, .Bold = True, .ForeColor = WordColors.Heading2Color, .SpaceBefore = 10, .SpaceAfter = 6}
        _headingStyles(2) = New WordStyle With {.FontName = "Microsoft YaHei", .FontNameEastAsia = "Microsoft YaHei", .Size = 20, .Bold = True, .ForeColor = WordColors.Heading3Color, .SpaceBefore = 10, .SpaceAfter = 4}
        _headingStyles(3) = New WordStyle With {.FontName = "Microsoft YaHei", .FontNameEastAsia = "Microsoft YaHei", .Size = 18, .Bold = True, .ForeColor = WordColors.Heading1Color, .SpaceBefore = 8, .SpaceAfter = 4}
        _headingStyles(4) = New WordStyle With {.FontName = "Microsoft YaHei", .FontNameEastAsia = "Microsoft YaHei", .Size = 16, .Bold = True, .ForeColor = WordColors.Heading2Color, .SpaceBefore = 6, .SpaceAfter = 4}
        _headingStyles(5) = New WordStyle With {.FontName = "Microsoft YaHei", .FontNameEastAsia = "Microsoft YaHei", .Size = 14, .Bold = True, .ForeColor = WordColors.Heading2Color, .SpaceBefore = 6, .SpaceAfter = 2}

        ' 默认正文样式
        _paragraphStyle = New WordStyle With {.FontName = "Calibri", .FontNameEastAsia = "Microsoft YaHei", .Size = 11, .LineSpacing = 1.5, .SpaceAfter = 6}

        ' 默认代码样式
        _codeStyle = New WordStyle With {.FontName = "Consolas", .FontNameEastAsia = "Consolas", .Size = 10, .ForeColor = WordColors.DarkGray, .BackColor = WordColors.CodeBg, .SpaceBefore = 6, .SpaceAfter = 6}

        ' 默认引用样式
        _blockquoteStyle = New WordStyle With {.FontName = "Calibri", .FontNameEastAsia = "Microsoft YaHei", .Size = 11, .Italic = True, .ForeColor = WordColors.DarkGray, .BackColor = WordColors.QuoteBg, .SpaceBefore = 6, .SpaceAfter = 6}

        ' 默认标题样式
        _titleStyle = New WordStyle With {.FontName = "Microsoft YaHei", .FontNameEastAsia = "Microsoft YaHei", .Size = 36, .Bold = True, .ForeColor = WordColors.DarkBlue, .Alignment = "center", .SpaceAfter = 12}
    End Sub

    ' ========================================================================
    ' 样式设置 (流式 API)
    ' ========================================================================

    ''' <summary>设置指定级别的标题样式 (level 1-6)。</summary>
    Public Function HeadingStyle(level As Integer, style As WordStyle) As WordDocument
        If level >= 1 AndAlso level <= 6 Then
            _headingStyles(level - 1) = style
        End If
        Return Me
    End Function

    ''' <summary>设置正文段落样式。</summary>
    Public Function ParagraphStyle(style As WordStyle) As WordDocument
        _paragraphStyle = style
        Return Me
    End Function

    ''' <summary>设置文档默认样式。</summary>
    Public Function DefaultStyle(style As WordStyle) As WordDocument
        _defaultStyle = style
        Return Me
    End Function

    ''' <summary>设置表格样式。</summary>
    Public Function TableStyle(style As TableStyle) As WordDocument
        _tableStyle = style
        Return Me
    End Function

    ''' <summary>设置表格文字样式（表头字体/字号与单元格内容）。未设置时回退为正文样式。</summary>
    Public Function TableTextStyle(style As WordStyle) As WordDocument
        _tableTextStyle = style
        Return Me
    End Function

    ''' <summary>设置图注/题注样式（Image 的 caption 段落）。未设置时使用内置默认样式。</summary>
    Public Function CaptionStyle(style As WordStyle) As WordDocument
        _captionStyle = style
        Return Me
    End Function

    ''' <summary>设置 Table 方法是否采用三线表（仅顶线、表头下分隔线、底线，无竖线）。</summary>
    Public Function ThreeLineTable(use As Boolean) As WordDocument
        _threeLineTable = use
        Return Me
    End Function

    ''' <summary>设置代码块样式。</summary>
    Public Function CodeStyle(style As WordStyle) As WordDocument
        _codeStyle = style
        Return Me
    End Function

    ''' <summary>设置引用块样式。</summary>
    Public Function BlockquoteStyle(style As WordStyle) As WordDocument
        _blockquoteStyle = style
        Return Me
    End Function

    ''' <summary>设置文档标题样式。</summary>
    Public Function TitleStyle(style As WordStyle) As WordDocument
        _titleStyle = style
        Return Me
    End Function

    ''' <summary>
    ''' 应用一份样式主题（页面 + 全部文字/表格样式 + 细节项）。
    ''' </summary>
    ''' <param name="theme">样式主题；样式项为 Nothing 时保持写入器内置默认值。</param>
    ''' <returns>自身，便于链式调用。</returns>
    Public Function ApplyTheme(theme As ReportTheme) As WordDocument
        If theme Is Nothing Then Return Me

        Call PageSetup(theme.PageWidth, theme.PageHeight,
                       theme.MarginTop, theme.MarginRight, theme.MarginBottom, theme.MarginLeft)

        If theme.DefaultStyle IsNot Nothing Then Call DefaultStyle(theme.DefaultStyle.Clone())
        If theme.TitleStyle IsNot Nothing Then Call TitleStyle(theme.TitleStyle.Clone())
        If theme.BodyStyle IsNot Nothing Then Call ParagraphStyle(theme.BodyStyle.Clone())
        If theme.CodeStyle IsNot Nothing Then Call CodeStyle(theme.CodeStyle.Clone())
        If theme.BlockquoteStyle IsNot Nothing Then Call BlockquoteStyle(theme.BlockquoteStyle.Clone())
        If theme.TableTextStyle IsNot Nothing Then Call TableTextStyle(theme.TableTextStyle.Clone())
        If theme.CaptionStyle IsNot Nothing Then Call CaptionStyle(theme.CaptionStyle.Clone())
        If theme.Table IsNot Nothing Then Call TableStyle(theme.Table.Clone())

        If theme.HeadingStyles IsNot Nothing Then
            For i As Integer = 0 To theme.HeadingStyles.Length - 1
                If theme.HeadingStyles(i) IsNot Nothing Then
                    Call HeadingStyle(i + 1, theme.HeadingStyles(i).Clone())
                End If
            Next
        End If

        _threeLineTable = theme.UseThreeLineTable

        _hrColor = theme.HrColor
        _hrSize = theme.HrSize
        _codeBorderColor = theme.CodeBorderColor
        _codeBorderSize = theme.CodeBorderSize
        _codeSpanBackColor = theme.CodeSpanBackColor
        _quoteBorderColor = theme.QuoteBorderColor
        _quoteBorderSize = theme.QuoteBorderSize
        _quoteIndent = theme.QuoteIndent
        _linkColor = theme.LinkColor
        _imageAlignment = theme.ImageAlignment
        _pageBreakBeforeH1 = theme.PageBreakBeforeHeading1
        _themeApplied = True

        Return Me
    End Function

    ''' <summary>设置页面尺寸和边距 (twips)。</summary>
    Public Function PageSetup(pageWidth As Integer, pageHeight As Integer,
                              marginTop As Integer, marginRight As Integer,
                              marginBottom As Integer, marginLeft As Integer) As WordDocument
        _pageWidth = pageWidth
        _pageHeight = pageHeight
        _marginTop = marginTop
        _marginRight = marginRight
        _marginBottom = marginBottom
        _marginLeft = marginLeft
        Return Me
    End Function

    ''' <summary>A4 纸张，1 英寸边距。</summary>
    Public Function PageSetupA4() As WordDocument
        Return PageSetup(11906, 16838, 1440, 1440, 1440, 1440)
    End Function

    ''' <summary>Letter 纸张，1 英寸边距。</summary>
    Public Function PageSetupLetter() As WordDocument
        Return PageSetup(12240, 15840, 1440, 1440, 1440, 1440)
    End Function

    ' ========================================================================
    ' 内容写入方法 (流式 API，均返回 Me)
    ' ========================================================================

    ''' <summary>写入文档标题（居中大字号，非 heading 样式）。</summary>
    Public Function DocTitle(text As String) As WordDocument
        Dim s As WordStyle = _titleStyle
        _body.Append("<w:p><w:pPr>")
        ' 注意：pPr 子元素必须遵循 CT_PPrBase 序列：shd -> spacing -> jc，否则 Word 拒绝打开
        If s.BackColor <> "" Then _body.Append($"<w:shd w:val=""clear"" w:color=""auto"" w:fill=""{s.BackColor}""/>")
        _body.Append($"<w:spacing w:before=""{PtToTwip(s.SpaceBefore)}"" w:after=""{PtToTwip(s.SpaceAfter)}"" w:line=""{CInt(s.LineSpacing * 240)}"" w:lineRule=""auto""/>")
        _body.Append($"<w:jc w:val=""{JcVal(s.Alignment)}""/>")
        _body.Append("</w:pPr><w:r><w:rPr>")
        _body.Append($"<w:rFonts w:ascii=""{s.FontName}"" w:eastAsia=""{s.FontNameEastAsia}"" w:hAnsi=""{s.FontName}""/>")
        If s.Bold Then _body.Append("<w:b/>")
        If s.Italic Then _body.Append("<w:i/>")
        If s.Underline Then _body.Append("<w:u w:val=""single""/>")
        _body.Append($"<w:color w:val=""{s.ForeColor}""/>")
        _body.Append($"<w:sz w:val=""{CInt(s.Size * 2)}""/>")
        _body.Append($"<w:szCs w:val=""{CInt(s.Size * 2)}""/>")
        _body.Append("</w:rPr>")
        _body.Append($"<w:t xml:space=""preserve"">{XEsc(text)}</w:t></w:r></w:p>")
        Return Me
    End Function

    ''' <summary>写入一级标题。</summary>
    Public Function H1(text As String) As WordDocument
        Return Heading(1, text)
    End Function

    ''' <summary>写入二级标题。</summary>
    Public Function H2(text As String) As WordDocument
        Return Heading(2, text)
    End Function

    ''' <summary>写入三级标题。</summary>
    Public Function H3(text As String) As WordDocument
        Return Heading(3, text)
    End Function

    ''' <summary>写入四级标题。</summary>
    Public Function H4(text As String) As WordDocument
        Return Heading(4, text)
    End Function

    ''' <summary>写入五级标题。</summary>
    Public Function H5(text As String) As WordDocument
        Return Heading(5, text)
    End Function

    ''' <summary>写入六级标题。</summary>
    Public Function H6(text As String) As WordDocument
        Return Heading(6, text)
    End Function

    ''' <summary>写入指定级别的标题 (level 1-6)。</summary>
    Public Function Heading(level As Integer, text As String) As WordDocument
        If level < 1 Then level = 1
        If level > 6 Then level = 6
        Dim s As WordStyle = _headingStyles(level - 1)

        _body.Append("<w:p><w:pPr>")
        _body.Append($"<w:pStyle w:val=""Heading{level}""/>")
        ' 注意：pPr 子元素必须遵循 CT_PPrBase 序列：shd -> spacing -> jc，否则 Word 拒绝打开
        If s.BackColor <> "" Then _body.Append($"<w:shd w:val=""clear"" w:color=""auto"" w:fill=""{s.BackColor}""/>")
        _body.Append($"<w:spacing w:before=""{PtToTwip(s.SpaceBefore)}"" w:after=""{PtToTwip(s.SpaceAfter)}"" w:line=""{CInt(s.LineSpacing * 240)}"" w:lineRule=""auto""/>")
        If s.Alignment <> "left" Then _body.Append($"<w:jc w:val=""{JcVal(s.Alignment)}""/>")
        _body.Append("</w:pPr><w:r><w:rPr>")
        _body.Append($"<w:rFonts w:ascii=""{s.FontName}"" w:eastAsia=""{s.FontNameEastAsia}"" w:hAnsi=""{s.FontName}""/>")
        If s.Bold Then _body.Append("<w:b/>")
        If s.Italic Then _body.Append("<w:i/>")
        _body.Append($"<w:color w:val=""{s.ForeColor}""/>")
        _body.Append($"<w:sz w:val=""{CInt(s.Size * 2)}""/>")
        _body.Append($"<w:szCs w:val=""{CInt(s.Size * 2)}""/>")
        _body.Append("</w:rPr>")
        _body.Append($"<w:t xml:space=""preserve"">{XEsc(text)}</w:t></w:r></w:p>")
        Return Me
    End Function

    ''' <summary>写入正文段落。</summary>
    Public Function Paragraph(text As String) As WordDocument
        Return Paragraph(text, _paragraphStyle)
    End Function

    ''' <summary>写入正文段落（指定样式）。</summary>
    Public Function Paragraph(text As String, style As WordStyle) As WordDocument
        _body.Append("<w:p><w:pPr>")
        ' 注意：pPr 子元素必须遵循 CT_PPrBase 序列：shd -> spacing -> ind -> jc，否则 Word 拒绝打开
        If style.BackColor <> "" Then _body.Append($"<w:shd w:val=""clear"" w:color=""auto"" w:fill=""{style.BackColor}""/>")
        _body.Append($"<w:spacing w:before=""{PtToTwip(style.SpaceBefore)}"" w:after=""{PtToTwip(style.SpaceAfter)}"" w:line=""{CInt(style.LineSpacing * 240)}"" w:lineRule=""auto""/>")
        If style.FirstLineIndent > 0 Then _body.Append($"<w:ind w:firstLine=""{PtToTwip(style.FirstLineIndent)}""/>")
        If style.Alignment <> "left" Then _body.Append($"<w:jc w:val=""{JcVal(style.Alignment)}""/>")
        _body.Append("</w:pPr>")

        ' 支持多行文本
        Dim lines As String() = text.Split({vbCrLf, vbLf, vbCr}, StringSplitOptions.None)
        For i As Integer = 0 To lines.Length - 1
            If i > 0 Then
                _body.Append("<w:r><w:br/></w:r>")
            End If

            Call AppendInlineRuns(lines(i), style)
        Next

        _body.Append("</w:p>")
        Return Me
    End Function

    ''' <summary>写入代码块（等宽字体，灰色背景）。</summary>
    Public Function CodeBlock(code As String, Optional language As String = "") As WordDocument
        Dim s As WordStyle = _codeStyle
        _body.Append("<w:p><w:pPr>")
        ' 注意：pPr 子元素必须遵循 CT_PPrBase 序列：pBdr -> shd -> spacing，否则 Word 拒绝打开；
        ' pBdr 内部子元素遵循 CT_PBdr 序列：top -> left -> bottom -> right
        _body.Append("<w:pBdr>")
        _body.Append($"<w:top w:val=""single"" w:sz=""{_codeBorderSize}"" w:space=""4"" w:color=""{If(_codeBorderColor, "D0D0D0")}""/>")
        _body.Append($"<w:left w:val=""single"" w:sz=""{_codeBorderSize}"" w:space=""4"" w:color=""{If(_codeBorderColor, "D0D0D0")}""/>")
        _body.Append($"<w:bottom w:val=""single"" w:sz=""{_codeBorderSize}"" w:space=""4"" w:color=""{If(_codeBorderColor, "D0D0D0")}""/>")
        _body.Append($"<w:right w:val=""single"" w:sz=""{_codeBorderSize}"" w:space=""4"" w:color=""{If(_codeBorderColor, "D0D0D0")}""/>")
        _body.Append("</w:pBdr>")
        If s.BackColor <> "" Then _body.Append($"<w:shd w:val=""clear"" w:color=""auto"" w:fill=""{s.BackColor}""/>")
        _body.Append($"<w:spacing w:before=""{PtToTwip(s.SpaceBefore)}"" w:after=""{PtToTwip(s.SpaceAfter)}"" w:line=""240"" w:lineRule=""auto""/>")
        _body.Append("</w:pPr>")

        ' 代码内容（每行一个 run，用 <w:br/> 换行）
        Dim lines As String() = code.Split({vbCrLf, vbLf}, StringSplitOptions.None)
        For i As Integer = 0 To lines.Length - 1
            If i > 0 Then
                _body.Append("<w:r><w:br/></w:r>")
            End If
            _body.Append("<w:r><w:rPr>")
            _body.Append($"<w:rFonts w:ascii=""{s.FontName}"" w:eastAsia=""{s.FontNameEastAsia}"" w:hAnsi=""{s.FontName}""/>")
            _body.Append($"<w:color w:val=""{s.ForeColor}""/>")
            _body.Append($"<w:sz w:val=""{CInt(s.Size * 2)}""/>")
            _body.Append("</w:rPr>")
            _body.Append($"<w:t xml:space=""preserve"">{XEsc(lines(i))}</w:t></w:r>")
        Next

        _body.Append("</w:p>")
        Return Me
    End Function

    ''' <summary>写入引用块。</summary>
    Public Function Blockquote(text As String) As WordDocument
        Dim s As WordStyle = _blockquoteStyle
        _body.Append("<w:p><w:pPr>")
        ' 注意：pPr 子元素必须遵循 CT_PPrBase 序列：pBdr -> shd -> spacing -> ind，否则 Word 拒绝打开
        _body.Append("<w:pBdr>")
        If _quoteBorderSize > 0 AndAlso Not String.IsNullOrEmpty(_quoteBorderColor) Then
            _body.Append($"<w:left w:val=""single"" w:sz=""{_quoteBorderSize}"" w:space=""8"" w:color=""{_quoteBorderColor}""/>")
        End If
        _body.Append("</w:pBdr>")
        If s.BackColor <> "" Then _body.Append($"<w:shd w:val=""clear"" w:color=""auto"" w:fill=""{s.BackColor}""/>")
        _body.Append($"<w:spacing w:before=""{PtToTwip(s.SpaceBefore)}"" w:after=""{PtToTwip(s.SpaceAfter)}"" w:line=""{CInt(s.LineSpacing * 240)}"" w:lineRule=""auto""/>")
        If _quoteIndent > 0 Then _body.Append($"<w:ind w:left=""{_quoteIndent}""/>")
        _body.Append("</w:pPr><w:r><w:rPr>")
        _body.Append($"<w:rFonts w:ascii=""{s.FontName}"" w:eastAsia=""{s.FontNameEastAsia}"" w:hAnsi=""{s.FontName}""/>")
        If s.Italic Then _body.Append("<w:i/>")
        _body.Append($"<w:color w:val=""{s.ForeColor}""/>")
        _body.Append($"<w:sz w:val=""{CInt(s.Size * 2)}""/>")
        _body.Append("</w:rPr>")

        Dim lines As String() = text.Split({vbCrLf, vbLf, vbCr}, StringSplitOptions.None)
        For i As Integer = 0 To lines.Length - 1
            If i > 0 Then _body.Append("<w:br/>")
            _body.Append($"<w:t xml:space=""preserve"">{XEsc(lines(i))}</w:t>")
        Next
        _body.Append("</w:r></w:p>")
        Return Me
    End Function

    ''' <summary>写入列表（有序或无序）。</summary>
    Public Function List(items As String(), Optional ordered As Boolean = False) As WordDocument
        Dim numFmt As String = If(ordered, "decimal", "bullet")
        Dim numId As Integer = If(ordered, 1, 2)

        For Each item As String In items
            _body.Append("<w:p><w:pPr>")
            _body.Append($"<w:numPr><w:ilvl w:val=""0""/><w:numId w:val=""{numId}""/></w:numPr>")
            _body.Append($"<w:spacing w:after=""60""/>")
            _body.Append("</w:pPr><w:r><w:rPr>")
            _body.Append($"<w:rFonts w:ascii=""{_paragraphStyle.FontName}"" w:eastAsia=""{_paragraphStyle.FontNameEastAsia}"" w:hAnsi=""{_paragraphStyle.FontName}""/>")
            _body.Append($"<w:sz w:val=""{CInt(_paragraphStyle.Size * 2)}""/>")
            _body.Append("</w:rPr>")
            _body.Append($"<w:t xml:space=""preserve"">{XEsc(item)}</w:t></w:r></w:p>")
        Next
        Return Me
    End Function

    ''' <summary>写入任务列表。</summary>
    Public Function TaskList(items As String(), checked As Boolean()) As WordDocument
        For i As Integer = 0 To items.Length - 1
            Dim isChecked As Boolean = (checked IsNot Nothing AndAlso i < checked.Length AndAlso checked(i))
            Dim sym As String = If(isChecked, "☒", "☐")
            _body.Append("<w:p><w:pPr><w:spacing w:after=""60""/></w:pPr>")
            _body.Append("<w:r><w:rPr><w:rFonts w:ascii=""Segoe UI Symbol"" w:hAnsi=""Segoe UI Symbol""/>")
            _body.Append($"<w:sz w:val=""{CInt(_paragraphStyle.Size * 2)}""/></w:rPr>")
            _body.Append($"<w:t xml:space=""preserve"">{sym} </w:t></w:r>")
            _body.Append("<w:r><w:rPr>")
            _body.Append($"<w:rFonts w:ascii=""{_paragraphStyle.FontName}"" w:eastAsia=""{_paragraphStyle.FontNameEastAsia}"" w:hAnsi=""{_paragraphStyle.FontName}""/>")
            _body.Append($"<w:sz w:val=""{CInt(_paragraphStyle.Size * 2)}""/></w:rPr>")
            _body.Append($"<w:t xml:space=""preserve"">{XEsc(items(i))}</w:t></w:r></w:p>")
        Next
        Return Me
    End Function

    ''' <summary>写入定义列表。</summary>
    Public Function DefinitionList(terms As String(), definitions As String()) As WordDocument
        Dim n As Integer = std.Min(If(terms?.Length, 0), If(definitions?.Length, 0))
        For i As Integer = 0 To n - 1
            ' 术语 (粗体)
            _body.Append("<w:p><w:pPr><w:spacing w:before=""60"" w:after=""20""/></w:pPr>")
            _body.Append("<w:r><w:rPr>")
            _body.Append($"<w:rFonts w:ascii=""{_paragraphStyle.FontName}"" w:eastAsia=""{_paragraphStyle.FontNameEastAsia}"" w:hAnsi=""{_paragraphStyle.FontName}""/>")
            _body.Append("<w:b/>")
            _body.Append($"<w:sz w:val=""{CInt(_paragraphStyle.Size * 2)}""/></w:rPr>")
            _body.Append($"<w:t xml:space=""preserve"">{XEsc(terms(i))}</w:t></w:r></w:p>")

            ' 定义 (缩进)
            _body.Append("<w:p><w:pPr><w:spacing w:after=""60""/><w:ind w:left=""480""/></w:pPr>")
            _body.Append("<w:r><w:rPr>")
            _body.Append($"<w:rFonts w:ascii=""{_paragraphStyle.FontName}"" w:eastAsia=""{_paragraphStyle.FontNameEastAsia}"" w:hAnsi=""{_paragraphStyle.FontName}""/>")
            _body.Append($"<w:sz w:val=""{CInt(_paragraphStyle.Size * 2)}""/></w:rPr>")
            _body.Append($"<w:t xml:space=""preserve"">{XEsc(definitions(i))}</w:t></w:r></w:p>")
        Next
        Return Me
    End Function

    ''' <summary>写入水平分割线。</summary>
    Public Function Hr() As WordDocument
        _body.Append("<w:p><w:pPr><w:pBdr>")
        _body.Append($"<w:bottom w:val=""single"" w:sz=""{_hrSize}"" w:space=""1"" w:color=""{If(_hrColor, "BFBFBF")}""/>")
        _body.Append("</w:pBdr></w:pPr></w:p>")
        Return Me
    End Function

    ''' <summary>插入分页符。</summary>
    Public Function PageBreak() As WordDocument
        _body.Append("<w:p><w:r><w:br w:type=""page""/></w:r></w:p>")
        Return Me
    End Function

    ''' <summary>
    ''' 写入数学公式（OMML 原生公式对象，可在 Word 中直接编辑）。
    ''' 内容为 Content MathML 字符串，经 xml-netcore5 的 MathML 解析器
    ''' （LambdaExpression.FromMathML）解析为表达式树后序列化为 m:oMath。
    ''' 
    ''' 段落采用制表位排版：公式置于居中制表位、编号置于右对齐制表位——
    ''' 符合学位论文规范"公式另行起，编号置于括号内、右端对齐"的要求。
    ''' </summary>
    ''' <param name="mathml">Content MathML 字符串，如：
    ''' &lt;math&gt;&lt;apply&gt;&lt;eq/&gt;&lt;ci&gt;W_1&lt;/ci&gt;...&lt;/apply&gt;&lt;/math&gt;。
    ''' 符号文本支持上下标约定："U_11" 渲染为下标 U₁₁、"x^2" 渲染为上标 x²。</param>
    ''' <param name="equationNo">公式编号（如 "(2-1)"）；空字符串表示不显示编号。</param>
    Public Function Formula(mathml As String, Optional equationNo As String = "") As WordDocument
        If String.IsNullOrEmpty(mathml) Then Return Me

        ' MathML -> 表达式树 -> OMML（字号继承正文样式）；包裹 inline 公式元素 m:oMath
        Dim lambda As LambdaExpression = LambdaExpression.FromMathML(mathml)
        Dim omath As String = "<m:oMath>" & OmmlBuilder.ToOmml(lambda, _paragraphStyle.Size) & "</m:oMath>"

        ' 制表位位置：居中 = 内容宽度中点；右对齐 = 内容宽度右缘
        Dim contentWidth As Integer = _pageWidth - _marginLeft - _marginRight
        Dim centerPos As Integer = contentWidth \ 2

        _body.Append("<w:p><w:pPr>")
        ' pPr 子元素顺序遵循 CT_PPrBase 序列：tabs -> spacing -> ind -> jc
        _body.Append("<w:tabs>")
        _body.Append($"<w:tab w:val=""center"" w:pos=""{centerPos}""/>")
        _body.Append($"<w:tab w:val=""right"" w:pos=""{contentWidth}""/>")
        _body.Append("</w:tabs>")
        _body.Append($"<w:spacing w:before=""{PtToTwip(_paragraphStyle.SpaceBefore)}"" w:after=""{PtToTwip(_paragraphStyle.SpaceAfter)}"" w:line=""{CInt(_paragraphStyle.LineSpacing * 240)}"" w:lineRule=""auto""/>")
        _body.Append("</w:pPr>")

        ' 跳至居中制表位 -> 公式对象
        _body.Append("<w:r><w:tab/></w:r>")
        _body.Append(omath)

        ' 跳至右对齐制表位 -> 公式编号
        If Not String.IsNullOrEmpty(equationNo) Then
            _body.Append("<w:r><w:tab/></w:r>")
            _body.Append("<w:r><w:rPr>")
            _body.Append($"<w:rFonts w:ascii=""{_paragraphStyle.FontName}"" w:eastAsia=""{_paragraphStyle.FontNameEastAsia}"" w:hAnsi=""{_paragraphStyle.FontName}""/>")
            _body.Append($"<w:sz w:val=""{CInt(_paragraphStyle.Size * 2)}""/><w:szCs w:val=""{CInt(_paragraphStyle.Size * 2)}""/>")
            _body.Append("</w:rPr>")
            _body.Append($"<w:t xml:space=""preserve"">{XEsc(equationNo)}</w:t></w:r>")
        End If

        _body.Append("</w:p>")
        Return Me
    End Function

    ' ========================================================================
    ' 页眉页脚与多节 (sectPr)
    '
    ' 文档由一个或多个节组成：
    '   - 调用 EndSection() 结束当前节（写入段落级 sectPr，后续内容从新一页开始）；
    '   - 文档末尾未显式结束的节由 body 级 sectPr 描述（见 DocxPackager）；
    '   - 每节可独立设置奇数页/偶数页页眉与页脚页码格式；
    '   - 奇偶页页眉需 settings.xml 的 <w:evenAndOddHeaders/> 支持（自动写入）。
    ' ========================================================================

    ''' <summary>
    ''' 设置当前节的奇数页页眉（五号宋体居中）。
    ''' 学位论文规范：奇数页页眉为章序及章题，因此每章应独立成节并分别设置。
    ''' 相同文字的页眉自动共享同一个部件。
    ''' </summary>
    Public Function HeaderOdd(text As String) As WordDocument
        If String.IsNullOrEmpty(text) Then Return Me
        _curSection.HeaderOddRelId = AddHeaderFooterPart("header", text)
        _useEvenOddHeaders = True
        Return Me
    End Function

    ''' <summary>
    ''' 设置当前节的偶数页页眉（五号宋体居中）。
    ''' 学位论文规范：偶数页页眉为"江南大学硕士学位论文"/"江南大学博士学位论文"。
    ''' </summary>
    Public Function HeaderEven(text As String) As WordDocument
        If String.IsNullOrEmpty(text) Then Return Me
        _curSection.HeaderEvenRelId = AddHeaderFooterPart("header", text)
        _useEvenOddHeaders = True
        Return Me
    End Function

    ''' <summary>
    ''' 设置当前节页脚：居中连续页码（五号字）。
    ''' 学位论文规范：前置部分（摘要、目录、清单等）用大写罗马数字页码；
    ''' 正文从 1 开始用连续的阿拉伯数字页码。
    ''' </summary>
    ''' <param name="roman">True=大写罗马数字（前置部分）；False=阿拉伯数字（正文）。</param>
    ''' <param name="restartAtOne">True=本节页码从 1 重新开始（正文第一节）；False=续前节。</param>
    Public Function FooterPageNumbers(roman As Boolean, Optional restartAtOne As Boolean = False) As WordDocument
        If _curSection.FooterRelId = "" Then
            _curSection.FooterRelId = AddHeaderFooterPart("footer", "")
        End If
        _curSection.PageNumFmt = If(roman, "upperRoman", "decimal")
        If restartAtOne Then _curSection.PageNumStart = 1
        Return Me
    End Function

    ''' <summary>
    ''' 结束当前节：在文档流中写入节属性（节分隔符，类型为 nextPage），
    ''' 其后的内容将从新的一页开始并应用新的页眉页脚设置。
    ''' 注意：节属性描述的是"本节"，因此 HeaderOdd/HeaderEven/FooterPageNumbers
    ''' 必须在写入本节内容之前调用。
    ''' </summary>
    Public Function EndSection() As WordDocument
        _sections.Add(_curSection)
        _body.Append("<w:p><w:pPr>")
        _body.Append(BuildSectionPr(_curSection))
        _body.Append("</w:pPr></w:p>")
        _curSection = New SectionDef()
        Return Me
    End Function

    ''' <summary>创建页眉/页脚部件（相同内容自动复用），返回其关系 ID。</summary>
    Private Function AddHeaderFooterPart(kind As String, text As String) As String
        Dim cacheKey As String = kind & "|" & text
        If _hfPartCache.ContainsKey(cacheKey) Then Return _hfPartCache(cacheKey)

        Dim relId As String = NextRelId()
        Dim sb As New StringBuilder()
        Dim rootTag As String = If(kind = "header", "w:hdr", "w:ftr")
        sb.Append("<?xml version=""1.0"" encoding=""UTF-8"" standalone=""yes""?>")
        sb.Append($"<{rootTag} xmlns:w=""{NS_W}"" xmlns:r=""{NS_R}"">")
        ' 页眉/页脚文字：五号(10.5pt)宋体、居中（规范：页眉五号宋体居中、页码五号字居中）
        Dim rpr As String =
            "<w:rPr><w:rFonts w:ascii=""Times New Roman"" w:eastAsia=""宋体"" w:hAnsi=""Times New Roman""/>" &
            "<w:sz w:val=""21""/><w:szCs w:val=""21""/></w:rPr>"
        sb.Append("<w:p><w:pPr>")
        sb.Append("<w:spacing w:before=""0"" w:after=""0"" w:line=""240"" w:lineRule=""auto""/>")
        sb.Append("<w:jc w:val=""center""/>")
        sb.Append("</w:pPr>")
        If kind = "header" Then
            sb.Append($"<w:r>{rpr}<w:t xml:space=""preserve"">{XEsc(text)}</w:t></w:r>")
        Else
            ' 页码域：居中 PAGE 字段，显示格式由所在节的 pgNumType（罗马/阿拉伯）决定
            sb.Append($"<w:r>{rpr}<w:fldChar w:fldCharType=""begin""/></w:r>")
            sb.Append($"<w:r>{rpr}<w:instrText xml:space=""preserve""> PAGE </w:instrText></w:r>")
            sb.Append($"<w:r>{rpr}<w:fldChar w:fldCharType=""separate""/></w:r>")
            sb.Append($"<w:r>{rpr}<w:t>1</w:t></w:r>")
            sb.Append($"<w:r>{rpr}<w:fldChar w:fldCharType=""end""/></w:r>")
        End If
        sb.Append("</w:p>")
        sb.Append($"</{rootTag}>")

        _headerFooterParts.Add(New HeaderFooterPart With {.RelId = relId, .Kind = kind, .Xml = sb.ToString()})
        _hfPartCache(cacheKey) = relId
        Return relId
    End Function

    ''' <summary>构建节属性 XML（sectPr 内部内容）。子元素顺序遵循 CT_SectPr 序列。</summary>
    Private Function BuildSectionPr(sect As SectionDef) As String
        Dim sb As New StringBuilder()
        sb.Append("<w:sectPr>")
        If sect.HeaderOddRelId <> "" Then sb.Append($"<w:headerReference w:type=""default"" r:id=""{sect.HeaderOddRelId}""/>")
        If sect.HeaderEvenRelId <> "" Then sb.Append($"<w:headerReference w:type=""even"" r:id=""{sect.HeaderEvenRelId}""/>")
        If sect.FooterRelId <> "" Then
            ' 奇偶页页眉模式下，页码需同时引用奇数页（default）与偶数页（even）页脚，
            ' 否则偶数页将无页码；两者指向同一个 PAGE 域页脚部件
            sb.Append($"<w:footerReference w:type=""default"" r:id=""{sect.FooterRelId}""/>")
            If _useEvenOddHeaders Then sb.Append($"<w:footerReference w:type=""even"" r:id=""{sect.FooterRelId}""/>")
        End If
        sb.Append($"<w:pgSz w:w=""{_pageWidth}"" w:h=""{_pageHeight}""/>")
        sb.Append($"<w:pgMar w:top=""{_marginTop}"" w:right=""{_marginRight}"" w:bottom=""{_marginBottom}"" w:left=""{_marginLeft}"" w:header=""720"" w:footer=""720"" w:gutter=""0""/>")
        If sect.PageNumFmt <> "" Then
            If sect.PageNumStart > 0 Then
                sb.Append($"<w:pgNumType w:fmt=""{sect.PageNumFmt}"" w:start=""{sect.PageNumStart}""/>")
            Else
                sb.Append($"<w:pgNumType w:fmt=""{sect.PageNumFmt}""/>")
            End If
        End If
        sb.Append("</w:sectPr>")
        Return sb.ToString()
    End Function

    ''' <summary>分配下一个关系 ID（图片与页眉页脚部件共用同一序列，rId1=styles、rId2=settings）。</summary>
    Private Function NextRelId() As String
        _imageRelIdCounter += 1
        Return "rId" & _imageRelIdCounter.ToString()
    End Function

    ''' <summary>插入目录 (TOC)。Word 打开时会自动更新目录。标题样式由 styles.xml 的 TOCHeading 样式决定（跟随主题章标题样式）。</summary>
    Public Function Toc(Optional maxLevel As Integer = 3) As WordDocument
        _body.Append("<w:p><w:pPr><w:pStyle w:val=""TOCHeading""/></w:pPr>")
        _body.Append("<w:r><w:t>目  录</w:t></w:r></w:p>")

        _body.Append("<w:p><w:r><w:fldChar w:fldCharType=""begin""/></w:r>")
        _body.Append("<w:r><w:instrText xml:space=""preserve""> TOC \o ""1-")
        _body.Append(maxLevel.ToString())
        _body.Append(""" \h \z \u </w:instrText></w:r>")
        _body.Append("<w:r><w:fldChar w:fldCharType=""separate""/></w:r>")
        _body.Append("<w:r><w:rPr><w:i/><w:color w:val=""808080""/></w:rPr>")
        _body.Append("<w:t>右键此处选择「更新域」以生成目录</w:t></w:r>")
        _body.Append("<w:r><w:fldChar w:fldCharType=""end""/></w:r></w:p>")
        Return Me
    End Function

    ''' <summary>写入表格（二维数组形式）。</summary>
    Public Function Table(headers As String(), data As String(,)) As WordDocument
        Return Table(headers, data, Nothing)
    End Function

    ''' <summary>写入表格（二维数组形式，支持对齐方式）。</summary>
    Public Function Table(headers As String(), data As String(,), alignments As String()) As WordDocument
        Dim rows As New List(Of String())
        For i As Integer = 0 To data.GetLength(0) - 1
            Dim row(data.GetLength(1) - 1) As String
            For j As Integer = 0 To data.GetLength(1) - 1
                row(j) = data(i, j)
            Next
            rows.Add(row)
        Next
        Return Table(headers, rows.ToArray(), alignments)
    End Function

    ''' <summary>写入表格（交错数组形式，支持对齐方式）。</summary>
    Public Function Table(headers As String(), rows As String()(),
                          Optional alignments As String() = Nothing) As WordDocument
        Dim nCols As Integer = If(headers?.Length, 0)
        If nCols = 0 AndAlso rows?.Length > 0 Then
            nCols = If(rows(0)?.Length, 0)
        End If
        If nCols = 0 Then Return Me

        ' 三线表模式：转调自适应表格实现（学术规范：仅顶线、表头下分隔线、底线，表格整体居中）
        If _threeLineTable Then
            Return WriteAutoFitTable("window", headers, rows, alignments, center:=True, threeLine:=True)
        End If

        ' 计算列宽 (平均分配页面内容宽度)
        Dim contentWidth As Integer = _pageWidth - _marginLeft - _marginRight
        Dim colWidth As Integer = contentWidth \ nCols
        Dim ts As TableStyle = _tableStyle
        Dim txtStyle As WordStyle = If(_tableTextStyle, _paragraphStyle)

        _body.Append("<w:tbl><w:tblPr>")
        _body.Append($"<w:tblW w:w=""{contentWidth}"" w:type=""dxa""/>")
        _body.Append("<w:tblBorders>")
        _body.Append($"<w:top w:val=""single"" w:sz=""{ts.BorderSize}"" w:color=""{ts.BorderColor}""/>")
        _body.Append($"<w:left w:val=""single"" w:sz=""{ts.BorderSize}"" w:color=""{ts.BorderColor}""/>")
        _body.Append($"<w:bottom w:val=""single"" w:sz=""{ts.BorderSize}"" w:color=""{ts.BorderColor}""/>")
        _body.Append($"<w:right w:val=""single"" w:sz=""{ts.BorderSize}"" w:color=""{ts.BorderColor}""/>")
        _body.Append($"<w:insideH w:val=""single"" w:sz=""{ts.BorderSize}"" w:color=""{ts.BorderColor}""/>")
        _body.Append($"<w:insideV w:val=""single"" w:sz=""{ts.BorderSize}"" w:color=""{ts.BorderColor}""/>")
        _body.Append("</w:tblBorders>")
        Call AppendCellMargins(ts)
        _body.Append("</w:tblPr>")

        ' 列定义
        _body.Append("<w:tblGrid>")
        For c As Integer = 0 To nCols - 1
            _body.Append($"<w:gridCol w:w=""{colWidth}""/>")
        Next
        _body.Append("</w:tblGrid>")

        ' 表头行
        If headers IsNot Nothing AndAlso headers.Length > 0 Then
            Dim headerStyle As New WordStyle With {
                .FontName = txtStyle.FontName,
                .FontNameEastAsia = txtStyle.FontNameEastAsia,
                .Size = txtStyle.Size,
                .Bold = ts.HeaderBold,
                .ForeColor = ts.HeaderForeColor
            }

            _body.Append("<w:tr><w:trPr><w:tblHeader/></w:trPr>")
            For c As Integer = 0 To nCols - 1
                _body.Append("<w:tc><w:tcPr>")
                _body.Append($"<w:tcW w:w=""{colWidth}"" w:type=""dxa""/>")
                _body.Append($"<w:shd w:val=""clear"" w:color=""auto"" w:fill=""{ts.HeaderBackColor}""/>")
                Dim align As String = GetAlign(alignments, c)
                _body.Append($"<w:vAlign w:val=""center""/></w:tcPr>")
                _body.Append("<w:p><w:pPr>")
                If align <> "left" Then _body.Append($"<w:jc w:val=""{align}""/>")
                _body.Append("</w:pPr>")
                Call AppendInlineRuns(If(c < headers.Length, headers(c), ""), headerStyle)
                _body.Append("</w:p></w:tc>")
            Next
            _body.Append("</w:tr>")
        End If

        ' 数据行
        For rIdx As Integer = 0 To rows.Length - 1
            Dim row As String() = rows(rIdx)
            _body.Append("<w:tr>")
            ' 交替行背景
            Dim rowBg As String = If(rIdx Mod 2 = 1 AndAlso ts.AltRowBackColor <> "", ts.AltRowBackColor, "")
            For c As Integer = 0 To nCols - 1
                _body.Append("<w:tc><w:tcPr>")
                _body.Append($"<w:tcW w:w=""{colWidth}"" w:type=""dxa""/>")
                If rowBg <> "" Then _body.Append($"<w:shd w:val=""clear"" w:color=""auto"" w:fill=""{rowBg}""/>")
                _body.Append("<w:vAlign w:val=""center""/></w:tcPr>")
                _body.Append("<w:p><w:pPr>")
                Dim align As String = GetAlign(alignments, c)
                If align <> "left" Then _body.Append($"<w:jc w:val=""{align}""/>")
                _body.Append("</w:pPr>")
                Call AppendInlineRuns(If(c < If(row?.Length, 0), row(c), ""), txtStyle, noLinks:=True)
                _body.Append("</w:p></w:tc>")
            Next
            _body.Append("</w:tr>")
        Next

        _body.Append("</w:tbl>")
        ' 表格后需要一个空段落
        _body.Append("<w:p/>")
        Return Me
    End Function

    ' ========================================================================
    ' 自适应表格 (AutoFit)
    ' ========================================================================

    ''' <summary>写入表格，按窗口宽度自适应（auto fit to window，占满页面 100% 宽）。</summary>
    Public Function TableAutoFitWindow(headers As String(), rows As String()(),
                                       Optional alignments As String() = Nothing,
                                       Optional center As Boolean = False,
                                       Optional threeLine As Boolean = False) As WordDocument
        Return WriteAutoFitTable("window", headers, rows, alignments, center, threeLine)
    End Function

    ''' <summary>写入表格，按内容宽度自适应（auto fit to contents，按内容收缩宽度）。</summary>
    Public Function TableAutoFitContents(headers As String(), rows As String()(),
                                         Optional alignments As String() = Nothing,
                                         Optional center As Boolean = False,
                                         Optional threeLine As Boolean = False) As WordDocument
        Return WriteAutoFitTable("contents", headers, rows, alignments, center, threeLine)
    End Function

    ''' <summary>写入表格，按窗口宽度自适应（auto fit to window，占满页面 100% 宽）。</summary>
    Public Function TableAutoFitWindow(headers As String(,), rows As String(,),
                                       Optional alignments As String() = Nothing,
                                       Optional center As Boolean = False,
                                       Optional threeLine As Boolean = False) As WordDocument
        Return WriteAutoFitTable("window", ToJagged1D(headers), ToJagged2D(rows), alignments, center, threeLine)
    End Function

    ''' <summary>写入表格，按内容宽度自适应（auto fit to contents，按内容收缩宽度）。</summary>
    Public Function TableAutoFitContents(headers As String(,), rows As String(,),
                                         Optional alignments As String() = Nothing,
                                         Optional center As Boolean = False,
                                         Optional threeLine As Boolean = False) As WordDocument
        Return WriteAutoFitTable("contents", ToJagged1D(headers), ToJagged2D(rows), alignments, center, threeLine)
    End Function

    ''' <summary>
    ''' 自适应表格核心实现。
    ''' mode:
    '''   - "window"   : 表格占满页面宽度（100% pct）+ 自动布局，由 Word 按窗口折列宽。
    '''   - "contents" : 表格按内容自适应宽度（w:tblW type=auto）+ 自动布局。
    ''' center: True 时整个表格在页面中水平居中。
    ''' 其余表头/边框/隔行底纹/字体逻辑与 <see cref="Table"/> 完全一致，统一读取 _tableStyle 与 _paragraphStyle。
    ''' </summary>
    Private Function WriteAutoFitTable(mode As String,
                                       headers As String(),
                                       rows As String()(),
                                       Optional alignments As String() = Nothing,
                                       Optional center As Boolean = False,
                                       Optional threeLine As Boolean = False) As WordDocument
        Dim nCols As Integer = If(headers?.Length, 0)
        If nCols = 0 AndAlso rows?.Length > 0 Then
            nCols = If(rows(0)?.Length, 0)
        End If
        If nCols = 0 Then Return Me

        Dim ts As TableStyle = _tableStyle
        Dim txtStyle As WordStyle = If(_tableTextStyle, _paragraphStyle)

        _body.Append("<w:tbl><w:tblPr>")
        ' 注意：tblPr 子元素必须遵循 CT_TblPrBase 序列：tblW -> jc -> tblBorders -> tblLayout，否则 Word 拒绝打开
        ' 宽度策略
        If mode = "window" Then
            _body.Append("<w:tblW w:w=""5000"" w:type=""pct""/>")   ' 100% 页面宽度
        Else
            _body.Append("<w:tblW w:type=""auto""/>")              ' 按内容自适应
        End If
        If center Then _body.Append("<w:jc w:val=""center""/>")    ' 表格整体水平居中
        _body.Append("<w:tblBorders>")
        If threeLine Then
            ' 三线表：仅保留顶线、底线（粗，1.5pt）与表头下分隔线（由表头单元格 tcBorders 提供，0.75pt），
            ' 去除全部竖线及数据行之间的横线
            _body.Append($"<w:top w:val=""single"" w:sz=""{ts.ThreeLineOuterSize}"" w:space=""0"" w:color=""{ts.BorderColor}""/>")
            _body.Append("<w:left w:val=""none"" w:sz=""0"" w:space=""0"" w:color=""auto""/>")
            _body.Append($"<w:bottom w:val=""single"" w:sz=""{ts.ThreeLineOuterSize}"" w:space=""0"" w:color=""{ts.BorderColor}""/>")
            _body.Append("<w:right w:val=""none"" w:sz=""0"" w:space=""0"" w:color=""auto""/>")
            _body.Append("<w:insideH w:val=""none"" w:sz=""0"" w:space=""0"" w:color=""auto""/>")
            _body.Append("<w:insideV w:val=""none"" w:sz=""0"" w:space=""0"" w:color=""auto""/>")
        Else
            _body.Append($"<w:top w:val=""single"" w:sz=""{ts.BorderSize}"" w:color=""{ts.BorderColor}""/>")
            _body.Append($"<w:left w:val=""single"" w:sz=""{ts.BorderSize}"" w:color=""{ts.BorderColor}""/>")
            _body.Append($"<w:bottom w:val=""single"" w:sz=""{ts.BorderSize}"" w:color=""{ts.BorderColor}""/>")
            _body.Append($"<w:right w:val=""single"" w:sz=""{ts.BorderSize}"" w:color=""{ts.BorderColor}""/>")
            _body.Append($"<w:insideH w:val=""single"" w:sz=""{ts.BorderSize}"" w:color=""{ts.BorderColor}""/>")
            _body.Append($"<w:insideV w:val=""single"" w:sz=""{ts.BorderSize}"" w:color=""{ts.BorderColor}""/>")
        End If
        _body.Append("</w:tblBorders>")
        _body.Append("<w:tblLayout w:type=""autofit""/>")
        Call AppendCellMargins(ts)
        _body.Append("</w:tblPr>")

        ' 列定义：autofit 模式下 Word 会按 tblLayout 自动调整最终列宽，
        ' 但 gridCol 必须给出非零的初始宽度提示——零宽度列会导致 Word 以草稿视图
        ' 打开文档且无法正常分页（表现为全部内容挤在"一页"中、看不到页面布局）
        Dim gridContentWidth As Integer = _pageWidth - _marginLeft - _marginRight
        Dim gridColWidth As Integer = std.Max(1, gridContentWidth \ nCols)
        _body.Append("<w:tblGrid>")
        For c As Integer = 0 To nCols - 1
            _body.Append($"<w:gridCol w:w=""{gridColWidth}""/>")
        Next
        _body.Append("</w:tblGrid>")

        ' 表头行
        If headers IsNot Nothing AndAlso headers.Length > 0 Then
            ' 注意：CT_TrPr 中不存在 trBorders 元素（非法元素会导致 Word 拒绝打开文档），
            ' 三线表的表头分隔线必须通过每个表头单元格 tcPr 内的 tcBorders（bottom）实现
            _body.Append("<w:tr><w:trPr><w:tblHeader/></w:trPr>")
            For c As Integer = 0 To nCols - 1
                _body.Append("<w:tc><w:tcPr>")
                _body.Append("<w:tcW w:w=""0"" w:type=""auto""/>")
                If threeLine Then
                    ' 三线表：表头下方加一条分隔线（0.75pt），tcBorders 须位于 tcW 之后、shd/vAlign 之前
                    _body.Append("<w:tcBorders>")
                    _body.Append($"<w:bottom w:val=""single"" w:sz=""{ts.ThreeLineInnerSize}"" w:space=""0"" w:color=""{ts.BorderColor}""/>")
                    _body.Append("</w:tcBorders>")
                End If
                If Not threeLine Then _body.Append($"<w:shd w:val=""clear"" w:color=""auto"" w:fill=""{ts.HeaderBackColor}""/>")
                _body.Append("<w:vAlign w:val=""center""/></w:tcPr>")
                _body.Append("<w:p><w:pPr>")
                Dim align As String = GetAlign(alignments, c)
                If align <> "left" Then _body.Append($"<w:jc w:val=""{align}""/>")
                _body.Append("</w:pPr><w:r><w:rPr>")
                _body.Append($"<w:rFonts w:ascii=""{txtStyle.FontName}"" w:eastAsia=""{txtStyle.FontNameEastAsia}"" w:hAnsi=""{txtStyle.FontName}""/>")
                If ts.HeaderBold Then _body.Append("<w:b/>")
                ' 三线表无表头底色，故表头文字改用深色，避免沿用白色前景导致在白底上不可见
                Dim headerFore As String = If(threeLine, txtStyle.ForeColor, ts.HeaderForeColor)
                _body.Append($"<w:color w:val=""{headerFore}""/>")
                _body.Append($"<w:sz w:val=""{CInt(txtStyle.Size * 2)}""/></w:rPr>")
                _body.Append($"<w:t xml:space=""preserve"">{XEsc(If(c < headers.Length, headers(c), ""))}</w:t></w:r></w:p></w:tc>")
            Next
            _body.Append("</w:tr>")
        End If

        ' 数据行
        For rIdx As Integer = 0 To rows.Length - 1
            Dim row As String() = rows(rIdx)
            _body.Append("<w:tr>")
            Dim rowBg As String = If(threeLine, "", If(rIdx Mod 2 = 1 AndAlso ts.AltRowBackColor <> "", ts.AltRowBackColor, ""))
            For c As Integer = 0 To nCols - 1
                _body.Append("<w:tc><w:tcPr>")
                _body.Append("<w:tcW w:w=""0"" w:type=""auto""/>")
                If rowBg <> "" Then _body.Append($"<w:shd w:val=""clear"" w:color=""auto"" w:fill=""{rowBg}""/>")
                _body.Append("<w:vAlign w:val=""center""/></w:tcPr>")
                _body.Append("<w:p><w:pPr>")
                Dim align As String = GetAlign(alignments, c)
                If align <> "left" Then _body.Append($"<w:jc w:val=""{align}""/>")
                _body.Append("</w:pPr>")
                Call AppendInlineRuns(If(c < If(row?.Length, 0), row(c), ""), txtStyle, noLinks:=True)
                _body.Append("</w:p></w:tc>")
            Next
            _body.Append("</w:tr>")
        Next

        _body.Append("</w:tbl>")
        _body.Append("<w:p/>")
        Return Me
    End Function

    ''' <summary>将二维数组转换为一维数组（仅取第一行，用于表头）。</summary>
    Private Shared Function ToJagged1D(matrix As String(,)) As String()
        If matrix Is Nothing Then Return Nothing
        Dim cols As Integer = matrix.GetLength(1)
        Dim out(cols - 1) As String
        For c As Integer = 0 To cols - 1
            out(c) = matrix(0, c)
        Next
        Return out
    End Function

    ''' <summary>将二维数组转换为交错数组。</summary>
    Private Shared Function ToJagged2D(matrix As String(,)) As String()()
        If matrix Is Nothing Then Return Nothing
        Dim rows As Integer = matrix.GetLength(0)
        Dim cols As Integer = matrix.GetLength(1)
        Dim out(rows - 1)() As String
        For r As Integer = 0 To rows - 1
            Dim row(cols - 1) As String
            For c As Integer = 0 To cols - 1
                row(c) = matrix(r, c)
            Next
            out(r) = row
        Next
        Return out
    End Function

    ''' <summary>插入图片。</summary>
    ''' <param name="file">图片文件路径。</param>
    ''' <param name="width">指定宽度（磅），0 表示自动。</param>
    ''' <param name="height">指定高度（磅），0 表示自动。</param>
    ''' <param name="caption">图片说明文字。</param>
    Public Function Image(file As String,
                          Optional width As Double = 0,
                          Optional height As Double = 0,
                          Optional caption As String = "") As WordDocument
        If Not file.FileExists Then
            Console.Error.WriteLine($"[警告] 图片文件不存在: {file}")
            Return Me
        End If

        Dim ext As String = Path.GetExtension(file).TrimStart("."c).ToLower()
        Dim imgBytes As Byte() = file.ReadBinary
        Dim dims As Size = ImageHelper.ReadImageDimensions(file)

        Dim widthEmu As Integer
        Dim heightEmu As Integer

        Call ResolveImageExtent(dims, width, height, widthEmu, heightEmu)

        ' 注册图片关系
        _imageRelIdCounter += 1
        Dim relId As String = "rId" & _imageRelIdCounter.ToString()
        _imageIdCounter += 1
        Dim imgId As Integer = _imageIdCounter

        _images.Add(New ImageEntry With {
            .RelId = relId,
            .Extension = ext,
            .Data = imgBytes,
            .WidthEmu = widthEmu,
            .HeightEmu = heightEmu
        })

        ' 图片 XML
        _body.Append("<w:p><w:pPr>")
        If _imageAlignment <> "left" Then _body.Append($"<w:jc w:val=""{JcVal(_imageAlignment)}""/>")
        _body.Append("</w:pPr><w:r><w:drawing>")
        _body.Append("<wp:inline distT=""0"" distB=""0"" distL=""0"" distR=""0"">")
        _body.Append($"<wp:extent cx=""{widthEmu}"" cy=""{heightEmu}""/>")
        _body.Append("<wp:effectExtent l=""0"" t=""0"" r=""0"" b=""0""/>")
        _body.Append($"<wp:docPr id=""{imgId}"" name=""Picture {imgId}""/>")
        _body.Append("<wp:cNvGraphicFramePr/>")
        _body.Append("<a:graphic><a:graphicData uri=""http://schemas.openxmlformats.org/drawingml/2006/picture"">")
        _body.Append($"<pic:pic><pic:nvPicPr><pic:cNvPr id=""{imgId}"" name=""Picture {imgId}""/><pic:cNvPicPr/></pic:nvPicPr><pic:blipFill><a:blip r:embed=""")
        _body.Append(relId & """/>")
        _body.Append("<a:stretch><a:fillRect/></a:stretch></pic:blipFill>")
        _body.Append("<pic:spPr><a:xfrm><a:off x=""0"" y=""0""/>")
        _body.Append($"<a:ext cx=""{widthEmu}"" cy=""{heightEmu}""/></a:xfrm>")
        _body.Append("<a:prstGeom prst=""rect""><a:avLst/></a:prstGeom></pic:spPr></pic:pic>")
        _body.Append("</a:graphicData></a:graphic></wp:inline></w:drawing></w:r></w:p>")

        ' 图注（题注样式已设置时按样式渲染，否则使用内置默认样式）
        If caption <> "" Then
            Dim cs As WordStyle = _captionStyle
            If cs IsNot Nothing Then
                _body.Append("<w:p><w:pPr>")
                _body.Append($"<w:spacing w:before=""{PtToTwip(cs.SpaceBefore)}"" w:after=""{PtToTwip(cs.SpaceAfter)}"" w:line=""{CInt(cs.LineSpacing * 240)}"" w:lineRule=""auto""/>")
                If cs.Alignment <> "left" Then _body.Append($"<w:jc w:val=""{JcVal(cs.Alignment)}""/>")
                _body.Append("</w:pPr><w:r><w:rPr>")
                _body.Append($"<w:rFonts w:ascii=""{cs.FontName}"" w:eastAsia=""{cs.FontNameEastAsia}"" w:hAnsi=""{cs.FontName}""/>")
                If cs.Bold Then _body.Append("<w:b/>")
                If cs.Italic Then _body.Append("<w:i/>")
                _body.Append($"<w:color w:val=""{cs.ForeColor}""/>")
                _body.Append($"<w:sz w:val=""{CInt(cs.Size * 2)}""/><w:szCs w:val=""{CInt(cs.Size * 2)}""/>")
                _body.Append("</w:rPr>")
                _body.Append($"<w:t xml:space=""preserve"">{XEsc(caption)}</w:t></w:r></w:p>")
            Else
                _body.Append("<w:p><w:pPr><w:jc w:val=""center""/>")
                _body.Append("<w:spacing w:after=""120""/></w:pPr>")
                _body.Append("<w:r><w:rPr><w:rFonts w:eastAsia=""Microsoft YaHei""/>")
                _body.Append("<w:i/><w:color w:val=""808080""/><w:sz w:val=""18""/></w:rPr>")
                _body.Append($"<w:t xml:space=""preserve"">{XEsc(caption)}</w:t></w:r></w:p>")
            End If
        End If

        Return Me
    End Function

    ' 单位换算常量: 1 px @96DPI = 9525 EMU, 1 pt = 12700 EMU, 1 twip = 635 EMU
    Private Const EmuPerPixel As Double = 9525.0
    Private Const EmuPerPoint As Double = 12700.0
    Private Const EmuPerTwip As Double = 635.0

    ''' <summary>
    ''' 依据图片原生尺寸与调用方指定的宽/高（磅），解算最终写入 OOXML 的 EMU 尺寸。
    ''' 保证：未同时指定宽高时严格保持原生宽高比；结果始终落在可打印区域内。
    ''' </summary>
    ''' <param name="dims">图片原生像素尺寸；<see cref="Size.Empty"/> 表示尺寸未知。</param>
    ''' <param name="width">调用方指定宽度（磅），0 表示自动。</param>
    ''' <param name="height">调用方指定高度（磅），0 表示自动。</param>
    ''' <param name="widthEmu">输出：最终宽度（EMU）。</param>
    ''' <param name="heightEmu">输出：最终高度（EMU）。</param>
    Private Sub ResolveImageExtent(dims As Size,
                                   width As Double,
                                   height As Double,
                                   ByRef widthEmu As Integer,
                                   ByRef heightEmu As Integer)

        ' 可打印区域 (twips -> EMU)
        Dim maxWEmu As Double = (_pageWidth - _marginLeft - _marginRight) * EmuPerTwip
        Dim maxHEmu As Double = (_pageHeight - _marginTop - _marginBottom) * EmuPerTwip

        ' 原生尺寸有效性：无效时无法推导宽高比
        Dim hasNative As Boolean = dims.Width > 0 AndAlso dims.Height > 0
        Dim wEmu As Double
        Dim hEmu As Double

        If width > 0 AndAlso height > 0 Then
            ' 两者都显式指定：尊重调用方意图，不强制比例
            wEmu = width * EmuPerPoint
            hEmu = height * EmuPerPoint
        ElseIf width > 0 Then
            ' 只给宽度：按原生比例推导高度
            wEmu = width * EmuPerPoint
            hEmu = If(hasNative, wEmu * (dims.Height / CDbl(dims.Width)), wEmu * 0.75)
        ElseIf height > 0 Then
            ' 只给高度：按原生比例推导宽度
            hEmu = height * EmuPerPoint
            wEmu = If(hasNative, hEmu * (dims.Width / CDbl(dims.Height)), hEmu / 0.75)
        ElseIf hasNative Then
            ' 均未指定且原生尺寸已知：按原生像素呈现
            wEmu = dims.Width * EmuPerPixel
            hEmu = dims.Height * EmuPerPixel
        Else
            ' 均未指定且尺寸未知：退回可打印宽度，按 4:3 呈现，保证图片仍然可见
            wEmu = maxWEmu
            hEmu = maxWEmu * 0.75
        End If

        ' 可打印区域双向钳制：取两个比值中的较小者，宽高同乘同一个 scale，
        ' 一次性完成缩放，避免两次独立钳制导致比例二次失真。
        Dim scale As Double = 1.0

        If wEmu > maxWEmu AndAlso wEmu > 0 Then
            scale = std.Min(scale, maxWEmu / wEmu)
        End If
        If hEmu > maxHEmu AndAlso hEmu > 0 Then
            scale = std.Min(scale, maxHEmu / hEmu)
        End If

        If scale < 1.0 Then
            wEmu *= scale
            hEmu *= scale
        End If

        widthEmu = ToEmu(wEmu)
        heightEmu = ToEmu(hEmu)
    End Sub

    ''' <summary>
    ''' 将 EMU 浮点计算结果收敛为合法的 Integer：
    ''' 下限 1 EMU（避免 0 尺寸令 Word 判定文档损坏），上限防溢出。
    ''' </summary>
    Private Function ToEmu(value As Double) As Integer
        If Double.IsNaN(value) OrElse Double.IsInfinity(value) OrElse value < 1.0 Then
            Return 1
        ElseIf value >= Integer.MaxValue Then
            Return Integer.MaxValue
        Else
            Return CInt(std.Round(value))
        End If
    End Function

    ' ========================================================================
    ' Block 模型兼容
    ' ========================================================================

    ''' <summary>
    ''' 将 markdown 内容块（<see cref="Block"/>）写入文档。
    ''' </summary>
    Public Function WriteBlocks(blocks As IEnumerable(Of Block)) As WordDocument
        If blocks Is Nothing Then Return Me
        For Each b As Block In blocks
            If b IsNot Nothing Then
                WriteBlock(b)
            End If
        Next
        Return Me
    End Function

    Private Sub WriteBlock(b As Block)
        Dim t As String = If(b.type, "").ToLower()

        ' 主题要求章标题另起一页时，在非首个 1 级标题之前插入分页符
        If (t = "heading" OrElse t = "h") AndAlso _pageBreakBeforeH1 AndAlso _writtenBlocks > 0 Then
            Dim lvl As Integer = If(b.level < 1, 1, If(b.level > 6, 6, b.level))

            If lvl = 1 Then Call PageBreak()
        End If

        Select Case t
            Case "heading", "h"
                Heading(If(b.level < 1, 1, If(b.level > 6, 6, b.level)), If(b.content, ""))
            Case "paragraph", "p"
                Paragraph(If(b.content, ""))
            Case "code"
                CodeBlock(If(b.content, ""), If(b.language, ""))
            Case "list", "li"
                List(If(b.items, New String() {}), b.ordered)
            Case "blockquote"
                Blockquote(If(b.content, ""))
            Case "table"
                Table(If(b.headers, New String() {}), If(b.rows, New String()() {}), b.alignments)
            Case "hr", "horizontal-rule", "horizontalrule", "thematic-break"
                Hr()
            Case "image", "img"
                If Not String.IsNullOrEmpty(b.url) AndAlso File.Exists(b.url) Then
                    Image(b.url, caption:=If(b.alt, ""))
                Else
                    Paragraph($"[图片: {If(b.alt, b.url)}]")
                End If
            Case "html", "raw"
                Paragraph(If(b.content, ""))
            Case "math", "equation", "mathml", "tex", "latex"
                ' MathML 内容（以 < 开头）→ OMML 原生公式对象；其余按 LaTeX 源码代码块渲染
                Dim mathContent As String = If(b.content, "").Trim()

                If mathContent.StartsWith("<") Then
                    Formula(mathContent)
                Else
                    CodeBlock(mathContent, "latex")
                End If
            Case "link", "a"
                Paragraph($"[{If(b.alt, "")}]({If(b.url, "")})")
            Case "tasklist", "tasks", "todo"
                TaskList(If(b.items, New String() {}), b.checked)
            Case "footnote", "note"
                Paragraph($"[{If(b.id, "")}] {If(b.content, "")}")
            Case "deflist", "definition", "dl"
                DefinitionList(If(b.terms, New String() {}), If(b.definitions, New String() {}))
            Case Else
                Paragraph(If(b.content, ""))
        End Select

        _writtenBlocks += 1
    End Sub

    ' ========================================================================
    ' 保存
    ' ========================================================================

    ''' <summary>保存为 .docx 文件。</summary>
    Public Sub Save(filePath As String) Implements IDocumentWriter.Save
        Dim packager As New DocxPackager()
        packager.Save(Me, filePath)
    End Sub

    ' ========================================================================
    ' 内部访问器（供 DocxPackager 使用）
    ' ========================================================================

    Friend Function GetBodyXml() As String
        Return _body.ToString()
    End Function

    Friend Function GetImages() As List(Of ImageEntry)
        Return _images
    End Function

    ''' <summary>获取全部页眉/页脚部件（headerN.xml / footerN.xml）。</summary>
    Friend Function GetHeaderFooterParts() As List(Of HeaderFooterPart)
        Return _headerFooterParts
    End Function

    ''' <summary>是否启用了奇偶页页眉（需在 settings.xml 写入 evenAndOddHeaders）。</summary>
    Friend Function GetUseEvenOddHeaders() As Boolean
        Return _useEvenOddHeaders
    End Function

    ''' <summary>
    ''' 获取文档末尾（body 级 sectPr）的节属性 XML。
    ''' 对应最后一个未通过 EndSection() 显式结束的节。
    ''' </summary>
    Friend Function GetFinalSectionPr() As String
        Return BuildSectionPr(_curSection)
    End Function

    Friend Function GetDefaultStyle() As WordStyle
        Return _defaultStyle
    End Function

    Friend Function GetHeadingStyles() As WordStyle()
        Return _headingStyles
    End Function

    Friend Function GetParagraphStyle() As WordStyle
        Return _paragraphStyle
    End Function

    Friend Function GetCodeStyle() As WordStyle
        Return _codeStyle
    End Function

    Friend Function GetBlockquoteStyle() As WordStyle
        Return _blockquoteStyle
    End Function

    Friend Function GetTitleStyle() As WordStyle
        Return _titleStyle
    End Function

    Friend Function GetTableStyle() As TableStyle
        Return _tableStyle
    End Function

    Friend Function GetPageWidth() As Integer
        Return _pageWidth
    End Function

    Friend Function GetPageHeight() As Integer
        Return _pageHeight
    End Function

    Friend Function GetMargins() As (Top As Integer, Right As Integer, Bottom As Integer, Left As Integer)
        Return (_marginTop, _marginRight, _marginBottom, _marginLeft)
    End Function

    ' ========================================================================
    ' 辅助函数
    ' ========================================================================

    Private Shared Function PtToTwip(pt As Double) As Integer
        Return CInt(pt * 20)
    End Function

    ' ========================================================================
    ' 行内 markdown 解析（**加粗** / *斜体* / `代码` / [文本](url)）
    ' ========================================================================
    '
    ' Paragraph 与 Table 单元格的文本统一走这里：把行内 markdown 标记解析成
    ' 多个 <w:r> run（加粗/斜体/等宽代码/链接文本），无标记的纯文本行为与
    ' 旧版完全一致（向后兼容）。
    ' 限制：docx 包内未建立超链接 relationship，链接渲染为蓝色下划线文本并
    ' 括注 url，不做真实可点击超链接。

    ''' <summary>单个行内 run 的解析结果。</summary>
    Private Class InlineRun

        Public Text As String = ""
        Public Bold As Boolean = False
        Public Italic As Boolean = False
        Public Code As Boolean = False
        ''' <summary>链接目标 url（空串表示非链接 run）。</summary>
        Public LinkUrl As String = ""

    End Class

    ''' <summary>反转义 markdown 转义序列：\| \\ \* \` \[ \] 等 → 字面字符。</summary>
    Private Shared Function UnescapeMarkdown(text As String) As String
        If String.IsNullOrEmpty(text) OrElse text.IndexOf("\"c) < 0 Then Return text

        Dim sb As New StringBuilder(text.Length)
        Dim i As Integer = 0

        While i < text.Length
            If text(i) = "\"c AndAlso i + 1 < text.Length Then
                sb.Append(text(i + 1))
                i += 2
            Else
                sb.Append(text(i))
                i += 1
            End If
        End While

        Return sb.ToString()
    End Function

    ''' <summary>
    ''' 行内 markdown 扫描器。escaped（\x）字符优先于一切标记判定；
    ''' 代码/加粗/斜体片段内部递归解析，支持 **加粗*斜体*`代码`** 一类的嵌套。
    ''' </summary>
    Private Sub ParseInlineRuns(text As String,
                                bold As Boolean,
                                italic As Boolean,
                                noLinks As Boolean,
                                result As List(Of InlineRun))

        Dim plain As New StringBuilder()
        Dim flush As Action =
            Sub()
                If plain.Length > 0 Then
                    result.Add(New InlineRun With {
                        .Text = plain.ToString(),
                        .Bold = bold,
                        .Italic = italic
                    })
                    plain.Clear()
                End If
            End Sub

        Dim i As Integer = 0

        While i < text.Length
            Dim c As Char = text(i)

            ' ---- markdown 转义：\x → 字面 x ----
            If c = "\"c AndAlso i + 1 < text.Length Then
                plain.Append(text(i + 1))
                i += 2
                Continue While
            End If

            ' ---- 行内代码 `...` ----
            If c = "`"c Then
                Dim close As Integer = text.IndexOf("`"c, i + 1)

                If close > i + 1 Then
                    Call flush()
                    result.Add(New InlineRun With {
                        .Text = UnescapeMarkdown(text.Substring(i + 1, close - i - 1)),
                        .Bold = bold,
                        .Italic = italic,
                        .Code = True
                    })
                    i = close + 1
                    Continue While
                End If

                plain.Append(c)
                i += 1
                Continue While
            End If

            ' ---- 加粗 **...** ----
            If c = "*"c AndAlso i + 1 < text.Length AndAlso text(i + 1) = "*"c Then
                Dim close As Integer = text.IndexOf("**", i + 2)

                If close > i + 2 Then
                    Call flush()
                    Dim inner As New List(Of InlineRun)()

                    Call ParseInlineRuns(text.Substring(i + 2, close - i - 2), True, italic, noLinks, inner)

                    For Each run As InlineRun In inner
                        run.Bold = True
                        result.Add(run)
                    Next

                    i = close + 2
                    Continue While
                End If

                ' 未闭合：按字面处理
                plain.Append("**")
                i += 2
                Continue While
            End If

            ' ---- 斜体 *...* ----
            If c = "*"c Then
                Dim close As Integer = text.IndexOf("*"c, i + 1)

                If close > i + 1 Then
                    Call flush()
                    Dim inner As New List(Of InlineRun)()

                    Call ParseInlineRuns(text.Substring(i + 1, close - i - 1), bold, True, noLinks, inner)

                    For Each run As InlineRun In inner
                        run.Italic = True
                        result.Add(run)
                    Next

                    i = close + 1
                    Continue While
                End If

                plain.Append(c)
                i += 1
                Continue While
            End If

            ' ---- 链接 [text](url) ----
            If c = "["c AndAlso Not noLinks Then
                Dim closeBracket As Integer = text.IndexOf("]"c, i + 1)

                If closeBracket > i + 1 AndAlso
                    closeBracket + 1 < text.Length AndAlso text(closeBracket + 1) = "("c Then

                    Dim closeParen As Integer = text.IndexOf(")"c, closeBracket + 2)

                    If closeParen > closeBracket + 2 Then
                        Dim url As String = UnescapeMarkdown(text.Substring(closeBracket + 2, closeParen - closeBracket - 2))

                        If url.Length > 0 Then
                            Call flush()
                            result.Add(New InlineRun With {
                                .Text = UnescapeMarkdown(text.Substring(i + 1, closeBracket - i - 1)),
                                .Bold = bold,
                                .Italic = italic,
                                .LinkUrl = url
                            })
                            i = closeParen + 1
                            Continue While
                        End If
                    End If
                End If

                plain.Append(c)
                i += 1
                Continue While
            End If

            plain.Append(c)
            i += 1
        End While

        Call flush()
    End Sub

    ''' <summary>把一段文本按行内 markdown 解析并直接写出 XML runs。</summary>
    ''' <param name="noLinks">True 时不解析 [text](url) 链接（表格单元格使用）。</param>
    Private Sub AppendInlineRuns(text As String, style As WordStyle, Optional noLinks As Boolean = False)
        Dim runs As New List(Of InlineRun)()

        Call ParseInlineRuns(If(text, ""), style.Bold, style.Italic, noLinks, runs)

        For Each run As InlineRun In runs
            Call AppendRunXml(run, style)
        Next
    End Sub

    ''' <summary>把单个 run 写成 &lt;w:r&gt; XML 片段。</summary>
    Private Sub AppendRunXml(run As InlineRun, style As WordStyle)
        _body.Append("<w:r><w:rPr>")

        If run.Code Then
            Dim codeFont As String = If(_codeStyle IsNot Nothing, _codeStyle.FontName, "Consolas")
            Dim codeEastAsia As String = If(_codeStyle IsNot Nothing, _codeStyle.FontNameEastAsia, codeFont)

            _body.Append($"<w:rFonts w:ascii=""{codeFont}"" w:eastAsia=""{codeEastAsia}"" w:hAnsi=""{codeFont}""/>")
        Else
            _body.Append($"<w:rFonts w:ascii=""{style.FontName}"" w:eastAsia=""{style.FontNameEastAsia}"" w:hAnsi=""{style.FontName}""/>")
        End If

        If run.Bold OrElse style.Bold Then _body.Append("<w:b/>")
        If run.Italic OrElse style.Italic Then _body.Append("<w:i/>")

        If run.LinkUrl.Length > 0 Then
            ' 无超链接 relationship，渲染为蓝色下划线文本 + 括注 url
            _body.Append($"<w:color w:val=""{_linkColor}""/><w:u w:val=""single""/>")
            _body.Append($"<w:sz w:val=""{CInt(style.Size * 2)}""/>")
            _body.Append("</w:rPr>")
            _body.Append($"<w:t xml:space=""preserve"">{XEsc(run.Text & $"（{run.LinkUrl}）")}</w:t></w:r>")
            Return
        End If

        If run.Code Then
            Dim codeColor As String = If(_codeStyle IsNot Nothing AndAlso _codeStyle.ForeColor.Length > 0, _codeStyle.ForeColor, "444444")
            Dim codeSize As Double = If(_codeStyle IsNot Nothing, _codeStyle.Size, style.Size)

            _body.Append($"<w:color w:val=""{codeColor}""/>")
            If Not String.IsNullOrEmpty(_codeSpanBackColor) Then
                _body.Append($"<w:shd w:val=""clear"" w:color=""auto"" w:fill=""{_codeSpanBackColor}""/>")
            End If
            _body.Append($"<w:sz w:val=""{CInt(codeSize * 2)}""/>")
        Else
            If style.Underline Then _body.Append("<w:u w:val=""single""/>")
            _body.Append($"<w:color w:val=""{style.ForeColor}""/>")
            _body.Append($"<w:sz w:val=""{CInt(style.Size * 2)}""/>")
        End If

        _body.Append("</w:rPr>")
        _body.Append($"<w:t xml:space=""preserve"">{XEsc(run.Text)}</w:t></w:r>")
    End Sub

    ''' <summary>按主题设置写入表格单元格内边距（仅在应用了样式主题时生效，保持旧输出不变）。</summary>
    Private Sub AppendCellMargins(ts As TableStyle)
        If Not _themeApplied OrElse ts Is Nothing OrElse ts.CellPadding <= 0 Then Return

        _body.Append($"<w:tblCellMar><w:top w:w=""{ts.CellPadding}"" w:type=""dxa""/><w:left w:w=""{ts.CellPadding}"" w:type=""dxa""/><w:bottom w:w=""{ts.CellPadding}"" w:type=""dxa""/><w:right w:w=""{ts.CellPadding}"" w:type=""dxa""/></w:tblCellMar>")
    End Sub

    Private Shared Function XEsc(text As String) As String
        If String.IsNullOrEmpty(text) Then Return ""
        Return text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("""", "&quot;")
    End Function

    Private Shared Function GetAlign(alignments As String(), i As Integer) As String
        If alignments Is Nothing OrElse i >= alignments.Length Then Return "left"
        Select Case alignments(i).ToLower()
            Case "left" : Return "left"
            Case "center" : Return "center"
            Case "right" : Return "right"
            Case Else : Return "left"
        End Select
    End Function

    ''' <summary>
    ''' 将样式对齐方式归一化为 ST_Jc 合法枚举值。
    ''' OOXML 的 ST_Jc 中不存在 "justify"，两端对齐的合法值是 "both"，
    ''' 直接输出 "justify" 会导致 Word 报"文件损坏"而拒绝打开。
    ''' </summary>
    Private Shared Function JcVal(align As String) As String
        If String.IsNullOrEmpty(align) Then Return "left"
        Return If(align.ToLower() = "justify", "both", align.ToLower())
    End Function

    ' ========================================================================
    ' IDocumentWriter 显式接口实现
    '
    ' 现有公开方法的签名与返回类型（WordDocument）一律保持不变，下方
    ' 以显式接口实现转调既有方法，从而在不破坏任何调用方的前提下让
    ' WordDocument 满足 IDocumentWriter 契约。所有写入方法返回接口自身
    ' 以支持链式调用。
    ' ========================================================================

    Private Function IDW_HeadingStyle(level As Integer, style As WordStyle) As IDocumentWriter Implements IDocumentWriter.HeadingStyle
        Return HeadingStyle(level, style)
    End Function

    Private Function IDW_ApplyTheme(theme As ReportTheme) As IDocumentWriter Implements IDocumentWriter.ApplyTheme
        Return ApplyTheme(theme)
    End Function

    Private Function IDW_ParagraphStyle(style As WordStyle) As IDocumentWriter Implements IDocumentWriter.ParagraphStyle
        Return ParagraphStyle(style)
    End Function

    Private Function IDW_DefaultStyle(style As WordStyle) As IDocumentWriter Implements IDocumentWriter.DefaultStyle
        Return DefaultStyle(style)
    End Function

    Private Function IDW_TableStyle(style As TableStyle) As IDocumentWriter Implements IDocumentWriter.TableStyle
        Return TableStyle(style)
    End Function

    Private Function IDW_CodeStyle(style As WordStyle) As IDocumentWriter Implements IDocumentWriter.CodeStyle
        Return CodeStyle(style)
    End Function

    Private Function IDW_BlockquoteStyle(style As WordStyle) As IDocumentWriter Implements IDocumentWriter.BlockquoteStyle
        Return BlockquoteStyle(style)
    End Function

    Private Function IDW_TitleStyle(style As WordStyle) As IDocumentWriter Implements IDocumentWriter.TitleStyle
        Return TitleStyle(style)
    End Function

    Private Function IDW_PageSetup(pageWidth As Integer, pageHeight As Integer,
                                   marginTop As Integer, marginRight As Integer,
                                   marginBottom As Integer, marginLeft As Integer) As IDocumentWriter Implements IDocumentWriter.PageSetup
        Return PageSetup(pageWidth, pageHeight, marginTop, marginRight, marginBottom, marginLeft)
    End Function

    Private Function IDW_PageSetupA4() As IDocumentWriter Implements IDocumentWriter.PageSetupA4
        Return PageSetupA4()
    End Function

    Private Function IDW_PageSetupLetter() As IDocumentWriter Implements IDocumentWriter.PageSetupLetter
        Return PageSetupLetter()
    End Function

    Private Function IDW_DocTitle(text As String) As IDocumentWriter Implements IDocumentWriter.DocTitle
        Return DocTitle(text)
    End Function

    Private Function IDW_H1(text As String) As IDocumentWriter Implements IDocumentWriter.H1
        Return H1(text)
    End Function

    Private Function IDW_H2(text As String) As IDocumentWriter Implements IDocumentWriter.H2
        Return H2(text)
    End Function

    Private Function IDW_H3(text As String) As IDocumentWriter Implements IDocumentWriter.H3
        Return H3(text)
    End Function

    Private Function IDW_H4(text As String) As IDocumentWriter Implements IDocumentWriter.H4
        Return H4(text)
    End Function

    Private Function IDW_H5(text As String) As IDocumentWriter Implements IDocumentWriter.H5
        Return H5(text)
    End Function

    Private Function IDW_H6(text As String) As IDocumentWriter Implements IDocumentWriter.H6
        Return H6(text)
    End Function

    Private Function IDW_Heading(level As Integer, text As String) As IDocumentWriter Implements IDocumentWriter.Heading
        Return Heading(level, text)
    End Function

    Private Function IDW_Paragraph(text As String) As IDocumentWriter Implements IDocumentWriter.Paragraph
        Return Paragraph(text)
    End Function

    Private Function IDW_Paragraph2(text As String, style As WordStyle) As IDocumentWriter Implements IDocumentWriter.Paragraph
        Return Paragraph(text, style)
    End Function

    Private Function IDW_CodeBlock(code As String, Optional language As String = "") As IDocumentWriter Implements IDocumentWriter.CodeBlock
        Return CodeBlock(code, language)
    End Function

    Private Function IDW_Blockquote(text As String) As IDocumentWriter Implements IDocumentWriter.Blockquote
        Return Blockquote(text)
    End Function

    Private Function IDW_List(items As String(), Optional ordered As Boolean = False) As IDocumentWriter Implements IDocumentWriter.List
        Return List(items, ordered)
    End Function

    Private Function IDW_TaskList(items As String(), checked As Boolean()) As IDocumentWriter Implements IDocumentWriter.TaskList
        Return TaskList(items, checked)
    End Function

    Private Function IDW_DefinitionList(terms As String(), definitions As String()) As IDocumentWriter Implements IDocumentWriter.DefinitionList
        Return DefinitionList(terms, definitions)
    End Function

    Private Function IDW_Hr() As IDocumentWriter Implements IDocumentWriter.Hr
        Return Hr()
    End Function

    Private Function IDW_PageBreak() As IDocumentWriter Implements IDocumentWriter.PageBreak
        Return PageBreak()
    End Function

    Private Function IDW_Toc(Optional maxLevel As Integer = 3) As IDocumentWriter Implements IDocumentWriter.Toc
        Return Toc(maxLevel)
    End Function

    Private Function IDW_Table1(headers As String(), data As String(,)) As IDocumentWriter Implements IDocumentWriter.Table
        Return Table(headers, data)
    End Function

    Private Function IDW_Table2(headers As String(), data As String(,), alignments As String()) As IDocumentWriter Implements IDocumentWriter.Table
        Return Table(headers, data, alignments)
    End Function

    Private Function IDW_Table3(headers As String(), rows As String()(),
                                Optional alignments As String() = Nothing) As IDocumentWriter Implements IDocumentWriter.Table
        Return Table(headers, rows, alignments)
    End Function

    Private Function IDW_TableAutoFitWindow1(headers As String(), rows As String()(),
                                             Optional alignments As String() = Nothing,
                                             Optional center As Boolean = False,
                                             Optional threeLine As Boolean = False) As IDocumentWriter Implements IDocumentWriter.TableAutoFitWindow
        Return TableAutoFitWindow(headers, rows, alignments, center, threeLine)
    End Function

    Private Function IDW_TableAutoFitContents1(headers As String(), rows As String()(),
                                               Optional alignments As String() = Nothing,
                                               Optional center As Boolean = False,
                                               Optional threeLine As Boolean = False) As IDocumentWriter Implements IDocumentWriter.TableAutoFitContents
        Return TableAutoFitContents(headers, rows, alignments, center, threeLine)
    End Function

    Private Function IDW_TableAutoFitWindow2(headers As String(,), rows As String(,),
                                             Optional alignments As String() = Nothing,
                                             Optional center As Boolean = False,
                                             Optional threeLine As Boolean = False) As IDocumentWriter Implements IDocumentWriter.TableAutoFitWindow
        Return TableAutoFitWindow(headers, rows, alignments, center, threeLine)
    End Function

    Private Function IDW_TableAutoFitContents2(headers As String(,), rows As String(,),
                                               Optional alignments As String() = Nothing,
                                               Optional center As Boolean = False,
                                               Optional threeLine As Boolean = False) As IDocumentWriter Implements IDocumentWriter.TableAutoFitContents
        Return TableAutoFitContents(headers, rows, alignments, center, threeLine)
    End Function

    Private Function IDW_Image(file As String,
                               Optional width As Double = 0,
                               Optional height As Double = 0,
                               Optional caption As String = "") As IDocumentWriter Implements IDocumentWriter.Image
        Return Image(file, width, height, caption)
    End Function

    Private Function IDW_WriteBlocks(blocks As IEnumerable(Of Block)) As IDocumentWriter Implements IDocumentWriter.WriteBlocks
        Return WriteBlocks(blocks)
    End Function

End Class
