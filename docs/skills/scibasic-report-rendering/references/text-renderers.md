# Text-Format Renderers: Markdown, Plain Text, HTML and RTF

Sources: `Microsoft.VisualBasic.Core\src\ApplicationServices\Report\{ReportRender,TextReportRender,TextRender,PlainTextRender,HtmlRender,Extensions}.vb`, `mime\application%rtf\Writer\RtfRender.vb`. All core types are in namespace `Microsoft.VisualBasic.ApplicationServices.Report` (`Microsoft.VisualBasic.Core\src\Core.vbproj`).

## Renderer Hierarchy

```
ReportRender (abstract, MustOverride Sub Render(IEnumerable(Of Block)))
├── TextReportRender (abstract, Protected buffer As StringBuilder, Public ReadOnly Output As String)
│   ├── TextRender          (markdown text)
│   ├── PlainTextRender     (markers stripped)
│   ├── HtmlRender          (HTML document text)
│   └── RtfRender           (RTF 1.x text; in Microsoft.VisualBasic.MIME.RTF)
├── WordRender  (.docx; Microsoft.VisualBasic.MIME.Office.WordDocument)
├── PdfRender   (.pdf;  Microsoft.VisualBasic.MIME.application.pdf)
└── XpsRender   (.xps/.oxps; Microsoft.VisualBasic.MIME.OpenXPS)
```

- `ReportRender.Render(report As IEnumerable(Of Block))` is the single abstract member (`ReportRender.vb:10-18`).
- `TextReportRender` (`TextReportRender.vb:11-60`) holds a `StringBuilder` in `Protected ReadOnly buffer`, exposes `Public ReadOnly Property Output As String` (:22-26), and `AppendBlocks(parts)` (:33-48) which skips empty fragments and separates fragments with a blank line (`vbCrLf & vbCrLf`). It also provides `Protected Shared MinInt(a, b)` because `Microsoft.VisualBasic.Math` can shadow `System.Math`.
- Each of the three core subclasses (`TextRender`, `PlainTextRender`, `HtmlRender`) calls `buffer.Clear()` before rendering, so a second `Render` replaces the previous `Output` instead of appending. `RtfRender` is the exception: it appends to an underlying `RtfDocument` and refreshes `Output` (see below).

## Extension Methods (one-liners)

`Extensions.vb` (module `Extensions` in `Microsoft.VisualBasic.ApplicationServices.Report`, `<HideModuleName>`):

| Extension | Line | Equivalent | Result |
|---|---|---|---|
| `docBlocks.ToMarkdown()` | 8-13 | `New TextRender` + `Render` | markdown `String` |
| `docBlocks.ToHtml(Optional title As String = Nothing, Optional style As ReportTheme = Nothing)` | 16-23 | `New HtmlRender With {.title = title, .Style = style}` | HTML `String` |
| `docBlocks.ToPlainText()` | 32-37 | `New PlainTextRender` | plain `String` |
| `block.ToMarkdownBlock()` | 40-42 | `{block}.ToMarkdown` | markdown fragment for one block |

`ToHtml` with `style:=Nothing` uses the built-in default CSS; `style` must carry `Css` text to override it.

## `HtmlRender`

Source: `HtmlRender.vb:9-270`.

```vbnet
Public Class HtmlRender : Inherits TextReportRender
    Public Property title As String          ' <title>; defaults to "data report" when empty
    Public Property Style As ReportTheme     ' optional; only Style.Css is used
    Public Overrides Sub Render(report As IEnumerable(Of Block))
    Public Function RenderBlock(block As Block) As String
End Class
```

`Render` output structure (`HtmlRender.vb:25-60`):

```html
<!DOCTYPE html>
<html lang="en">
<head>
<meta charset="utf-8" />
<title>...</title>
<style>
...Style.Css if Style IsNot Nothing AndAlso Style.Css non-empty, else built-in default CSS...
</style>
</head>
<body>
...blocks rendered via RenderBlock and joined by AppendBlocks...
</body>
</html>
```

Key details:
- `Style` is used **only** when `Style.Css` is non-empty (`:35-37`). If `Style` is set but `Css` is empty, the built-in default CSS (`:38-49`) is emitted; structured fields (`HeadingStyles`, `BodyStyle`, …) are not consulted by `HtmlRender`. Populate `Css` via `ReportTheme.ToCss()`, `ThesisFormatting.ToCss()`, or `CssReportTheme.Load/LoadFile`.
- `title` defaults to `"data report"` (`:32`).
- Escaping: `HtmlEncode` (`:115-125`) escapes `& < > "` for text content, headings, code, list items, table cells, link/image text and attributes. `html`/`raw` blocks are emitted as-is (`:102-104`); `math` emits unescaped `$$...$$` inside `<div class="math">` (`:209-212`).
- Block rendering (`RenderBlock`, `:67-108` and helpers):
  - `heading`/`h`: `<hN>` with `level` clamped to 1–6.
  - `paragraph`/`p`: `<p>...</p>`.
  - `code`: `<pre><code class="language-...">...</code></pre>` (class omitted when `language` empty).
  - `list`/`li`: `<ul>` or `<ol>` with two-space indented `<li>` lines.
  - `blockquote`: splits `content` on CRLF/LF/CR and wraps every line as `<p>...</p>` inside `<blockquote>`.
  - `table`: `<table><thead>...` (only if `headers` non-empty), `<tbody>` rows; each `th`/`td` gets `style="text-align:left|center|right;"` from `alignments` when present (`AlignStyle`, `:133-144`). Rows are not padded or truncated to header column count.
  - `hr` aliases: `<hr />`.
  - `image`/`img`: `<img src="..." alt="..." [title="..."] />`; values come straight from `url`/`alt`/`title` (HTML-encoded).
  - `link`/`a`: `<a href="..." [title="..."]>alt</a>`; display text is `block.alt`.
  - `math`: `<div class="math">$$content$$</div>` — ready for KaTeX/MathJax scripts if you add them to the page.
  - `tasklist`: `<ul>`/`<ol>` with `class="task-list"`, each item `<input type="checkbox" [checked] disabled /> item`; `checked` missing/short means unchecked.
  - `footnote`: `<div class="footnote" id="fn-id">encoded content</div>`.
  - `deflist`: `<dl>` with paired `<dt>`/`<dd>` for `Min(terms.Length, definitions.Length)` pairs.
  - `html`/`raw`: raw `content`.
  - otherwise: `<p>`-wrapped encoded `content`.

