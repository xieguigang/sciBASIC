# Binary and Document-Format Renderers: DOCX, PDF, RTF, XPS/OXPS

Sources: `mime\applicationvnd.openxmlformats-officedocument.wordprocessingml.document\docx\WordRender.vb`, `mime\application%pdf\PdfWriter\PdfRender.vb`, `mime\application%rtf\Writer\RtfRender.vb`, `mime\OXPS\XpsRender.vb`. All four inherit `Microsoft.VisualBasic.ApplicationServices.Report.ReportRender`.

## Shared Shape

Every document renderer follows the same lifecycle:

1. Set options (`DocumentTitle`, `TableOfContents`, `TocMaxLevel`, theme/CSS, metadata, plus format-specific options).
2. `Render(blocks)` — writes/appends the block sequence to the underlying document writer.
3. `Save(filePath)` — serializes/layouts the document to disk.
4. Optional one-shot `Generate(blocks, filePath, ...)` — constructs a renderer, renders and saves.

`EnsureDocument()` is lazy: the backing writer is created (using `Author`, `Title`, `Tags`, `Subject`, `Description`), theme is applied, `DocumentTitle` is written via `DocTitle`, and `TableOfContents` via `Toc(TocMaxLevel)` **only once**, on the first `Render`, `Save`, or `Document` access. Subsequent `Render` calls append to the same document. Therefore set all prelude properties **before** touching `Render`, `Save`, or `Document`.

If you pass a pre-existing document (`New WordRender(doc)`, `New PdfRender(doc)`, `New RtfRender(doc)`, `New XpsRender(doc)`, or assign `.Document`), the renderer does **not** overwrite that document's metadata; configure metadata/styles on the writer itself. The theme/`CssTheme`/`DocumentTitle`/TOC prelude is still applied once.

## Comparison

| Item | `WordRender` | `PdfRender` | `RtfRender` | `XpsRender` |
|---|---|---|---|---|
| Namespace | `Microsoft.VisualBasic.MIME.Office.WordDocument` | `Microsoft.VisualBasic.MIME.application.pdf` | `Microsoft.VisualBasic.MIME.RTF` | `Microsoft.VisualBasic.MIME.OpenXPS` |
| Project | `docx\WordDocument.vbproj` | `application%pdf\Pdf.NET5.vbproj` | `application%rtf\RTF.vbproj` | `OXPS\OXPS.vbproj` |
| Base | `ReportRender` | `ReportRender` | `TextReportRender` | `ReportRender` |
| Backing writer | `WordDocument` | `PdfDocument` | `RtfDocument` | `XpsDocument` |
| `Document` type | `WordDocument` | `PdfDocument` | `RtfDocument` | `XpsDocument` |
| Output | `.docx` via `Save` | `.pdf` via `Save` | `Output` RTF text and `.rtf` via `Save` | `.xps` / `.oxps` via `Save` |
| `DocumentTitle` | yes | yes | yes | yes |
| `TableOfContents` / `TocMaxLevel` | yes / default 3 | yes / default 3 | yes / default 3 | yes / default 3 |
| `CssTheme As ReportTheme` | yes | yes | yes | yes |
| `Theme` | `ThesisFormatting` (optional) | — | — | — |
| Format options | — | — | — | `Flavor`, `FontFile`, `EmbedFont` |
| Metadata | `Author`, `Title`, `Subject`, `Description`, `Tags` | same | same | same |
| `Generate` | `(report, path, Optional theme As ThesisFormatting = Nothing, Optional documentTitle = "")` | `(report, path, Optional documentTitle = "")` | `(report, path, Optional documentTitle = "")` | `(report, path, Optional documentTitle = "", Optional flavor As XpsFlavor = XpsFlavor.Oxps)` |
| Implements `IDocumentWriter` | via `WordDocument` | via `PdfDocument` | via `RtfDocument` | `XpsDocument` has compatible API but does **not** implement the interface |

## `WordRender` (DOCX)

`WordRender.vb:40-197`, namespace `Microsoft.VisualBasic.MIME.Office.WordDocument`.

