---
name: scibasic-report-rendering
description: Generate report documents from the sciBASIC# / GCModeller markdown content-block model (ApplicationServices.Report.Block) in VB.NET. This skill should be used when a task involves constructing a Block array and rendering it through ReportRender implementations to markdown, plain text, HTML, DOCX, PDF, RTF or XPS/OXPS (TextRender, PlainTextRender, HtmlRender, WordRender, PdfRender, RtfRender, XpsRender), styling with ReportTheme / WordStyle / TableStyle / ThesisFormatting / CssReportTheme, feeding blocks from MarkdownBlockParser.Parse or JsonReport.Parse, or using the shared IDocumentWriter fluent API (WordDocument, PdfDocument, RtfDocument, XpsDocument). Trigger on Imports Microsoft.VisualBasic.ApplicationServices.Report, Block / ReportRender / IDocumentWriter, or calls to Render / WriteBlocks / Generate / Save / ToHtml / ToMarkdown / ToPlainText.
---

# sciBASIC# Report Document Rendering

## Overview

The core runtime project `Microsoft.VisualBasic.Core\src\Core.vbproj` (root namespace `Microsoft.VisualBasic`, assembly `Microsoft.VisualBasic.Runtime`) defines a format-neutral markdown content model `ApplicationServices.Report.Block` (`Microsoft.VisualBasic.ApplicationServices.Report.Block`, `Block.vb`) and the abstract renderer `ReportRender` (`ReportRender.vb`). A report is an `IEnumerable(Of Block)`; each format renderer consumes that same sequence.

| Output | Entry type | Base class | Result | Package / namespace |
|---|---|---|---|---|
| Markdown | `TextRender` | `TextReportRender` → `ReportRender` | `Output` string | Core, `Microsoft.VisualBasic.ApplicationServices.Report` |
| Plain text | `PlainTextRender` | `TextReportRender` | `Output` string | Core, same namespace |
| HTML | `HtmlRender` | `TextReportRender` | `Output` string (`title`, `Style As ReportTheme`) | Core, same namespace |
| DOCX | `WordRender` | `ReportRender` | `Save(path)` `.docx` | `mime\applicationvnd.openxmlformats-officedocument.wordprocessingml.document\docx\WordDocument.vbproj`, `Microsoft.VisualBasic.MIME.Office.WordDocument` |
| PDF | `PdfRender` | `ReportRender` | `Save(path)` `.pdf` | `mime\application%pdf\Pdf.NET5.vbproj`, `Microsoft.VisualBasic.MIME.application.pdf` |
| RTF | `RtfRender` | `TextReportRender` | `Output` RTF text + `Save(path)` `.rtf` | `mime\application%rtf\RTF.vbproj`, `Microsoft.VisualBasic.MIME.RTF` |
| XPS / OXPS | `XpsRender` | `ReportRender` | `Save(path)` `.xps` / `.oxps` | `mime\OXPS\OXPS.vbproj`, `Microsoft.VisualBasic.MIME.OpenXPS` |

Two layers exist and share the same `Block` model:

1. **Renderer layer** (`ReportRender` subclasses) — feed a `Block` sequence, set high-level options (`DocumentTitle`, `TableOfContents`, `CssTheme`, metadata), call `Render` then `Save` (or read `Output`).
2. **Writer layer** (`IDocumentWriter` in `IDocumentWriter.vb`) — fluent, procedural document construction (`H1`, `Paragraph`, `Table`, `Image`, `WriteBlocks`, `Save`). Implemented by `WordDocument`, `PdfDocument` and `RtfDocument`; `XpsDocument` exposes a compatible fluent API but is **not** declared `Implements IDocumentWriter`.

The core text renderers (`TextRender`, `HtmlRender`, `PlainTextRender`) produce an in-memory string: their `ReportRender.Render` **clears the buffer on each call**. Document renderers (`WordRender`, `PdfRender`, `RtfRender`, `XpsRender`) initialize document metadata/theme/title/TOC once on first use and **append** material on subsequent `Render` calls before a final `Save`.