## `TextRender` (Markdown)

Source: `TextRender.vb:10-198`.

```vbnet
Dim render As New TextRender
Call render.Render(blocks)
Dim md As String = render.Output
' or: Dim md As String = blocks.ToMarkdown()
```

`RenderBlock` (`:27-71`) produces:
- heading: `New String("#"c, level)` + `" "` + `content` (level clamped 1–6).
- paragraph/`html`/`raw`: `content` verbatim.
- code: ```` ```language\ncontent\n``` ```` (no fence language if `language` empty).
- list: ordered `i. item` starting at 1, or unordered `- item`.
- blockquote: split lines joined with `\n> `, prefixed with `> `.
- table: header row `| a | b |`, separator row from `alignments` (`:---` left, `:---:` center, `---:` right, `---` default/absent), then `| c | d |` rows.
- hr: `---`.
- image: `![alt](url)` or `![alt](url "title")`.
- link: `[alt](url)` or `[alt](url "title")`.
- math: if `language` empty → `$$\ncontent\n$$`, else fenced code with `language`.
- tasklist: `- [ ] item` / `- [x] item` (or `1. [ ] item` when `ordered=True`, numbering from 1).
- footnote: `[^id]: content`.
- deflist: `term` line followed by `: definition` line, for `Min(terms.Length, definitions.Length)` pairs.
- otherwise: `content`.

## `PlainTextRender`

Source: `PlainTextRender.vb:12-163`. For human-readable text with no markup markers:

```vbnet
Dim text As String = blocks.ToPlainText()
' or: New PlainTextRender + Render + Output
```

`RenderBlock` (`:32-66`):
- heading/paragraph/code/math/unknown: raw `content` (code keeps indentation; math loses `$$`).
- `html`/`raw`: regex strips `<[^>]*>` tags and trims (`StripTags`, `:71-77`); entities are not decoded.
- list: ordered `1. item`, unordered `• item` (U+2022).
- tasklist: `[ ] item` / `[x] item` with no bullet.
- blockquote: each line prefixed `> `.
- table: headers joined `" | "`, a rule line built from `---` cells joined `"-+-"`, rows joined `" | "`.
- hr: `----------`.
- image: `alt` if non-empty, else `url`.
- link: `url` if `alt` empty or equal to `url`; `alt (url)` otherwise; `alt` if `url` empty.
- footnote: `[id] content`.
- deflist: `term: definition` per pair.

## `RtfRender`

Source: `mime\application%rtf\Writer\RtfRender.vb` (`Microsoft.VisualBasic.MIME.RTF`, `RTF.vbproj`). Unlike `WordRender`, RTF is serialized as text, so `RtfRender` inherits `TextReportRender`.

```vbnet
Public Class RtfRender : Inherits TextReportRender
    Public Property DocumentTitle As String = ""
    Public Property CssTheme As ReportTheme
    Public Property TableOfContents As Boolean = False
    Public Property TocMaxLevel As Integer = 3
    Public Property Author As String = ""
    Public Property Title As String = ""
    Public Property Subject As String = ""
    Public Property Description As String = ""
    Public Property Tags As String() = {}
    Public Property Document As RtfDocument
    Public Sub New() / Sub New(doc As RtfDocument)
    Public Overrides Sub Render(report As IEnumerable(Of Block))
    Public Sub Save(filePath As String)
    Public Shared Function Generate(report, filePath, Optional documentTitle As String = "") As RtfDocument
End Class
```

- `Render` appends blocks to the underlying `RtfDocument` via `Document.WriteBlocks(report)`, then refreshes `Output` with `Document.ToRtfText()` (`RtfRender.vb:113-121, 161-164`). Unlike other text renders, repeated `Render` calls **append** to the same `RtfDocument`.
- `Output` is the complete RTF 1.x document text, pure ASCII: non-ASCII characters are escaped as `\uN?` by `RtfSerializer`.
- `Save(filePath)` refreshes `Output` and writes it with `RtfSerializer.SaveText`.
- Prelude (`CssTheme` via `ApplyTheme`, `DocumentTitle` via `DocTitle`, `TableOfContents` via `Toc(TocMaxLevel)`) runs once on first document access (`RtfRender.vb:137-158`).
- `Document` exposes the live `RtfDocument` (fluent methods, `ToRtfText()`, `Save()`).
- `RtfDocument` itself implements `IDocumentWriter`; see `themes-and-writers.md`.
