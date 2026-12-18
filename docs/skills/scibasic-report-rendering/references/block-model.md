# The `Block` Content Model and Input Parsers

Sources: `G:\GCModeller\src\runtime\sciBASIC#\Microsoft.VisualBasic.Core\src\ApplicationServices\Report\Block.vb`, `...\Report\ReportRender.vb`, `mime\text%markdown\MarkdownBlocks.vb`, `mime\application%json\JsonReport.vb`, `...\Report\LLMPrompt.md`.

## Type and Properties

`Block` is a flat DTO (`Block.vb:63`) in namespace `Microsoft.VisualBasic.ApplicationServices.Report` (`Namespace ApplicationServices.Report` under root namespace `Microsoft.VisualBasic`, `Block.vb:58`). All properties are public read/write with no validation; unused properties remain `Nothing`/default.

| Property | Type | Line | Used by | Meaning |
|---|---|---|---|---|
| `type` | `String` | 72 | all | block kind, matched case-insensitively; canonical lowercase names listed below |
| `level` | `Integer` | 77 | `heading` | heading level; renderers clamp/fallback to 1–6 |
| `content` | `String` | 82 | `heading`, `paragraph`, `code`, `blockquote`, `html`, `math`, `footnote` | text body |
| `language` | `String` | 87 | `code`, `math` | language code (`bash`, `vbnet`, `python`, `latex`…); optional |
| `ordered` | `Boolean` | 92 | `list`, `tasklist` | ordered vs unordered |
| `items` | `String()` | 97 | `list`, `tasklist` | item texts |
| `headers` | `String()` | 102 | `table` | header row cells |
| `alignments` | `String()` | 107 | `table` | per-column `"left"` / `"center"` / `"right"` (missing or unknown = default) |
| `rows` | `String()()` | 112 | `table` | jagged 2-D row data; each element is a `String()` of cells |
| `url` | `String` | 118 | `image`, `link` | image path/URL or link href |
| `alt` | `String` | 123 | `image`, `link` | image alt text / link display text |
| `title` | `String` | 128 | `image`, `link` | hover title (optional) |
| `checked` | `Boolean()` | 135 | `tasklist` | parallel to `items`; `Nothing` means all unchecked |
| `id` | `String` | 142 | `footnote` | footnote identifier (`[^id]: ...` / HTML `id="fn-id"`) |
| `terms` | `String()` | 149 | `deflist` | definition terms (`<dt>`) |
| `definitions` | `String()` | 155 | `deflist` | definitions (`<dd>`), parallel to `terms` |

### Type names and aliases

`type` is compared with `Strings.LCase`/`ToLower()` in renderers. Accepted names/aliases:

`heading`/`h`, `paragraph`/`p`, `code`, `list`/`li` (binary writers also accept `bulletedlist`/`orderedlist`), `blockquote` (PDF/RTF/XPS also accept `quote`), `table`, `hr`/`horizontal-rule`/`horizontalrule`/`thematic-break`, `image`/`img`, `link`/`a`, `math`/`equation`/`tex`/`latex` (Word/PDF/XPS also accept `mathml`), `tasklist`/`tasks`/`todo`, `footnote`/`note`, `deflist`/`definition`/`dl`, `html`/`raw`.

Unknown types fall back to `content` as a paragraph/text across renderers.

## Per-Renderer Behavior Matrix

Evidence: `HtmlRender.vb:67-108`, `TextRender.vb:27-71`, `PlainTextRender.vb:32-66`, `WordDocument.vb:1315-1375`, `PdfDocument.vb:487-575`, `RtfDocument.vb:547-615`, `XpsDocument.vb:520-602`.

| Block type | HTML (`HtmlRender`) | Markdown (`TextRender`) | Plain text (`PlainTextRender`) | DOCX / PDF / RTF / XPS |
|---|---|---|---|---|
| `heading` | `<hN>encoded</hN>`, level clamped 1–6 | `#`×level + space + content | content only | `Heading(level, content)` |
| `paragraph` | `<p>encoded</p>` | raw content | raw content | `Paragraph(content)` |
| `code` | `<pre><code class="language-X">encoded</code></pre>` | fenced block with optional language | raw content | `CodeBlock(content, language)` |
| `list` | `<ul>`/`<ol>` + `<li>encoded</li>` | `- item` or `1. item` | `• item` or `1. item` | `List(items, ordered)` |
| `blockquote` | `<blockquote>` with each line wrapped in `<p>` | each line prefixed `> ` | each line prefixed `> ` | `Blockquote(content)` |
| `table` | `<table>` with `thead`/`tbody`, per-column `text-align` style | pipe table with `:---`/`:---:`/`---:` separator | header ` \| ` line, `-+-` rule, rows joined ` \| ` | `Table(headers, rows, alignments)` |
| `hr` | `<hr />` | `---` | `----------` | `Hr()` |
| `image` | `<img src="url" alt="alt" [title] />` | `![alt](url "title")` | `alt` if non-empty else `url` | `Image(url, caption:=alt)`; missing local file becomes `[图片: ...]` placeholder (PDF direct API logs warning and skips) |
| `link` | `<a href="url" [title]>alt</a>` | `[alt](url "title")` | `alt (url)` / `url` / `alt` simplification | `Paragraph("[alt](url)")` |
| `math` | `<div class="math">$$content$$</div>` (unescaped LaTeX) | `$$\ncontent\n$$`, or fenced code if `language` set | `content` only | DOCX: MathML (`content` starts `<`) → `Formula`, else code block `latex`; PDF/RTF/XPS: code block `latex` |
| `tasklist` | `<ul class="task-list">` / `<ol ...>` + disabled checkbox | `- [ ]` / `- [x]` (or `1. [...]`) | `[ ] item` / `[x] item` | `TaskList(items, checked)` |
| `footnote` | `<div class="footnote" id="fn-id">encoded content</div>` | `[^id]: content` | `[id] content` | `Paragraph("[id] content")` |
| `deflist` | `<dl><dt>term</dt><dd>def</dd>...</dl>` (min count) | `term` line + `: def` line | `term: def` per pair | `DefinitionList(terms, definitions)` |
| `html` / `raw` | content output **as-is** (no encoding) | raw content | HTML tags stripped (`<[^>]*>`) and trimmed | `Paragraph(content)` |