```vbnet
Public Class WordRender : Inherits ReportRender
    Public Property Theme As ThesisFormatting       ' applied via Theme.ApplyTo(doc)
    Public Property CssTheme As ReportTheme         ' applied after Theme via doc.ApplyTheme
    Public Property DocumentTitle As String = ""
    Public Property TableOfContents As Boolean = False
    Public Property TocMaxLevel As Integer = 3
    Public Property Author As String = ""
    Public Property Title As String = ""            ' docx package title, unrelated to DocumentTitle
    Public Property Subject As String = ""
    Public Property Description As String = ""
    Public Property Tags As String() = {}
    Public Property Document As WordDocument
    Public Sub New()
    Public Sub New(theme As ThesisFormatting)
    Public Sub New(doc As WordDocument, Optional theme As ThesisFormatting = Nothing)
    Public Overrides Sub Render(report As IEnumerable(Of Block))
    Public Sub Save(filePath As String)
    Public Shared Function Generate(report, filePath,
        Optional theme As ThesisFormatting = Nothing,
        Optional documentTitle As String = "") As WordDocument
End Class
```

- `Theme` is `ThesisFormatting` (the Jiangnan University 2025 thesis format defaults; see `themes-and-writers.md`), not `ReportTheme`. If `Theme` and `CssTheme` are both set, `Theme.ApplyTo(doc)` runs first and `CssTheme` runs second, overriding overlapping style fields (`WordRender.vb:160-165`).
- Constructor `New(doc, theme)` wraps an existing `WordDocument`; `Document` setter resets `_preludeApplied`.
- `Render` calls `doc.WriteBlocks(report)` (`:129-137`), which maps blocks in `WordDocument.vb:1307-1375`: `Image` requires an existing local file else emits `Paragraph("[图片: alt]")`; `math` content starting with `<` is treated as MathML and passed to `WordDocument.Formula` (OMML), otherwise `CodeBlock(content, "latex")`; `html`/`raw` becomes a paragraph; links/footnotes become literal paragraphs.
- `Save` calls `EnsureDocument().Save(filePath)` → `DocxPackager` writes the OPC package (`WordDocument.vb:1379-1381`).
- `Generate` returns the saved `WordDocument`.

## `PdfRender` (PDF)

`PdfRender.vb:45-179`, namespace `Microsoft.VisualBasic.MIME.application.pdf`.

```vbnet
Public Class PdfRender : Inherits ReportRender
    Public Property DocumentTitle As String = ""
    Public Property CssTheme As ReportTheme
    Public Property TableOfContents As Boolean = False
    Public Property TocMaxLevel As Integer = 3
    Public Property Author As String = ""
    Public Property Title As String = ""
    Public Property Subject As String = ""
    Public Property Description As String = ""
    Public Property Tags As String() = {}
    Public Property Document As PdfDocument
    Public Sub New()
    Public Sub New(doc As PdfDocument)
    Public Overrides Sub Render(report As IEnumerable(Of Block))
    Public Sub Save(filePath As String)
    Public Shared Function Generate(report, filePath, Optional documentTitle As String = "") As PdfDocument
End Class
```

- Backing `PdfDocument` implements `IDocumentWriter`; `WriteBlocks` is at `PdfDocument.vb:478-575`.
- `Save` calls `EnsureDocument().Save(filePath)`; `PdfDocument.Save` (`PdfDocument.vb:561`) converts twips to points, runs `PdfLayoutEngine.Layout()`, and serializes with `PdfWriter.Save` using document information metadata (`Author`, `Title`, `Subject`, `Keywords` from `Tags`, `Creator` from `ApplicationName`).
- Block mapping differences (`PdfDocument.vb:487-575`):
  - `list`/`tasklist`/`deflist`/`table` blocks are skipped when their array/rows are empty.
  - `image` missing local file → `Paragraph("[图片: alt-or-url]")`; direct `PdfDocument.Image` on a missing file logs `[警告] 图片文件不存在` and skips without adding a block.
  - `math` always becomes `CodeBlock(content.Trim(), "latex")` (no math layout in PDF writer).
  - `quote` is accepted alongside `blockquote`; `bulletedlist`/`orderedlist` alongside `list`/`li`.
  - `link` → `Paragraph("[alt](url)")`; `footnote` → `Paragraph("[id] content")`; `html`/`raw` → paragraph.
- `CssTheme` is applied through `PdfDocument.ApplyTheme(theme)` before the title/TOC.

## `RtfRender` (RTF)

`RtfRender.vb:40-183`, namespace `Microsoft.VisualBasic.MIME.RTF`. See also `text-renderers.md` for the `TextReportRender` aspects.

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
    Public Sub New()
    Public Sub New(doc As RtfDocument)
    Public Overrides Sub Render(report As IEnumerable(Of Block))
    Public Sub Save(filePath As String)
    Public Shared Function Generate(report, filePath, Optional documentTitle As String = "") As RtfDocument