## Choosing an Entry Point (Decision Tree)

1. **Need a `Block` sequence?** Build `New Block With {...}` manually, or parse markdown with `MarkdownBlockParser.Parse(markdown)`, or parse LLM JSON with `JsonReport.Parse(json)`. See `references/block-model.md`.
2. **Only need a text string (markdown, plain text, HTML or RTF markup)?**
   - Markdown → `blocks.ToMarkdown()` or `New TextRender`.
   - Plain text (tags/markers stripped) → `blocks.ToPlainText()` or `New PlainTextRender`.
   - HTML → `blocks.ToHtml(title:=..., style:=...)` or `New HtmlRender` + `Output`.
   - RTF text → `New RtfRender` + `Output` (or `Save`).
   See `references/text-renderers.md`.
3. **Need a binary/print report file (DOCX, PDF, XPS/OXPS)?** Use `WordRender`, `PdfRender`, `XpsRender` with `Render` + `Save`, or the one-shot shared `Generate` method. See `references/binary-renderers.md`.
4. **Need the same content in several formats with one visual style?** Build one `Block()` array and one shared `ReportTheme` (for example from `ThesisFormatting.ToReportTheme()` or `CssReportTheme.LoadFile`), then feed it to each renderer:
   - `HtmlRender.Style = theme` (only `theme.Css` is emitted),
   - `WordRender.CssTheme = theme` (or `WordRender.Theme = New ThesisFormatting()`),
   - `PdfRender.CssTheme = theme`, `RtfRender.CssTheme = theme`, `XpsRender.CssTheme = theme`.
   See `references/themes-and-writers.md`.
5. **No `Block` model needed, or need page breaks, autofit tables, per-cell layouts, image captions, custom formula?** Program against `IDocumentWriter` (`WordDocument`, `PdfDocument`, `RtfDocument`) or the concrete `XpsDocument` fluent API. See `references/themes-and-writers.md`.
6. **Need a theme from external CSS or thesis formatting?** `CssReportTheme.Load/LoadFile(css)` returns `ReportTheme`; `ThesisFormatting.ToCss()` / `ToReportTheme()` bridge to/from `ReportTheme`. See `references/themes-and-writers.md`.

## Quick Start: Blocks → Markdown / HTML / Plain Text

```vbnet
Imports Microsoft.VisualBasic.ApplicationServices.Report

Dim blocks As Block() = {
    New Block With {.type = "heading", .level = 1, .content = "实验报告"},
    New Block With {.type = "paragraph", .content = "内容块可直接渲染为多种格式。"},
    New Block With {
        .type = "table",
        .headers = {"Name", "Value"},
        .alignments = {"left", "right"},
        .rows = {
            New String() {"a", "1"},
            New String() {"b", "2"}
        }
    },
    New Block With {.type = "code", .language = "vbnet", .content = "Dim x As Integer = 1"}
}

Dim markdown As String = blocks.ToMarkdown()
Dim plain As String = blocks.ToPlainText()
Dim html As String = blocks.ToHtml(title:="实验报告")
' or: Dim r As New HtmlRender With {.title = "实验报告"} : r.Render(blocks) : r.Output
```

## Quick Start: DOCX / PDF / XPS Reports

