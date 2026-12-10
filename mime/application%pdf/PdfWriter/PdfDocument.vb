#Region "Microsoft.VisualBasic::4268f8871a2f65165ea8b1e6fa3a141e, mime\application%pdf\PdfWriter\PdfDocument.vb"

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

    '   Total Lines: 610
    '    Code Lines: 499 (81.80%)
    ' Comment Lines: 45 (7.38%)
    '    - Xml Docs: 8.89%
    ' 
    '   Blank Lines: 66 (10.82%)
    '     File Size: 29.43 KB


    ' Class PdfDocument
    ' 
    '     Properties: ApplicationName, Author, Description, Subject, Tags
    '                 Title
    ' 
    '     Constructor: (+1 Overloads) Sub New
    ' 
    '     Function: AddAutoFitTable, Blockquote, BlockquoteStyle, (+2 Overloads) CloneRows, CodeBlock
    '               CodeStyle, DefaultStyle, DefinitionList, DocTitle, H1
    '               H2, H3, H4, H5, H6
    '               Heading, HeadingStyle, Hr, IDW_Blockquote, IDW_BlockquoteStyle
    '               IDW_CodeBlock, IDW_CodeStyle, IDW_DefaultStyle, IDW_DefinitionList, IDW_DocTitle
    '               IDW_H1, IDW_H2, IDW_H3, IDW_H4, IDW_H5
    '               IDW_H6, IDW_Heading, IDW_HeadingStyle, IDW_Hr, IDW_Image
    '               IDW_List, IDW_PageBreak, IDW_PageSetup, IDW_PageSetupA4, IDW_PageSetupLetter
    '               IDW_Paragraph1, IDW_Paragraph2, IDW_ParagraphStyle, IDW_Table1, IDW_Table2
    '               IDW_Table3, IDW_TableAutoFitContents1, IDW_TableAutoFitContents2, IDW_TableAutoFitWindow1, IDW_TableAutoFitWindow2
    '               IDW_TableStyle, IDW_TaskList, IDW_TitleStyle, IDW_Toc, IDW_WriteBlocks
    '               Image, List, PageBreak, PageSetup, PageSetupA4
    '               PageSetupLetter, (+2 Overloads) Paragraph, ParagraphStyle, (+3 Overloads) Table, (+2 Overloads) TableAutoFitContents
    '               (+2 Overloads) TableAutoFitWindow, TableStyle, TaskList, TitleStyle, Toc
    '               ToJaggedHeaders, ToJaggedRows, WriteBlocks
    ' 
    '     Sub: Save, WriteBlock
    ' 
    ' /********************************************************************************/

#End Region

' ============================================================================
' PdfDocument.vb - PDF 文档生成器主类
'
' 实现 IDocumentWriter，提供与 WordDocument 完全一致的流式 API 与同形构造
' 函数。调用时仅收集 PdfBlock 内容块与样式状态；Save 时由 PdfLayoutEngine
' 排版分页、PdfWriter 序列化为 PDF 文件。
'
' 页面尺寸以 twips 入参，内部转换为 pt（1 pt = 20 twips）。
' 图片文件缺失时走 [警告] 日志并跳过，不影响其余内容生成。
' ============================================================================

Imports Microsoft.VisualBasic.ApplicationServices.Report