End Class
```

- `Render` appends via `RtfDocument.WriteBlocks(report)` and refreshes `Output` with `RtfDocument.ToRtfText()`; `Output` holds the full RTF 1.x text (ASCII with `\uN?` escapes).
- `Save` calls `RefreshOutput()` then `RtfSerializer.SaveText(filePath, Output)` (`RtfRender.vb:128-131`).
- `RtfDocument` metadata maps to the RTF `\info` group (author, title, subject, `Description` as doccomm, `Tags` joined into keywords, `ApplicationName` as creator).
- Block mapping (`RtfDocument.vb:533-615`): `image` requires an existing file else placeholder paragraph; `math` → `CodeBlock(content, "latex")`; `link` → `[alt](url)` paragraph; `footnote` → `[id] content`; `html`/`raw` → paragraph; accepts `quote`, `bulletedlist`, `orderedlist` aliases.

## `XpsRender` (XPS / OXPS)

`XpsRender.vb:39-185`, namespace `Microsoft.VisualBasic.MIME.OpenXPS`.

```vbnet
Public Class XpsRender : Inherits ReportRender
    Public Property Flavor As XpsFlavor = XpsFlavor.Oxps
    Public Property FontFile As String = Nothing    ' optional .ttf; auto system font when empty
    Public Property EmbedFont As Boolean = True     ' False = lightweight package without embedded font
    Public Property DocumentTitle As String = ""
    Public Property CssTheme As ReportTheme
    Public Property TableOfContents As Boolean = False
    Public Property TocMaxLevel As Integer = 3
    Public Property Author As String = ""
    Public Property Title As String = ""
    Public Property Subject As String = ""
    Public Property Description As String = ""
    Public Property Tags As String() = {}
    Public Property Document As XpsDocument
    Public Sub New()
    Public Sub New(flavor As XpsFlavor)
    Public Sub New(doc As XpsDocument)
    Public Overrides Sub Render(report As IEnumerable(Of Block))
    Public Sub Save(filePath As String)
    Public Shared Function Generate(report, filePath,
        Optional documentTitle As String = "",
        Optional flavor As XpsFlavor = XpsFlavor.Oxps) As XpsDocument
End Class
```

- `EnsureDocument` creates `New XpsDocument(Author, Title, Tags, Subject, Description)` and copies `Flavor`, `FontFile`, `EmbedFont`; then applies `CssTheme` (`XpsDocument.ApplyTheme`), `DocumentTitle`, `TOC` once (`XpsRender.vb:139-164`).
- `Save` calls `EnsureDocument().Save(filePath)`; `XpsDocument.Save` lays out pages with `XpsLayoutEngine` and builds an OPC(zip) package with `XpsPackager`, creating missing directories (`XpsDocument.vb:615+`).
- Output dialect is chosen by `Flavor` (`XpsFlavor.Oxps` = OpenXPS default, or `XpsFlavor.Xps`). Keep the output extension (`.oxps` / `.xps`) consistent with the flavor.
- Fonts are embedded as full `.ttf`/ODTTF resources when `EmbedFont=True`; CJK fonts make packages multi-MB. Set `EmbedFont=False` for small fallback packages or specify `FontFile`.
- Block mapping (`XpsDocument.vb:520-602`): `image` delegates to `XpsDocument.Image`, which downgrades missing/unsupported files to a `[图片: ...]` paragraph; `math` → `CodeBlock(content.Trim(), "latex")`; `link` → `[alt](url)` paragraph; `footnote` → `[id] content`; `html`/`raw` → paragraph; aliases `quote`, `bulletedlist`, `orderedlist` accepted.
- `XpsDocument` has the same fluent method names as `IDocumentWriter` writers but is **not** declared `Implements IDocumentWriter`; use the concrete type.

## Metadata and Title Gotchas

- `DocumentTitle` is the visible cover/first-page title written by `DocTitle`; `Title` is package/document metadata (docx core property, PDF info dictionary, RTF `\info` title, XPS docProps). They are independent.
- `Tags` maps to PDF keywords, RTF keywords (joined with `, `), DOCX/XPS core keywords, etc.
- The prelude (theme, title, TOC) is written once. If you access `render.Document` before configuring `DocumentTitle`/`CssTheme`/`TableOfContents`, the prelude is already committed without them.
- `WordRender` accepts `ThesisFormatting` directly as `Theme`; for `PdfRender`/`RtfRender`/`XpsRender` convert it with `formatting.ToReportTheme()` and assign to `CssTheme`.