```vbnet
Imports Microsoft.VisualBasic.ApplicationServices.Report
Imports Microsoft.VisualBasic.MIME.Office.WordDocument   ' WordRender / ThesisFormatting
Imports Microsoft.VisualBasic.MIME.application.pdf       ' PdfRender
Imports Microsoft.VisualBasic.MIME.OpenXPS               ' XpsRender / XpsFlavor

Dim docx As New WordRender() With {
    .DocumentTitle = "2024 年度实验数据分析报告",
    .TableOfContents = True,
    .Author = "sciBASIC#"
}
Call docx.Render(blocks)
Call docx.Save("./report.docx")

Dim pdf As New PdfRender() With {
    .DocumentTitle = "2024 年度实验数据分析报告",
    .TableOfContents = True,
    .Author = "sciBASIC#"
}
Call pdf.Render(blocks)
Call pdf.Save("./report.pdf")

Dim xps As New XpsRender(XpsFlavor.Oxps) With {
    .DocumentTitle = "2024 年度实验数据分析报告",
    .TableOfContents = True,
    .EmbedFont = False
}
Call xps.Render(blocks)
Call xps.Save("./report.oxps")

' One-shot helpers:
Call WordRender.Generate(blocks, "./report.docx",
                         theme:=New ThesisFormatting(),
                         documentTitle:="实验数据分析报告")
Call PdfRender.Generate(blocks, "./report.pdf", "实验数据分析报告")
Call XpsRender.Generate(blocks, "./report.oxps", "实验数据分析报告", XpsFlavor.Oxps)
```

## Quick Start: RTF Report

```vbnet
Imports Microsoft.VisualBasic.ApplicationServices.Report
Imports Microsoft.VisualBasic.MIME.RTF

Dim rtf As New RtfRender() With {
    .DocumentTitle = "实验数据分析报告",
    .TableOfContents = True,
    .Author = "sciBASIC#"
}
Call rtf.Render(blocks)

Dim rtfText As String = rtf.Output    ' complete RTF 1.x document text (pure ASCII)
Call rtf.Save("./report.rtf")
```

## Quick Start: One Content, Five Formats, One CSS Theme

```vbnet
Imports Microsoft.VisualBasic.ApplicationServices.Report
Imports Microsoft.VisualBasic.MIME.Html.Language.CSS.Report  ' CssReportTheme
Imports Microsoft.VisualBasic.MIME.Office.WordDocument
Imports Microsoft.VisualBasic.MIME.application.pdf
Imports Microsoft.VisualBasic.MIME.RTF
Imports Microsoft.VisualBasic.MIME.OpenXPS

Dim theme As ReportTheme = CssReportTheme.LoadFile("thesis.css")

Dim word As New WordRender() With {.CssTheme = theme, .DocumentTitle = "样张"}
Call word.Render(blocks) : Call word.Save("out.docx")

Dim html As New HtmlRender With {.title = "样张", .Style = theme}
Call html.Render(blocks) : Call File.WriteAllText("out.html", html.Output)

Dim pdf As New PdfRender() With {.CssTheme = theme, .DocumentTitle = "样张"}
Call pdf.Render(blocks) : Call pdf.Save("out.pdf")

Dim rtf As New RtfRender() With {.CssTheme = theme, .DocumentTitle = "样张"}
Call rtf.Render(blocks) : Call rtf.Save("out.rtf")

Dim xps As New XpsRender() With {.CssTheme = theme, .DocumentTitle = "样张"}
Call xps.Render(blocks) : Call xps.Save("out.xps")
```

## Quick Start: Markdown or JSON Input → Blocks

```vbnet
Imports Microsoft.VisualBasic.ApplicationServices.Report
Imports Microsoft.VisualBasic.MIME.text.markdown          ' MarkdownBlockParser
Imports Microsoft.VisualBasic.MIME.application.json       ' JsonReport

Dim blocks1 As List(Of Block) = New MarkdownBlockParser().Parse(markdownSource)
Dim blocks2 As IEnumerable(Of Block) = JsonReport.Parse(llmJsonArray)
```

## Quick Start: Direct Fluent Writer (`IDocumentWriter`)

```vbnet
Imports Microsoft.VisualBasic.ApplicationServices.Report
Imports Microsoft.VisualBasic.MIME.Office.WordDocument

Dim writer As IDocumentWriter = New WordDocument(author:="sciBASIC", title:="Report")
Call writer.PageSetupA4().DocTitle("Report").Toc(3).H1("Results")
Call writer.Paragraph("Hello").Table({"Name", "Value"}, {{"a", "1"}, {"b", "2"}})
Call writer.Image("chart.png", caption:="图 1")
Call writer.Save("report.docx")
```

