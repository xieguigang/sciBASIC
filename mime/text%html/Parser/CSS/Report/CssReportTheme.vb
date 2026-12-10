Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Text
Imports Microsoft.VisualBasic.ApplicationServices.Report

Namespace Language.CSS.Report

    ''' <summary>一条 CSS 规则：选择器列表 + 声明块原文。</summary>
    Friend Class CssThemeRule
        Friend Property Selector As String
        Friend Property Body As String
    End Class

    ''' <summary>
    ''' 报告样式主题的 CSS 加载器：把 CSS 文本解析为 <see cref="ReportTheme"/>。
    ''' </summary>
    ''' <remarks>
    ''' #### 支持的 CSS 子集
    ''' 
    ''' 本加载器面向报告文档版式，只实现 HTML 元素选择器的一个受限子集：
    ''' 
    ''' <list type="bullet">
    ''' <item>选择器：单标签（<c>h1</c>/<c>p</c>/<c>table</c>…）、类选择器（<c>.doc-title</c>/<c>.reference</c>）、
    ''' 后代选择器（取最后一个简单标签，例如 <c>table thead th</c> → <c>th</c>）；逗号分隔的选择器列表会被拆分；</item>
    ''' <item>允许根前缀（<c>.markdown-body h1</c> 等效于 <c>h1</c>）；</item>
    ''' <item>忽略伪类/伪元素/属性选择器/组合符/`!important`；</item>
    ''' <item>支持 <c>@page</c>（<c>size</c>/<c>margin</c>）与 <c>@media print</c>（其余媒体类型忽略）；</item>
    ''' <item>未声明的属性保留 <see cref="ReportTheme.CreateDefault"/> 的内置默认值。</item>
    ''' </list>
    ''' 
    ''' #### 与 <see cref="CssParser.GetTagWithCSS"/> 的关系
    ''' 
    ''' 顶层规则切分由本加载器完成，不使用 <c>GetTagWithCSS</c>：后者的正则实现无法处理
    ''' at-rule 与嵌套花括号，并且会把规则按键名排序、丢失源码顺序（破坏覆盖优先级）。
    ''' 声明块的解析仍复用 <see cref="CssParser.GetProperty"/>；长度与颜色换算由本加载器完成
    ''' （支持 <c>pt/px/mm/cm/in/pc/em/%</c> 与 <c>#rgb</c>/<c>#rrggbb</c>/<c>rgb()</c>/常用颜色名）。
    ''' </remarks>
    Public Module CssReportTheme

        ''' <summary>解析 CSS 文件。</summary>
        ''' <param name="path">CSS 文件路径。</param>
        ''' <returns>样式主题。</returns>
        Public Function LoadFile(path As String) As ReportTheme
            Return Load(IO.File.ReadAllText(path))
        End Function

        ''' <summary>解析 CSS 文本。</summary>
        ''' <param name="css">CSS 文本。</param>
        ''' <returns>样式主题；<paramref name="css"/> 为空时返回内置默认主题。</returns>
        Public Function Load(css As String) As ReportTheme
            Dim theme As ReportTheme = ReportTheme.CreateDefault()
            theme.Css = css

            If String.IsNullOrWhiteSpace(css) Then
                Return theme
            End If

            Dim rules As New List(Of CssThemeRule)
            Dim pages As New List(Of String)

            Call SplitRules(RemoveComments(css), rules, pages)
            Call ApplyPages(theme, pages)

            Dim merged As Dictionary(Of String, Dictionary(Of String, String)) = MergeDeclarations(rules)
            Dim bodyDecls As Dictionary(Of String, String) = RuleOf(merged, "body")

            Call ApplyWordStyle(theme.DefaultStyle, bodyDecls, theme.DefaultStyle.Size)
            Dim baseSize As Double = theme.DefaultStyle.Size

            Dim hasOuterTop As Boolean = False
            Dim noInner As Boolean = False

            For Each target As String In ApplyOrder()
                Dim decls As Dictionary(Of String, String) = RuleOf(merged, target)

                If decls Is Nothing Then
                    Continue For
                End If

                Select Case target
                    Case "h1", "h2", "h3", "h4", "h5", "h6"
                        Dim level As Integer = CInt(target.Substring(1)) - 1
                        Dim style As WordStyle = EnsureHeading(theme, level)

                        Call ApplyWordStyleWithBase(style, decls, bodyDecls, baseSize)

                        If level = 0 AndAlso IsPageBreak(decls) Then
                            theme.PageBreakBeforeHeading1 = True
                        End If

                    Case ".doc-title"
                        If theme.TitleStyle Is Nothing Then theme.TitleStyle = WordStyleOf(theme.DefaultStyle, bodyDecls, baseSize)
                        Call ApplyWordStyleWithBase(theme.TitleStyle, decls, bodyDecls, baseSize)

                    Case "p"
                        If theme.BodyStyle Is Nothing Then theme.BodyStyle = WordStyleOf(theme.DefaultStyle, bodyDecls, baseSize)
                        Call ApplyWordStyleWithBase(theme.BodyStyle, decls, bodyDecls, baseSize)

                    Case "code"
                        If theme.CodeStyle Is Nothing Then theme.CodeStyle = WordStyleOf(theme.DefaultStyle, bodyDecls, baseSize)
                        Call ApplyWordStyleWithBase(theme.CodeStyle, decls, bodyDecls, baseSize)

                        Dim spanColor As String = ReadColor(decls, "background-color")

                        If spanColor IsNot Nothing Then
                            theme.CodeSpanBackColor = spanColor
                        End If

                    Case "pre"
                        If theme.CodeStyle Is Nothing Then theme.CodeStyle = WordStyleOf(theme.DefaultStyle, bodyDecls, baseSize)
                        Call ApplyWordStyleWithBase(theme.CodeStyle, decls, bodyDecls, baseSize)

                        Dim codeColor As String = theme.CodeBorderColor
                        Dim codeSize As Integer = theme.CodeBorderSize

                        Call ApplyBorder(decls, codeColor, codeSize)
                        theme.CodeBorderColor = codeColor
                        theme.CodeBorderSize = codeSize

                    Case "blockquote"
                        If theme.BlockquoteStyle Is Nothing Then theme.BlockquoteStyle = WordStyleOf(theme.DefaultStyle, bodyDecls, baseSize)
                        Call ApplyWordStyleWithBase(theme.BlockquoteStyle, decls, bodyDecls, baseSize)

                        Dim leftWidth As Integer = 0
                        Dim leftColor As String = Nothing

                        Call ReadSideBorder(decls, "left", leftColor, leftWidth)

                        If leftWidth > 0 Then theme.QuoteBorderSize = leftWidth
                        If Not String.IsNullOrEmpty(leftColor) Then theme.QuoteBorderColor = leftColor

                        Dim indent As Double

                        If TryPoints(decls, "padding-left", baseSize, indent) OrElse TryPoints(decls, "margin-left", baseSize, indent) Then
                            theme.QuoteIndent = CInt(System.Math.Round(indent * 20))
                        End If

                    Case "table"
                        If theme.Table Is Nothing Then theme.Table = New TableStyle()
                        Dim textStyle As WordStyle = EnsureTableText(theme, bodyDecls, baseSize)

                        Call ApplyWordStyle(textStyle, decls, baseSize)
                        Call ApplyTableBorders(theme.Table, decls, hasOuterTop)

                    Case "th"
                        If theme.Table Is Nothing Then theme.Table = New TableStyle()
                        Dim textStyle As WordStyle = EnsureTableText(theme, bodyDecls, baseSize)

                        Call ApplyWordStyle(textStyle, decls, baseSize)

                        Dim bg As String = ReadColor(decls, "background-color")

                        If bg IsNot Nothing Then theme.Table.HeaderBackColor = bg

                        Dim fg As String = ReadColor(decls, "color")

                        If fg IsNot Nothing Then theme.Table.HeaderForeColor = fg

                        Dim weight As String = Nothing

                        If decls.TryGetValue("font-weight", weight) Then
                            theme.Table.HeaderBold = IsBold(weight)
                        End If

                        Dim innerWidth As Integer = 0
                        Dim innerColor As String = Nothing

                        Call ReadSideBorder(decls, "bottom", innerColor, innerWidth)

                        If innerWidth > 0 Then theme.Table.ThreeLineInnerSize = innerWidth

                        Dim pad As Integer = ReadPadding(decls)

                        If pad > 0 Then theme.Table.CellPadding = pad
                        If HasNoneBorder(decls, "border") Then noInner = True
                        If HasNoneBorder(decls, "border-bottom") Then noInner = True

                    Case "td"
                        If theme.Table Is Nothing Then theme.Table = New TableStyle()
                        Dim textStyle As WordStyle = EnsureTableText(theme, bodyDecls, baseSize)

                        Call ApplyWordStyle(textStyle, decls, baseSize)

                        Dim pad As Integer = ReadPadding(decls)

                        If pad > 0 Then theme.Table.CellPadding = pad

                        If decls.ContainsKey("border") AndAlso HasNoneBorder(decls, "border") Then
                            noInner = True
                        End If
                        If decls.ContainsKey("border-style") AndAlso decls("border-style").ToLowerInvariant().Contains("none") Then
                            noInner = True
                        End If

                    Case "tr"
                        If theme.Table Is Nothing Then theme.Table = New TableStyle()
                        Dim bg As String = ReadColor(decls, "background-color")

                        If bg IsNot Nothing Then
                            theme.Table.AltRowBackColor = bg
                        End If

                    Case "caption", "figcaption"
                        If theme.CaptionStyle Is Nothing Then theme.CaptionStyle = WordStyleOf(theme.DefaultStyle, bodyDecls, baseSize)
                        Call ApplyWordStyleWithBase(theme.CaptionStyle, decls, bodyDecls, baseSize)

                    Case "hr"
                        Dim width As Integer = 0
                        Dim colorValue As String = Nothing

                        Call ReadSideBorder(decls, "top", colorValue, width)

                        If width > 0 Then theme.HrSize = width
                        If Not String.IsNullOrEmpty(colorValue) Then theme.HrColor = colorValue

                    Case "a"
                        Dim colorValue As String = ReadColor(decls, "color")

                        If colorValue IsNot Nothing Then theme.LinkColor = colorValue

                    Case ".reference"
                        If theme.ReferenceStyle Is Nothing Then theme.ReferenceStyle = WordStyleOf(theme.DefaultStyle, bodyDecls, baseSize)
                        Call ApplyWordStyleWithBase(theme.ReferenceStyle, decls, bodyDecls, baseSize)
                End Select
            Next

            theme.UseThreeLineTable = hasOuterTop AndAlso noInner

            Return theme
        End Function

        ''' <summary>元素的应用顺序：先基础元素，后派生元素（code → pre、table → th/td）。</summary>
        Private Function ApplyOrder() As String()
            Return {
                "h1", "h2", "h3", "h4", "h5", "h6", ".doc-title", "p",
                "code", "pre", "blockquote", "table", "th", "td", "tr",
                "caption", "figcaption", "hr", "a", ".reference"
            }
        End Function

        ' ====================================================================
        ' 顶层规则切分
        ' ====================================================================

        Private Function RemoveComments(css As String) As String
            Dim sb As New StringBuilder(css.Length)
            Dim i As Integer = 0

            While i < css.Length
                If i + 1 < css.Length AndAlso css(i) = "/"c AndAlso css(i + 1) = "*"c Then
                    Dim close As Integer = css.IndexOf("*/", i + 2, StringComparison.Ordinal)

                    If close < 0 Then
                        Exit While
                    End If

                    i = close + 2
                Else
                    Call sb.Append(css(i))
                    i += 1
                End If
            End While

            Return sb.ToString()
        End Function

        Private Sub SplitRules(css As String, rules As List(Of CssThemeRule), pages As List(Of String))
            Dim i As Integer = 0

            While i < css.Length
                While i < css.Length AndAlso Char.IsWhiteSpace(css(i))
                    i += 1
                End While

                If i >= css.Length Then
                    Exit While
                End If
                If css(i) = "}"c Then
                    i += 1
                    Continue While
                End If

                Dim brace As Integer = css.IndexOf("{"c, i)

                If brace < 0 Then
                    Exit While
                End If

                Dim prelude As String = css.Substring(i, brace - i).Trim()
                Dim close As Integer = FindMatchingBrace(css, brace)

                If close < 0 Then
                    Exit While
                End If

                Dim body As String = css.Substring(brace + 1, close - brace - 1)

                i = close + 1

                If prelude.StartsWith("@"c) Then
                    Dim lower As String = prelude.ToLowerInvariant()

                    If lower.StartsWith("@page") Then
                        Call pages.Add(body)
                    ElseIf lower.StartsWith("@media") Then
                        ' 报告文档按打印版式处理：只展开 print / all，丢弃 screen
                        If Not lower.Contains("screen") Then
                            Call SplitRules(body, rules, pages)
                        End If
                    End If
                Else
                    Call rules.Add(New CssThemeRule With {.Selector = prelude, .Body = body})
                End If
            End While
        End Sub

        Private Function FindMatchingBrace(css As String, brace As Integer) As Integer
            Dim depth As Integer = 0

            For i As Integer = brace To css.Length - 1
                Select Case css(i)
                    Case "{"c
                        depth += 1
                    Case "}"c
                        depth -= 1
                        If depth = 0 Then Return i
                End Select
            Next

            Return -1
        End Function

        ' ====================================================================
        ' 选择器归一化与声明合并
        ' ====================================================================

        Private Iterator Function NormalizeSelectors(selector As String) As IEnumerable(Of String)
            For Each part As String In selector.Split(","c)
                Dim text As String = part.Trim()

                If text.Length = 0 Then
                    Continue For
                End If

                Dim tokens As String() = text.Split(
                    New Char() {" "c, ControlChars.Tab, ">"c, "+"c, "~"c},
                    StringSplitOptions.RemoveEmptyEntries)

                If tokens.Length = 0 Then
                    Continue For
                End If

                Dim last As String = tokens(tokens.Length - 1).Trim()
                Dim pseudo As Integer = last.IndexOf(":"c)

                If pseudo >= 0 Then
                    last = last.Substring(0, pseudo)
                End If

                last = last.Trim()

                If last.Length = 0 OrElse last.StartsWith("["c) Then
                    Continue For
                End If

                Yield last.ToLowerInvariant()
            Next
        End Function

        Private Function MergeDeclarations(rules As List(Of CssThemeRule)) As Dictionary(Of String, Dictionary(Of String, String))
            Dim merged As New Dictionary(Of String, Dictionary(Of String, String))(StringComparer.OrdinalIgnoreCase)

            For Each rule As CssThemeRule In rules
                Dim decls As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)

                For Each prop In CssParser.GetProperty(rule.Body)
                    If Not String.IsNullOrEmpty(prop.key) Then
                        decls(prop.key) = prop.value
                    End If
                Next

                If decls.Count = 0 Then
                    Continue For
                End If

                For Each target As String In NormalizeSelectors(rule.Selector)
                    Dim d As Dictionary(Of String, String) = Nothing

                    If Not merged.TryGetValue(target, d) Then
                        d = New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
                        merged(target) = d
                    End If

                    For Each kv In decls
                        d(kv.Key) = kv.Value
                    Next
                Next
            Next

            Return merged
        End Function

        Private Function RuleOf(table As Dictionary(Of String, Dictionary(Of String, String)),
                               target As String) As Dictionary(Of String, String)
            Dim decls As Dictionary(Of String, String) = Nothing

            If table.TryGetValue(target, decls) Then
                Return decls
            Else
                Return Nothing
            End If
        End Function

        ' ====================================================================
        ' 样式应用
        ' ====================================================================

        Private Function EnsureHeading(theme As ReportTheme, level As Integer) As WordStyle
            If theme.HeadingStyles Is Nothing OrElse theme.HeadingStyles.Length < 6 Then
                Dim arr(5) As WordStyle

                If theme.HeadingStyles IsNot Nothing Then
                    Call Array.Copy(theme.HeadingStyles, arr, System.Math.Min(6, theme.HeadingStyles.Length))
                End If

                theme.HeadingStyles = arr
            End If
            If theme.HeadingStyles(level) Is Nothing Then
                theme.HeadingStyles(level) = New WordStyle()
            End If

            Return theme.HeadingStyles(level)
        End Function

        Private Function EnsureTableText(theme As ReportTheme, bodyDecls As Dictionary(Of String, String), baseSize As Double) As WordStyle
            If theme.TableTextStyle Is Nothing Then
                theme.TableTextStyle = WordStyleOf(theme.BodyStyle, bodyDecls, baseSize)
            End If

            Return theme.TableTextStyle
        End Function

        Private Function WordStyleOf(template As WordStyle, bodyDecls As Dictionary(Of String, String), baseSize As Double) As WordStyle
            Dim style As WordStyle = If(template Is Nothing, New WordStyle(), template.Clone())

            Call ApplyWordStyle(style, bodyDecls, baseSize)

            Return style
        End Function

        Private Sub ApplyWordStyleWithBase(style As WordStyle, decls As Dictionary(Of String, String),
                                          bodyDecls As Dictionary(Of String, String), baseSize As Double)
            Call ApplyWordStyle(style, bodyDecls, baseSize)
            Call ApplyWordStyle(style, decls, baseSize)
        End Sub

        Private Sub ApplyWordStyle(style As WordStyle, decls As Dictionary(Of String, String), baseSize As Double)
            If style Is Nothing OrElse decls Is Nothing Then
                Return
            End If

            For Each kv In decls
                Dim value As String = kv.Value

                If String.IsNullOrEmpty(value) Then
                    Continue For
                End If

                Select Case kv.Key
                    Case "font-family"
                        Call ApplyFonts(style, value)

                    Case "font-size"
                        Dim pt As Double

                        If TryToPoints(value, If(baseSize > 0, baseSize, 11), pt) AndAlso pt > 0 Then
                            style.Size = pt
                        End If

                    Case "font-weight"
                        style.Bold = IsBold(value)

                    Case "font-style"
                        Dim lower As String = value.ToLowerInvariant()
                        style.Italic = lower.Contains("italic") OrElse lower.Contains("oblique")

                    Case "text-decoration", "text-decoration-line"
                        style.Underline = value.ToLowerInvariant().Contains("underline")

                    Case "color"
                        Dim colorValue As String = Nothing

                        If ParseColor(value, colorValue) AndAlso Not String.IsNullOrEmpty(colorValue) Then
                            style.ForeColor = colorValue
                        End If

                    Case "background-color", "background"
                        Dim colorValue As String = Nothing

                        If ParseColor(value, colorValue) Then
                            style.BackColor = colorValue
                        End If

                    Case "text-align"
                        style.Alignment = NormalizeAlign(value, style.Alignment)

                    Case "line-height"
                        Dim spacing As Double

                        If TryLineSpacing(value, style.Size, spacing) Then
                            style.LineSpacing = spacing
                        End If

                    Case "margin-top"
                        Dim pt As Double

                        If TryToPoints(value, style.Size, pt) Then style.SpaceBefore = pt

                    Case "margin-bottom"
                        Dim pt As Double

                        If TryToPoints(value, style.Size, pt) Then style.SpaceAfter = pt

                    Case "margin"
                        Dim box As Double() = ParseBox(value, style.Size)

                        If box IsNot Nothing Then
                            style.SpaceBefore = box(0)
                            style.SpaceAfter = box(2)
                        End If

                    Case "text-indent"
                        Dim pt As Double

                        If TryToPoints(value, style.Size, pt) Then
                            style.FirstLineIndent = System.Math.Max(0, pt)
                        End If
                End Select
            Next
        End Sub

        Private Sub ApplyFonts(style As WordStyle, value As String)
            Dim names As New List(Of String)

            For Each part As String In value.Split(","c)
                Dim name As String = part.Trim().Trim(""""c, "'"c).Trim()

                If name.Length > 0 Then
                    Call names.Add(name)
                End If
            Next

            Dim latin As String = Nothing
            Dim eastAsians As String = Nothing

            For Each name As String In names
                If IsGenericFamily(name) Then
                    Continue For
                End If
                If latin Is Nothing Then
                    latin = name
                End If
                If eastAsians Is Nothing AndAlso IsEastAsianFamily(name) Then
                    eastAsians = name
                End If
            Next

            If latin IsNot Nothing Then
                style.FontName = latin
            End If
            If eastAsians IsNot Nothing Then
                style.FontNameEastAsia = eastAsians
            ElseIf latin IsNot Nothing AndAlso eastAsians Is Nothing Then
                style.FontNameEastAsia = latin
            End If
        End Sub

        ' ====================================================================
        ' 表格 / 边框
        ' ====================================================================

        Private Sub ApplyTableBorders(table As TableStyle, decls As Dictionary(Of String, String), ByRef hasOuterTop As Boolean)
            For Each kv In decls
                Dim value As String = kv.Value
                Dim width As Integer = 0
                Dim colorValue As String = Nothing

                Select Case kv.Key
                    Case "border-color"
                        Dim c As String = Nothing

                        If ParseColor(value, c) AndAlso Not String.IsNullOrEmpty(c) Then table.BorderColor = c

                    Case "border-width"
                        Dim w As Integer = ToEighths(value)

                        If w > 0 Then table.BorderSize = w

                    Case "border"
                        Call ReadBorder(value, colorValue, width)

                        If width > 0 Then table.BorderSize = width
                        If Not String.IsNullOrEmpty(colorValue) Then table.BorderColor = colorValue

                    Case "border-top"
                        Call ReadBorder(value, colorValue, width)

                        If width > 0 Then
                            table.ThreeLineOuterSize = width
                            hasOuterTop = True
                        End If
                        If Not String.IsNullOrEmpty(colorValue) Then table.BorderColor = colorValue

                    Case "border-top-width"
                        width = ToEighths(value)

                        If width > 0 Then
                            table.ThreeLineOuterSize = width
                            hasOuterTop = True
                        End If

                    Case "border-bottom"
                        Call ReadBorder(value, colorValue, width)

                        If width > 0 Then hasOuterTop = True
                        If Not String.IsNullOrEmpty(colorValue) Then table.BorderColor = colorValue

                    Case "border-bottom-width"
                        If ToEighths(value) > 0 Then hasOuterTop = True
                End Select
            Next
        End Sub

        ''' <summary>读取某一条边的边框（<c>border-left</c> / <c>border-top</c> 等）。</summary>
        Private Sub ReadSideBorder(decls As Dictionary(Of String, String), side As String,
                                   ByRef colorValue As String, ByRef eighths As Integer)
            Dim value As String = Nothing

            If decls.TryGetValue("border-" & side & "-width", value) Then
                eighths = ToEighths(value)
            End If
            If decls.TryGetValue("border-" & side & "-color", value) Then
                Dim c As String = Nothing

                If ParseColor(value, c) AndAlso Not String.IsNullOrEmpty(c) Then colorValue = c
            End If
            If decls.TryGetValue("border-" & side, value) Then
                Dim c2 As String = Nothing
                Dim w As Integer = 0

                Call ReadBorder(value, c2, w)
                If w > 0 Then eighths = w
                If Not String.IsNullOrEmpty(c2) Then colorValue = c2
            End If
        End Sub

        Private Sub ApplyBorder(decls As Dictionary(Of String, String), ByRef colorValue As String, ByRef eighths As Integer)
            Dim value As String = Nothing

            If decls.TryGetValue("border-width", value) Then
                Dim w As Integer = ToEighths(value)

                If w > 0 Then eighths = w
            End If
            If decls.TryGetValue("border-color", value) Then
                Dim c As String = Nothing

                If ParseColor(value, c) AndAlso Not String.IsNullOrEmpty(c) Then colorValue = c
            End If
            If decls.TryGetValue("border", value) Then
                Dim c2 As String = Nothing
                Dim w As Integer = 0

                Call ReadBorder(value, c2, w)
                If w > 0 Then eighths = w
                If Not String.IsNullOrEmpty(c2) Then colorValue = c2
            End If
            If HasNoneBorder(decls, "border") Then
                eighths = 0
                colorValue = ""
            End If
        End Sub

        Private Sub ReadBorder(value As String, ByRef colorValue As String, ByRef eighths As Integer)
            For Each token As String In SplitTokens(value)
                Dim lower As String = token.ToLowerInvariant()

                If lower = "none" OrElse lower = "hidden" Then
                    eighths = 0
                    Continue For
                End If

                Dim c As String = Nothing

                If ParseColor(token, c) Then
                    colorValue = c
                    Continue For
                End If

                Dim w As Integer = ToEighths(token)

                If w > 0 Then
                    eighths = w
                ElseIf token = "0" Then
                    eighths = 0
                End If
            Next
        End Sub

        Private Function ReadPadding(decls As Dictionary(Of String, String)) As Integer
            Dim value As String = Nothing
            Dim pt As Double = 0

            If decls.TryGetValue("padding", value) AndAlso TryToPoints(SplitTokens(value)(0), 0, pt) Then
                Return CInt(System.Math.Round(System.Math.Max(0, pt * 20)))
            End If
            If decls.TryGetValue("padding-top", value) AndAlso TryToPoints(value, 0, pt) Then
                Return CInt(System.Math.Round(System.Math.Max(0, pt * 20)))
            End If

            Return 0
        End Function

        Private Function HasNoneBorder(decls As Dictionary(Of String, String), name As String) As Boolean
            Dim value As String = Nothing

            If Not decls.TryGetValue(name, value) Then
                Return False
            End If

            Dim lower As String = value.ToLowerInvariant()

            Return lower.Contains("none") OrElse
                   lower.Contains("hidden") OrElse
                   SplitTokens(value).All(Function(t) t.Trim() = "0" OrElse t.Trim() = "0px" OrElse t.Trim() = "0pt")
        End Function

        ' ====================================================================
        ' 页面
        ' ====================================================================

        Private Sub ApplyPages(theme As ReportTheme, pages As List(Of String))
            For Each body As String In pages
                Dim decls As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)

                For Each prop In CssParser.GetProperty(body)
                    If Not String.IsNullOrEmpty(prop.key) Then
                        decls(prop.key) = prop.value
                    End If
                Next

                For Each kv In decls
                    Select Case kv.Key
                        Case "size"
                            Call ApplyPageSize(theme, kv.Value)

                        Case "margin"
                            Dim box As Double() = ParseBox(kv.Value, 0)

                            If box IsNot Nothing Then
                                theme.MarginTop = CInt(System.Math.Round(box(0) * 20))
                                theme.MarginRight = CInt(System.Math.Round(box(1) * 20))
                                theme.MarginBottom = CInt(System.Math.Round(box(2) * 20))
                                theme.MarginLeft = CInt(System.Math.Round(box(3) * 20))
                            End If

                        Case "margin-top"
                            Call ApplyMargin(theme, kv.Value, Sub(v) theme.MarginTop = v)

                        Case "margin-right"
                            Call ApplyMargin(theme, kv.Value, Sub(v) theme.MarginRight = v)

                        Case "margin-bottom"
                            Call ApplyMargin(theme, kv.Value, Sub(v) theme.MarginBottom = v)

                        Case "margin-left"
                            Call ApplyMargin(theme, kv.Value, Sub(v) theme.MarginLeft = v)
                    End Select
                Next
            Next
        End Sub

        Private Sub ApplyMargin(theme As ReportTheme, value As String, setter As Action(Of Integer))
            Dim pt As Double

            If TryToPoints(value, 0, pt) Then
                setter(CInt(System.Math.Round(System.Math.Max(0, pt * 20))))
            End If
        End Sub

        Private Sub ApplyPageSize(theme As ReportTheme, value As String)
            Dim tokens As String() = SplitTokens(value)
            Dim landscape As Boolean = value.ToLowerInvariant().Contains("landscape")

            If tokens.Length = 1 Then
                Select Case tokens(0).ToLowerInvariant()
                    Case "a4"
                        theme.PageWidth = 11906
                        theme.PageHeight = 16838
                    Case "letter", "us-letter"
                        theme.PageWidth = 12240
                        theme.PageHeight = 15840
                    Case "legal"
                        theme.PageWidth = 12240
                        theme.PageHeight = 20160
                End Select
                Return
            End If

            Dim width As Double = 0
            Dim height As Double = 0

            If TryToPoints(tokens(0), 0, width) AndAlso TryToPoints(tokens(1), 0, height) Then
                If landscape AndAlso width < height Then
                    Dim swap As Double = width
                    width = height
                    height = swap
                End If

                theme.PageWidth = CInt(System.Math.Round(width * 20))
                theme.PageHeight = CInt(System.Math.Round(height * 20))
            End If
        End Sub

        ' ====================================================================
        ' 数值 / 颜色换算
        ' ====================================================================

        Private Function TryPoints(decls As Dictionary(Of String, String), name As String, baseSize As Double, ByRef pt As Double) As Boolean
            Dim value As String = Nothing

            If decls IsNot Nothing AndAlso decls.TryGetValue(name, value) Then
                Return TryToPoints(value, baseSize, pt)
            End If

            Return False
        End Function

        Private Function TryToPoints(value As String, emBase As Double, ByRef pt As Double) As Boolean
            Dim text As String = If(value, "").Trim().ToLowerInvariant()

            If text.Length = 0 Then
                Return False
            End If
            If text = "0" Then
                pt = 0
                Return True
            End If
            If text.EndsWith("%") Then
                Dim percent As Double

                If Double.TryParse(text.Substring(0, text.Length - 1), NumberStyles.Float, CultureInfo.InvariantCulture, percent) Then
                    pt = percent / 100 * If(emBase > 0, emBase, 11)
                    Return True
                End If

                Return False
            End If

            Dim number As Double = 0
            Dim unit As String = ""

            If Not TrySplitNumber(text, number, unit) Then
                Return False
            End If

            Select Case unit
                Case "", "pt"
                    pt = number
                Case "px"
                    pt = number * 0.75
                Case "mm"
                    pt = number * 72 / 25.4
                Case "cm"
                    pt = number * 72 / 2.54
                Case "in"
                    pt = number * 72
                Case "pc"
                    pt = number * 12
                Case "em", "rem"
                    pt = number * If(emBase > 0, emBase, 11)
                Case "ex"
                    pt = number * If(emBase > 0, emBase, 11) / 2
                Case Else
                    Return False
            End Select

            Return True
        End Function

        Private Function TrySplitNumber(text As String, ByRef number As Double, ByRef unit As String) As Boolean
            Dim i As Integer = 0

            While i < text.Length AndAlso (Char.IsDigit(text(i)) OrElse text(i) = "."c OrElse text(i) = "-"c OrElse text(i) = "+"c)
                i += 1
            End While

            Dim numberText As String = text.Substring(0, i)

            unit = text.Substring(i).Trim()

            Return Double.TryParse(numberText, NumberStyles.Float, CultureInfo.InvariantCulture, number)
        End Function

        Private Function ToEighths(value As String) As Integer
            Dim text As String = If(value, "").Trim().ToLowerInvariant()

            If text = "none" OrElse text = "hidden" Then
                Return 0
            End If

            Dim pt As Double

            If Not TryToPoints(text, 0, pt) Then
                Return 0
            End If

            Return CInt(System.Math.Round(System.Math.Max(0, pt * 8)))
        End Function

        Private Function ParseBox(value As String, emBase As Double) As Double()
            Dim tokens As String() = SplitTokens(value)
            Dim values As New List(Of Double)

            For Each token As String In tokens
                Dim pt As Double

                If Not TryToPoints(token, emBase, pt) Then
                    Return Nothing
                End If

                Call values.Add(pt)
            Next

            Select Case values.Count
                Case 0
                    Return Nothing
                Case 1
                    Return {values(0), values(0), values(0), values(0)}
                Case 2
                    Return {values(0), values(1), values(0), values(1)}
                Case 3
                    Return {values(0), values(1), values(2), values(1)}
                Case Else
                    Return {values(0), values(1), values(2), values(3)}
            End Select
        End Function

        Private Function TryLineSpacing(value As String, size As Double, ByRef spacing As Double) As Boolean
            Dim text As String = value.Trim().ToLowerInvariant()

            If text.EndsWith("%") Then
                Dim percent As Double

                If Double.TryParse(text.Substring(0, text.Length - 1), NumberStyles.Float, CultureInfo.InvariantCulture, percent) Then
                    spacing = percent / 100
                    Return True
                End If

                Return False
            End If

            Dim number As Double = 0
            Dim unit As String = ""

            If Not TrySplitNumber(text, number, unit) Then
                Return False
            End If

            If unit = "" Then
                spacing = number
                Return spacing > 0
            End If

            Dim pt As Double

            If TryToPoints(text, size, pt) AndAlso size > 0 Then
                spacing = pt / size
                Return spacing > 0
            End If

            Return False
        End Function

        Private Function ReadColor(decls As Dictionary(Of String, String), name As String) As String
            Dim value As String = Nothing
            Dim colorValue As String = Nothing

            If decls.TryGetValue(name, value) AndAlso ParseColor(value, colorValue) Then
                Return colorValue
            End If

            Return Nothing
        End Function

        Private Function ParseColor(value As String, ByRef result As String) As Boolean
            Dim text As String = If(value, "").Trim()
            Dim lower As String = text.ToLowerInvariant()

            If text.Length = 0 Then
                Return False
            End If
            If lower = "transparent" OrElse lower = "none" OrElse lower = "inherit" OrElse lower = "initial" Then
                result = ""
                Return True
            End If
            If text.StartsWith("#"c) Then
                Dim hex As String = text.Substring(1).TrimStart("#"c)

                If hex.Length = 3 Then
                    hex = hex(0) & hex(0) & hex(1) & hex(1) & hex(2) & hex(2)
                End If
                If hex.Length >= 6 Then
                    result = hex.Substring(0, 6).ToUpperInvariant()
                    Return True
                End If

                Return False
            End If
            If lower.StartsWith("rgb") Then
                Dim open As Integer = text.IndexOf("("c)
                Dim close As Integer = text.IndexOf(")"c)

                If open >= 0 AndAlso close > open Then
                    Dim parts As String() = text.Substring(open + 1, close - open - 1).Split(","c)

                    If parts.Length >= 3 Then
                        Dim rgb(2) As Integer

                        For i As Integer = 0 To 2
                            Dim part As String = parts(i).Trim()
                            Dim percent As Boolean = part.EndsWith("%")

                            If percent Then part = part.Substring(0, part.Length - 1)

                            Dim n As Double

                            If Not Double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, n) Then
                                Return False
                            End If
                            If percent Then n = n * 2.55

                            rgb(i) = CInt(System.Math.Round(System.Math.Max(0, System.Math.Min(255, n))))
                        Next

                        result = rgb(0).ToString("X2") & rgb(1).ToString("X2") & rgb(2).ToString("X2")
                        Return True
                    End If
                End If

                Return False
            End If

            Dim named As String = Nothing

            If NamedColors.TryGetValue(text, named) Then
                result = named
                Return True
            End If

            Return False
        End Function

        Private Function NormalizeAlign(value As String, fallback As String) As String
            Select Case value.Trim().ToLowerInvariant()
                Case "left", "start"
                    Return "left"
                Case "right", "end"
                    Return "right"
                Case "center"
                    Return "center"
                Case "justify"
                    Return "justify"
                Case Else
                    Return fallback
            End Select
        End Function

        Private Function IsBold(value As String) As Boolean
            Dim text As String = value.Trim().ToLowerInvariant()

            If text = "bold" OrElse text = "bolder" Then
                Return True
            End If
            If text = "normal" OrElse text = "lighter" Then
                Return False
            End If

            Dim weight As Double

            If Double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, weight) Then
                Return weight >= 600
            End If

            Return False
        End Function

        Private Function IsPageBreak(decls As Dictionary(Of String, String)) As Boolean
            Dim value As String = Nothing

            If decls.TryGetValue("break-before", value) OrElse decls.TryGetValue("page-break-before", value) Then
                Return value.Trim().ToLowerInvariant() = "page" OrElse value.Trim().ToLowerInvariant() = "always"
            End If

            Return False
        End Function

        Private Function SplitTokens(value As String) As String()
            Return If(value, "").Split(
                New Char() {" "c, ControlChars.Tab, ControlChars.Cr, ControlChars.Lf},
                StringSplitOptions.RemoveEmptyEntries)
        End Function

        Private Function IsGenericFamily(name As String) As Boolean
            Select Case name.Trim().ToLowerInvariant()
                Case "serif", "sans-serif", "monospace", "cursive", "fantasy", "system-ui", "ui-monospace"
                    Return True
                Case Else
                    Return False
            End Select
        End Function

        Private Function IsEastAsianFamily(name As String) As Boolean
            Select Case name.Trim().ToLowerInvariant()
                Case "simsun", "宋体", "songti sc", "simhei", "黑体", "heiti sc",
                     "microsoft yahei", "微软雅黑", "yahei", "kaiti", "楷体",
                     "fangsong", "仿宋", "noto sans sc", "noto serif sc",
                     "source han sans", "source han serif", "pingfang sc",
                     "nsimsun", "新宋体", "mingliu", "细明体"
                    Return True
                Case Else
                    Return False
            End Select
        End Function

        Private ReadOnly NamedColors As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {
            {"black", "000000"},
            {"white", "FFFFFF"},
            {"red", "FF0000"},
            {"green", "008000"},
            {"lime", "00FF00"},
            {"blue", "0000FF"},
            {"navy", "000080"},
            {"yellow", "FFFF00"},
            {"cyan", "00FFFF"},
            {"aqua", "00FFFF"},
            {"magenta", "FF00FF"},
            {"fuchsia", "FF00FF"},
            {"gray", "808080"},
            {"grey", "808080"},
            {"silver", "C0C0C0"},
            {"maroon", "800000"},
            {"olive", "808000"},
            {"teal", "008080"},
            {"purple", "800080"},
            {"orange", "FFA500"},
            {"brown", "A52A2A"},
            {"pink", "FFC0CB"},
            {"darkgray", "A9A9A9"},
            {"darkgrey", "A9A9A9"},
            {"lightgray", "D3D3D3"},
            {"lightgrey", "D3D3D3"}
        }

    End Module
End Namespace