''' <summary>
''' PDF 文档生成器。实现 <see cref="IDocumentWriter"/>，对外提供与
''' <c>WordDocument</c> 完全一致的编程接口，将文本、表格、图片写入并生成 PDF 文件。
''' </summary>
Public Class PdfDocument : Implements IDocumentWriter

    ' 元数据
    Public Property Author As String = "" Implements IDocumentWriter.Author
    Public Property Title As String = "" Implements IDocumentWriter.Title
    Public Property Subject As String = "" Implements IDocumentWriter.Subject
    Public Property Description As String = "" Implements IDocumentWriter.Description
    Public Property Tags As String() = Nothing Implements IDocumentWriter.Tags
    Public Property ApplicationName As String = "VB.NET PdfDocument Generator" Implements IDocumentWriter.ApplicationName

    ' 页面尺寸（twips）
    Private _pageWidth As Integer = 11906
    Private _pageHeight As Integer = 16838
    Private _marginTop As Integer = 1440
    Private _marginRight As Integer = 1440
    Private _marginBottom As Integer = 1440
    Private _marginLeft As Integer = 1440

    ' 样式状态
    Private _headingStyles(5) As WordStyle
    Private _paragraphStyle As WordStyle
    Private _defaultStyle As WordStyle
    Private _codeStyle As WordStyle
    Private _blockquoteStyle As WordStyle
    Private _titleStyle As WordStyle
    Private _tableStyle As TableStyle
    Private _tableTextStyle As WordStyle    ' 表格文字样式（Nothing 时回退正文样式）
    Private _captionStyle As WordStyle      ' 图注样式（Nothing 时使用内置默认样式）
    Private _pageBreakBeforeH1 As Boolean = False
    Private _threeLineTable As Boolean = False
    Private _writtenBlocks As Integer = 0

    ' 内容块队列
    Private blocks As New List(Of PdfBlock)()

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

        ' 与 WordDocument 默认样式保持一致
        _headingStyles(0) = New WordStyle With {.FontName = "Microsoft YaHei", .FontNameEastAsia = "Microsoft YaHei", .Size = 24, .Bold = True, .ForeColor = WordColors.Heading1Color, .SpaceBefore = 12, .SpaceAfter = 6}
        _headingStyles(1) = New WordStyle With {.FontName = "Microsoft YaHei", .FontNameEastAsia = "Microsoft YaHei", .Size = 22, .Bold = True, .ForeColor = WordColors.Heading2Color, .SpaceBefore = 10, .SpaceAfter = 6}
        _headingStyles(2) = New WordStyle With {.FontName = "Microsoft YaHei", .FontNameEastAsia = "Microsoft YaHei", .Size = 20, .Bold = True, .ForeColor = WordColors.Heading3Color, .SpaceBefore = 10, .SpaceAfter = 4}
        _headingStyles(3) = New WordStyle With {.FontName = "Microsoft YaHei", .FontNameEastAsia = "Microsoft YaHei", .Size = 18, .Bold = True, .ForeColor = WordColors.Heading1Color, .SpaceBefore = 8, .SpaceAfter = 4}
        _headingStyles(4) = New WordStyle With {.FontName = "Microsoft YaHei", .FontNameEastAsia = "Microsoft YaHei", .Size = 16, .Bold = True, .ForeColor = WordColors.Heading2Color, .SpaceBefore = 6, .SpaceAfter = 4}
        _headingStyles(5) = New WordStyle With {.FontName = "Microsoft YaHei", .FontNameEastAsia = "Microsoft YaHei", .Size = 14, .Bold = True, .ForeColor = WordColors.Heading2Color, .SpaceBefore = 6, .SpaceAfter = 2}

        _paragraphStyle = New WordStyle With {.FontName = "Calibri", .FontNameEastAsia = "Microsoft YaHei", .Size = 11, .LineSpacing = 1.5, .SpaceAfter = 6}
        _defaultStyle = New WordStyle With {.FontName = "Calibri", .FontNameEastAsia = "Microsoft YaHei", .Size = 11, .LineSpacing = 1.5}
        _codeStyle = New WordStyle With {.FontName = "Consolas", .FontNameEastAsia = "Consolas", .Size = 10, .ForeColor = WordColors.DarkGray, .BackColor = WordColors.CodeBg, .SpaceBefore = 6, .SpaceAfter = 6}
        _blockquoteStyle = New WordStyle With {.FontName = "Calibri", .FontNameEastAsia = "Microsoft YaHei", .Size = 11, .Italic = True, .ForeColor = WordColors.DarkGray, .BackColor = WordColors.QuoteBg, .SpaceBefore = 6, .SpaceAfter = 6}
        _titleStyle = New WordStyle With {.FontName = "Microsoft YaHei", .FontNameEastAsia = "Microsoft YaHei", .Size = 36, .Bold = True, .ForeColor = WordColors.DarkBlue, .Alignment = "center", .SpaceAfter = 12}

        _tableStyle = New TableStyle()
    End Sub

    ' ========================================================================
    ' 样式设置（流式 API，返回 Me 以保持链式调用）
    ' ========================================================================

    Public Function HeadingStyle(level As Integer, style As WordStyle) As PdfDocument
        If level >= 1 AndAlso level <= 6 Then _headingStyles(level - 1) = style
        Return Me
    End Function

    Public Function ParagraphStyle(style As WordStyle) As PdfDocument
        _paragraphStyle = style
        Return Me
    End Function

    Public Function DefaultStyle(style As WordStyle) As PdfDocument
        _defaultStyle = style
        Return Me
    End Function

    Public Function TableStyle(style As TableStyle) As PdfDocument
        _tableStyle = style
        Return Me
    End Function

    Public Function CodeStyle(style As WordStyle) As PdfDocument
        _codeStyle = style
        Return Me
    End Function

    Public Function BlockquoteStyle(style As WordStyle) As PdfDocument
        _blockquoteStyle = style
        Return Me
    End Function

    Public Function TitleStyle(style As WordStyle) As PdfDocument
        _titleStyle = style
        Return Me
    End Function

    ''' <summary>设置表格文字样式（Nothing 表示回退正文样式）。</summary>
    Public Function TableTextStyle(style As WordStyle) As PdfDocument
        _tableTextStyle = style
        Return Me
    End Function

    ''' <summary>设置图注/题注样式（Nothing 表示使用内置默认样式）。</summary>
    Public Function CaptionStyle(style As WordStyle) As PdfDocument
        _captionStyle = style
        Return Me
    End Function

    ''' <summary>
    ''' 应用一份样式主题（页面 + 全部文字/表格样式）。
    ''' </summary>
    ''' <param name="theme">样式主题；样式项为 Nothing 时保持写入器内置默认值。</param>
    ''' <returns>自身，便于链式调用。</returns>
    Public Function ApplyTheme(theme As ReportTheme) As PdfDocument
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

        _pageBreakBeforeH1 = theme.PageBreakBeforeHeading1
        _threeLineTable = theme.UseThreeLineTable
        Return Me
    End Function

    ' ========================================================================
    ' 页面设置（twips）
    ' ========================================================================

    Public Function PageSetup(pageWidth As Integer, pageHeight As Integer,
                              marginTop As Integer, marginRight As Integer,
                              marginBottom As Integer, marginLeft As Integer) As PdfDocument
        _pageWidth = pageWidth
        _pageHeight = pageHeight
        _marginTop = marginTop
        _marginRight = marginRight
        _marginBottom = marginBottom
        _marginLeft = marginLeft
        Return Me
    End Function

    Public Function PageSetupA4() As PdfDocument
        Return PageSetup(11906, 16838, 1440, 1440, 1440, 1440)
    End Function

    Public Function PageSetupLetter() As PdfDocument
        Return PageSetup(12240, 15840, 1440, 1440, 1440, 1440)
    End Function

    ' ========================================================================
    ' 内容写入
    ' ========================================================================

    Public Function DocTitle(text As String) As PdfDocument
        Dim b As New PdfBlock() With {.Type = PdfBlockType.Title, .Text = text, .Style = _titleStyle.Clone()}
        blocks.Add(b)
        Return Me
    End Function

    Public Function H1(text As String) As PdfDocument
        Return Heading(1, text)
    End Function
    Public Function H2(text As String) As PdfDocument
        Return Heading(2, text)
    End Function
    Public Function H3(text As String) As PdfDocument
        Return Heading(3, text)
    End Function
    Public Function H4(text As String) As PdfDocument
        Return Heading(4, text)
    End Function
    Public Function H5(text As String) As PdfDocument
        Return Heading(5, text)
    End Function
    Public Function H6(text As String) As PdfDocument
        Return Heading(6, text)
    End Function

    Public Function Heading(level As Integer, text As String) As PdfDocument
        Dim idx = System.Math.Min(System.Math.Max(level, 1), 6) - 1
        Dim b As New PdfBlock() With {.Type = PdfBlockType.Heading, .Level = level, .Text = text, .Style = _headingStyles(idx).Clone()}
        blocks.Add(b)
        Return Me
    End Function

    Public Function Paragraph(text As String) As PdfDocument
        Return Paragraph(text, _paragraphStyle)
    End Function

    Public Function Paragraph(text As String, style As WordStyle) As PdfDocument
        Dim b As New PdfBlock() With {.Type = PdfBlockType.Paragraph, .Text = text, .Style = style.Clone()}
        blocks.Add(b)
        Return Me
    End Function

    Public Function CodeBlock(code As String, Optional language As String = "") As PdfDocument
        Dim b As New PdfBlock() With {.Type = PdfBlockType.Code, .Text = code, .Style = _codeStyle.Clone()}
        blocks.Add(b)
        Return Me
    End Function

    Public Function Blockquote(text As String) As PdfDocument
        Dim b As New PdfBlock() With {.Type = PdfBlockType.Quote, .Text = text, .Style = _blockquoteStyle.Clone()}
        blocks.Add(b)
        Return Me
    End Function

    Public Function List(items As String(), Optional ordered As Boolean = False) As PdfDocument
        If items IsNot Nothing Then
            For Each it In items
                Dim b As New PdfBlock() With {.Type = PdfBlockType.List, .Text = it, .Ordered = ordered, .Style = _paragraphStyle.Clone()}
                blocks.Add(b)
            Next
        End If
        Return Me
    End Function

    Public Function TaskList(items As String(), checked As Boolean()) As PdfDocument
        If items IsNot Nothing Then
            For i = 0 To items.Length - 1
                Dim b As New PdfBlock() With {
                    .Type = PdfBlockType.TaskList,
                    .Text = items(i),
                    .Checked = If(checked IsNot Nothing AndAlso i < checked.Length, checked(i), False),
                    .Style = _paragraphStyle.Clone()
                }
                blocks.Add(b)
            Next
        End If
        Return Me
    End Function

    Public Function DefinitionList(terms As String(), definitions As String()) As PdfDocument
        If terms IsNot Nothing Then
            For i = 0 To terms.Length - 1
                Dim b As New PdfBlock() With {
                    .Type = PdfBlockType.DefList,
                    .Term = terms(i),
                    .Text = If(definitions IsNot Nothing AndAlso i < definitions.Length, definitions(i), ""),
                    .Style = _paragraphStyle.Clone()
                }
                blocks.Add(b)
            Next
        End If
        Return Me
    End Function

    Public Function Hr() As PdfDocument
        blocks.Add(New PdfBlock() With {.Type = PdfBlockType.Hr})
        Return Me
    End Function

    Public Function PageBreak() As PdfDocument
        blocks.Add(New PdfBlock() With {.Type = PdfBlockType.PageBreak})
        Return Me
    End Function

    Public Function Toc(Optional maxLevel As Integer = 3) As PdfDocument
        blocks.Add(New PdfBlock() With {.Type = PdfBlockType.Toc, .Level = maxLevel})
        Return Me
    End Function

    ' ========================================================================
    ' 表格
    ' ========================================================================

    Public Function Table(headers As String(), data As String(,)) As PdfDocument
        Return Table(headers, data, Nothing)
    End Function

    Public Function Table(headers As String(), data As String(,), alignments As String()) As PdfDocument
        Dim rows As New List(Of String())()
        For i = 0 To data.GetLength(0) - 1
            Dim row(data.GetLength(1) - 1) As String
            For j = 0 To data.GetLength(1) - 1
                row(j) = data(i, j)
            Next
            rows.Add(row)
        Next
        Return Table(headers, rows.ToArray(), alignments)
    End Function

    Public Function Table(headers As String(), rows As String()(),
                          Optional alignments As String() = Nothing) As PdfDocument
        Dim b As New PdfBlock() With {
            .Type = PdfBlockType.Table,
            .TableHeaders = CloneRows(headers),
            .TableRows = CloneRows(rows),
            .TableAlignments = alignments,
            .TableMode = "equal",
            .TableThreeLine = _threeLineTable,
            .TableCenter = _threeLineTable
        }
        blocks.Add(b)
        Return Me
    End Function

    Public Function TableAutoFitWindow(headers As String(), rows As String()(),
                                       Optional alignments As String() = Nothing,
                                       Optional center As Boolean = False,
                                       Optional threeLine As Boolean = False) As PdfDocument
        Return AddAutoFitTable("window", headers, rows, alignments, center, threeLine)
    End Function

    Public Function TableAutoFitContents(headers As String(), rows As String()(),
                                         Optional alignments As String() = Nothing,
                                         Optional center As Boolean = False,
                                         Optional threeLine As Boolean = False) As PdfDocument
        Return AddAutoFitTable("contents", headers, rows, alignments, center, threeLine)
    End Function

    Public Function TableAutoFitWindow(headers As String(,), rows As String(,),
                                       Optional alignments As String() = Nothing,
                                       Optional center As Boolean = False,
                                       Optional threeLine As Boolean = False) As PdfDocument
        Return AddAutoFitTable("window", ToJaggedHeaders(headers), ToJaggedRows(rows), alignments, center, threeLine)
    End Function

    Public Function TableAutoFitContents(headers As String(,), rows As String(,),
                                         Optional alignments As String() = Nothing,
                                         Optional center As Boolean = False,
                                         Optional threeLine As Boolean = False) As PdfDocument
        Return AddAutoFitTable("contents", ToJaggedHeaders(headers), ToJaggedRows(rows), alignments, center, threeLine)
    End Function

    Private Function AddAutoFitTable(mode As String, headers As String(), rows As String()(),
                                     alignments As String(), center As Boolean, threeLine As Boolean) As PdfDocument
        Dim b As New PdfBlock() With {
            .Type = PdfBlockType.Table,
            .TableHeaders = CloneRows(headers),
            .TableRows = CloneRows(rows),
            .TableAlignments = alignments,
            .TableMode = mode,
            .TableCenter = center,
            .TableThreeLine = threeLine
        }
        blocks.Add(b)
        Return Me
    End Function

    ' ========================================================================
    ' 图片与 Markdown 块
    ' ========================================================================

    Public Function Image(file As String,
                          Optional width As Double = 0,
                          Optional height As Double = 0,
                          Optional caption As String = "") As PdfDocument
        If Not System.IO.File.Exists(file) Then
            Console.Error.WriteLine($"[警告] 图片文件不存在: {file}")
            Return Me
        End If
        Dim b As New PdfBlock() With {
            .Type = PdfBlockType.Image,
            .ImagePath = file,
            .ImageWidth = width,
            .ImageHeight = height,
            .ImageCaption = caption
        }
        blocks.Add(b)
        Return Me
    End Function

    ''' <summary>将 markdown 内容块（<see cref="Block"/>）写入文档。</summary>
    Public Function WriteBlocks(blocksInput As IEnumerable(Of Block)) As PdfDocument
        If blocksInput Is Nothing Then Return Me
        For Each blk In blocksInput
            If blk Is Nothing Then Continue For
            WriteBlock(blk)
        Next
        Return Me
    End Function

    ''' <summary>
    ''' 将单个 markdown 内容块映射为等价的写入调用。映射语义与
    ''' <c>WordDocument.WriteBlock</c> / <c>RtfDocument.WriteBlock</c> 保持一致。
    ''' </summary>
    Private Sub WriteBlock(blk As Block)
        If blk.type Is Nothing Then
            If Not String.IsNullOrEmpty(blk.content) Then
                Paragraph(blk.content)
            End If
            Return
        End If

        Select Case blk.type.ToLower()
            Case "heading", "h"
                Dim lvl = If(blk.level >= 1 AndAlso blk.level <= 6, blk.level, 1)

                If lvl = 1 AndAlso _pageBreakBeforeH1 AndAlso _writtenBlocks > 0 Then
                    Call PageBreak()
                End If

                Heading(lvl, If(blk.content, ""))
            Case "paragraph", "p"
                Paragraph(If(blk.content, ""))
            Case "code"
                CodeBlock(If(blk.content, ""), If(blk.language, ""))
            Case "quote", "blockquote"
                Blockquote(If(blk.content, ""))
            Case "list", "li", "bulletedlist", "orderedlist"
                If blk.items IsNot Nothing AndAlso blk.items.Length > 0 Then
                    List(blk.items, blk.ordered)
                End If
            Case "tasklist", "tasks", "todo"
                If blk.items IsNot Nothing AndAlso blk.items.Length > 0 Then
                    TaskList(blk.items, blk.checked)
                End If
            Case "deflist", "definition", "dl"
                If blk.terms IsNot Nothing AndAlso blk.terms.Length > 0 Then
                    DefinitionList(blk.terms, blk.definitions)
                End If
            Case "table"
                If blk.rows IsNot Nothing AndAlso blk.rows.Length > 0 Then
                    Table(If(blk.headers, New String() {}), blk.rows, blk.alignments)
                End If
            Case "hr", "horizontal-rule", "horizontalrule", "thematic-break"
                Hr()
            Case "image", "img"
                If Not String.IsNullOrEmpty(blk.url) AndAlso System.IO.File.Exists(blk.url) Then
                    Image(blk.url, caption:=If(blk.alt, ""))
                Else
                    ' 与 docx / rtf 侧一致：图片缺失时降级为文本占位
                    Paragraph($"[图片: {If(String.IsNullOrEmpty(blk.alt), blk.url, blk.alt)}]")
                End If
            Case "math", "equation", "mathml", "tex", "latex"
                ' PDF 侧暂不渲染公式对象，按 LaTeX 源码代码块输出
                CodeBlock(If(blk.content, "").Trim(), "latex")
            Case "link", "a"
                Paragraph($"[{If(blk.alt, "")}]({If(blk.url, "")})")
            Case "footnote", "note"
                Paragraph($"[{If(blk.id, "")}] {If(blk.content, "")}")
            Case "html", "raw"
                Paragraph(If(blk.content, ""))
            Case Else
                If Not String.IsNullOrEmpty(blk.content) Then
                    Paragraph(blk.content)
                End If
        End Select

        _writtenBlocks += 1
    End Sub

    ' ========================================================================
    ' 保存
    ' ========================================================================

    Public Sub Save(filePath As String) Implements IDocumentWriter.Save
        ' twips -> pt
        Dim pageWpt = _pageWidth / 20.0
        Dim pageHpt = _pageHeight / 20.0
        Dim mT = _marginTop / 20.0
        Dim mR = _marginRight / 20.0
        Dim mB = _marginBottom / 20.0
        Dim mL = _marginLeft / 20.0

        Dim fonts As New PdfFontResource()
        Dim engine As New PdfLayoutEngine(pageWpt, pageHpt, mT, mR, mB, mL, fonts,
                                          _headingStyles, _paragraphStyle, _codeStyle, _blockquoteStyle, _titleStyle, _tableStyle, blocks,
                                          _tableTextStyle, _captionStyle)
        Dim render = engine.Layout()

        Dim meta As New PdfWriteMeta() With {
            .Author = Author,
            .Title = Title,
            .Subject = Subject,
            .Keywords = If(Tags Is Nothing, "", String.Join(", ", Tags)),
            .Creator = ApplicationName
        }
        PdfWriter.Save(filePath, render, pageWpt, pageHpt, fonts, meta)
    End Sub

    ' ========================================================================
    ' IDocumentWriter 显式接口实现（与公开方法同形，返回接口自身）
    ' ========================================================================

    Private Function IDW_HeadingStyle(level As Integer, style As WordStyle) As IDocumentWriter Implements IDocumentWriter.HeadingStyle
        Return HeadingStyle(level, style)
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

    Private Function IDW_ApplyTheme(theme As ReportTheme) As IDocumentWriter Implements IDocumentWriter.ApplyTheme
        Return ApplyTheme(theme)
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
    Private Function IDW_Paragraph1(text As String) As IDocumentWriter Implements IDocumentWriter.Paragraph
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

    Private Function IDW_WriteBlocks(blocksInput As IEnumerable(Of Block)) As IDocumentWriter Implements IDocumentWriter.WriteBlocks
        Return WriteBlocks(blocksInput)
    End Function

    ' ========================================================================
    ' 辅助
    ' ========================================================================

    Private Shared Function CloneRows(rows As String()()) As String()()
        If rows Is Nothing Then Return New String()() {}
        Dim out As New List(Of String())()
        For Each r In rows
            out.Add(If(r, New String() {}))
        Next
        Return out.ToArray()
    End Function

    Private Shared Function CloneRows(headers As String()) As String()
        If headers Is Nothing Then Return New String() {}
        Return CType(headers.Clone(), String())
    End Function

    Private Shared Function ToJaggedHeaders(headers As String(,)) As String()
        If headers Is Nothing Then Return New String() {}
        Dim out(headers.GetLength(1) - 1) As String
        For j = 0 To headers.GetLength(1) - 1
            out(j) = headers(0, j)
        Next
        Return out
    End Function

    Private Shared Function ToJaggedRows(rows As String(,)) As String()()
        If rows Is Nothing Then Return New String()() {}
        Dim out(rows.GetLength(0) - 1)() As String
        For i = 0 To rows.GetLength(0) - 1
            Dim row(rows.GetLength(1) - 1) As String
            For j = 0 To rows.GetLength(1) - 1
                row(j) = rows(i, j)
            Next
            out(i) = row
        Next
        Return out
    End Function

End Class