Swap `New WordDocument(...)` for `New PdfDocument(...)` or `New RtfDocument(...)` and the same code emits the other format.

## Development Workflow

1. Obtain or construct the `Block` sequence first; validate `type` values and required fields per block type (`references/block-model.md`).
2. Pick the renderer(s) from the decision tree. Add the matching `.vbproj` `ProjectReference` and `Imports` (`references/project-setup-and-testing.md`).
3. Decide whether to use a renderer (`ReportRender`) or a writer (`IDocumentWriter`). Prefer renderer + `Block` for content-driven reports; prefer writer for procedural documents with autofit tables, page breaks and captions.
4. Choose styling: `ReportTheme.CreateDefault()`/custom `ReportTheme`, `ThesisFormatting`, or `CssReportTheme.LoadFile`. Remember `WordRender.Theme` is `ThesisFormatting`, while `CssTheme` is `ReportTheme`; `HtmlRender.Style` is `ReportTheme` and only its `Css` string is used.
5. Set document-level options (`DocumentTitle`, `TableOfContents`, `TocMaxLevel`, `Author`/`Title`/`Subject`/`Description`/`Tags`; `Flavor`/`EmbedFont` for XPS).
6. Render and save. For text formats read `Output`; RTF also has `Save`.
7. Verify produced files: re-read text with format readers (`DocxTextReader`, `PDF.GetText`, `RtfTextReader`, `XpsTextReader`) and record console test results with `DebugAudit` per `references/project-setup-and-testing.md`.

When debugging report rendering, check these common failure points first:

- **Wrong `Imports` / ambiguous names**: each binary renderer lives in its own package namespace (`...Office.WordDocument`, `...application.pdf`, `...MIME.RTF`, `...MIME.OpenXPS`). The markdown package also defines `HtmlRender` / `TextRender` classes in `Microsoft.VisualBasic.MIME.text.markdown`; importing both namespaces makes simple names ambiguous — fully qualify or alias `Microsoft.VisualBasic.ApplicationServices.Report.HtmlRender`.
- **`Block.type` and field shapes**: `type` is matched case-insensitively and accepts aliases (`heading`/`h`, `paragraph`/`p`, `list`/`li`, `image`/`img`, `link`/`a`, `hr`/`horizontal-rule`/`horizontalrule`/`thematic-break`, `math`/`equation`/`tex`/`latex`, `tasklist`/`tasks`/`todo`, `footnote`/`note`, `deflist`/`definition`/`dl`, `html`/`raw`). Tables need jagged `rows As String()()`; heading `level` is clamped to 1–6.
- **`HtmlRender.Style` only emits CSS**: it uses `Style.Css` when non-empty, otherwise the built-in default CSS; structured `ReportTheme` fields are not consulted by `HtmlRender`. Use `theme.Css` / `CssReportTheme.Load` if you need the CSS text. `HtmlRender.title` defaults to `"data report"`.
- **`WordRender.Theme` is `ThesisFormatting`, not `ReportTheme`**: for a generic `ReportTheme` use `CssTheme` (applied after `Theme`, so it wins on overlapping fields). `PdfRender`/`RtfRender`/`XpsRender` only expose `CssTheme`.
- **Text renderers clear output each `Render` call**: call `Render` once with the full block sequence for `TextRender`/`HtmlRender`/`PlainTextRender`; concatenate the sequence beforehand if content arrives incrementally. In contrast, binary renderers and `RtfRender` append across calls to the same document.
- **Prelude is written once**: theme, `DocumentTitle`, `TableOfContents` are applied on the first `Render`, `Save`, or `Document` access and not re-applied; set these properties before rendering.
- **One-shot `Generate` argument order differs**: `WordRender.Generate(report, filePath, Optional theme As ThesisFormatting = Nothing, Optional documentTitle As String = "")` versus `PdfRender.Generate(report, filePath, Optional documentTitle As String = "")`, `RtfRender.Generate(...)` and `XpsRender.Generate(report, filePath, Optional documentTitle As String = "", Optional flavor As XpsFlavor = XpsFlavor.Oxps)`.
- **Images in binary formats require existing local files**: image `url` must be a readable path; missing files degrade to a `[图片: ...]` placeholder in `WriteBlock` (or are skipped with a warning by direct `PdfDocument.Image`). `alt` becomes the caption. HTML keeps `url` literally.
- **`ReportTheme` default constructor leaves `Table = Nothing`**: `ToCss()` dereferences `Table`; start from `ReportTheme.CreateDefault()` or assign `.Table = New TableStyle()` before calling `ToCss()`. Writers' `ApplyTheme` tolerate `Nothing` entries.
- **XPS packaging**: `XpsRender` defaults to `Flavor = XpsFlavor.Oxps` and `EmbedFont = True`; embedding a full CJK font produces multi-MB packages. Set `EmbedFont = False` or `FontFile` to control output, and keep the file extension consistent with `Flavor`.
- **`XpsDocument` is not `IDocumentWriter`**: assign `WordDocument`/`PdfDocument`/`RtfDocument` to `IDocumentWriter` variables; use `XpsDocument` directly.
- **Math and raw HTML differ by renderer**: HTML outputs `math` as `<div class="math">$$...$$</div>` and `html`/`raw` unescaped; TextRender passes raw content; PlainTextRender strips HTML tags; `WordDocument` treats MathML (`content` starting with `<`) as Word formula and otherwise code; PDF/RTF/XPS render math as a `latex` code block.
- **RTF text escaping**: `RtfRender.Output` / `RtfDocument.ToRtfText()` is complete RTF 1.x text with non-ASCII escaped as `\uN?`; write it with `Save`, not as plain UTF-8 text.