## Constructing Blocks Manually

```vbnet
Imports Microsoft.VisualBasic.ApplicationServices.Report

Dim blocks As Block() = {
    New Block With {.type = "heading", .level = 1, .content = "第一章 绪论"},
    New Block With {.type = "paragraph", .content = "正文段落。"},
    New Block With {.type = "code", .language = "vbnet", .content = "Dim x As Integer = 1"},
    New Block With {.type = "blockquote", .content = "引用内容。"},
    New Block With {.type = "list", .ordered = True, .items = {"第一步", "第二步"}},
    New Block With {.type = "tasklist", .items = {"已完成", "未完成"}, .checked = {True, False}},
    New Block With {
        .type = "table",
        .headers = {"名称", "数值"},
        .alignments = {"left", "right"},
        .rows = {New String() {"alpha", "1"}, New String() {"beta", "2"}}
    },
    New Block With {.type = "image", .url = "./chart.png", .alt = "图 1 结果图"},
    New Block With {.type = "link", .url = "https://example.org", .alt = "example", .title = "提示"},
    New Block With {.type = "math", .content = "E = mc^2"},
    New Block With {.type = "footnote", .id = "1", .content = "脚注内容。"},
    New Block With {.type = "deflist", .terms = {"CPU"}, .definitions = {"中央处理器"}},
    New Block With {.type = "hr"},
    New Block With {.type = "html", .content = "<b>raw</b>"}
}
```

Notes:
- `rows` is a jagged array (`String()()`); a rectangular `String(,)` does **not** Convert to this property. Use `New String() {"a", "1"}` per row or LINQ projection.
- `checked` must align positionally with `items`; shorter arrays leave extra items unchecked.
- Tables with no rows are skipped by PDF/RTF/XPS block writers (`If blk.rows IsNot Nothing AndAlso blk.rows.Length > 0`).
- Image paths for DOCX/PDF/RTF/XPS must point to an existing local file (PNG/JPEG); HTML/Text output the URL verbatim.

## Input Parser: Markdown → `Block`

`MarkdownBlockParser` (`mime\text%markdown\MarkdownBlocks.vb:57`, project `markdown.NET5.vbproj`, namespace `Microsoft.VisualBasic.MIME.text.markdown`):

```vbnet
Imports Microsoft.VisualBasic.ApplicationServices.Report
Imports Microsoft.VisualBasic.MIME.text.markdown

Dim parser As New MarkdownBlockParser()
Dim blocks As List(Of Block) = parser.Parse(markdownText)   ' Parse(markdown As String) As List(Of Block)
```

- Entry `Parse` at `MarkdownBlocks.vb:69`; handles fenced code, `$$` math, ATX/setext headings, blockquotes, lists/task lists (flattened nesting), footnotes, definition lists, pipe tables, HR, raw HTML blocks, standalone images, links and paragraphs.
- Inline syntax (`* _ ~`, inline code, links, images) is reduced to **plain text** in `content`/`items`/cells (links keep display text, images keep alt). Embedded link/image markup is not preserved as separate blocks inside list items or paragraphs except whole-line image/link lines.
- Empty/null markdown returns an empty `List(Of Block)`.
- The markdown package separately defines `MarkdownRender` and its own `Render`/`HtmlRender`/`TextRender` classes for direct markdown → HTML transformation; do not confuse them with `ApplicationServices.Report.HtmlRender` / `TextRender`. If both namespaces are imported, qualify the report renderer or alias it.

## Input Parser: LLM JSON → `Block`

`JsonReport.Parse` (`mime\application%json\JsonReport.vb:65-67`, project `JSON-netcore5.vbproj`, namespace `Microsoft.VisualBasic.MIME.application.json`):

```vbnet
Imports Microsoft.VisualBasic.ApplicationServices.Report
Imports Microsoft.VisualBasic.MIME.application.json

Dim blocks As IEnumerable(Of Block) = JsonReport.Parse(jsonArrayString)
```

- Expects a lenient JSON array of objects; each object has `type` plus the fields above.
- Tables: `headers` (string vector), `alignments` (optional string vector), `rows` (array of arrays).
- Booleans (`ordered`, `checked`) and `level` are parsed from JSON strings/values via `AsString(...).ParseBoolean`/`ParseInteger`; unknown `type` becomes a `paragraph` with `content`.
- The full JSON prompt/schema is documented in `Microsoft.VisualBasic.Core\src\ApplicationServices\Report\LLMPrompt.md`; the canonical field names match the `Block` properties (`type`, `level`, `content`, `language`, `ordered`, `items`, `headers`, `alignments`, `rows`, `url`, `alt`, `title`, `checked`, `id`, `terms`, `definitions`).