## Resources

### references/

| File | Contents |
|---|---|
| `block-model.md` | `Block` properties and defaults, all block types and aliases, a per-renderer behavior matrix, input parsers (`MarkdownBlockParser.Parse`, `JsonReport.Parse`), JSON schema notes. |
| `text-renderers.md` | `ReportRender` / `TextReportRender` hierarchy, `HtmlRender`, `TextRender`, `PlainTextRender`, `RtfRender` options/output, `RenderBlock`, extension methods `ToMarkdown` / `ToHtml` / `ToPlainText` / `ToMarkdownBlock`, per-block markup details. |
| `binary-renderers.md` | `WordRender`, `PdfRender`, `RtfRender`, `XpsRender` properties, constructors, rendering lifecycle (`EnsureDocument`), `Generate` overloads, format-specific options, block mapping differences, metadata, save behavior. |
| `themes-and-writers.md` | `ReportTheme`, `WordStyle`, `TableStyle`, `WordColors` fields/defaults/units, `ThesisFormatting`, `CssReportTheme`, theme application per format, `IDocumentWriter` full API and concrete writers (`WordDocument`, `PdfDocument`, `RtfDocument`, `XpsDocument`). |
| `project-setup-and-testing.md` | `.vbproj` project references and namespaces, minimal project snippets, output verification with `DocxTextReader` / `PDF.GetText` / `RtfTextReader` / `XpsTextReader`, `DebugAudit` console test-report rule. |

### assets/

| Path | Contents |
|---|---|
| `report-blocks.vb` | Reusable helper building a representative `Block()` array covering headings, paragraphs, code, quotes, lists, task lists, tables, images, math, footnotes and definition lists. |
| `render-all-formats.vb` | Console demo rendering one `Block()` array to markdown, plain text, HTML, DOCX, PDF, RTF and XPS/OXPS with a shared CSS theme. |
| `block-report-audit.vb` | Console test/audit program using `DebugAudit` to generate all formats, re-read them with each format reader and emit an audit report. |

Load a reference file with a search/read tool when its topic is needed; do not load all references up front.
