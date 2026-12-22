# Themes, Styles and the `IDocumentWriter` API

Sources: `Microsoft.VisualBasic.Core\src\ApplicationServices\Report\Theme\ReportTheme.vb`, `...\Report\WordStyle\{WordStyle,TableStyle,WordColors}.vb`, `...\Report\IDocumentWriter.vb`, `mime\applicationvnd.openxmlformats-officedocument.wordprocessingml.document\docx\{ThesisFormatting,WordDocument}.vb`, `mime\text%html\Parser\CSS\Report\CssReportTheme.vb`, `mime\application%pdf\PdfWriter\PdfDocument.vb`, `mime\application%rtf\Writer\RtfDocument.vb`, `mime\OXPS\XpsDocument.vb`.

All style/theme types live in namespace `Microsoft.VisualBasic.ApplicationServices.Report` unless noted.

## Units

| Quantity | Unit | Examples |
|---|---|---|
| Font size, spacing before/after, first-line indent | points (pt) | `WordStyle.Size = 11`, `SpaceAfter = 6` |
| `WordStyle.LineSpacing` | multiple | `1.0`, `1.15`, `1.5`, `2.0` |
| Page width/height, margins, `TableStyle.CellPadding`, `ReportTheme.QuoteIndent` | twips (1 pt = 20 twips) | A4 = `11906 x 16838`; 1 inch margin = `1440` |
| Border widths: `TableStyle.BorderSize`, `ThreeLineOuterSize`, `ThreeLineInnerSize`, `ReportTheme.HrSize`, `CodeBorderSize`, `QuoteBorderSize` | 1/8 pt | `4` = 0.5 pt, `8` = 1 pt, `12` = 1.5 pt |
| Colors | 6-digit hex RGB without `#` | `WordColors.TableHeaderBg = "4472C4"` |

## `WordStyle`

`WordStyle.vb:73-119`. Controls fonts and paragraph formatting.

| Property | Type | Default (line) |
|---|---|---|
| `FontName` | `String` | `"Calibri"` (76) |
| `FontNameEastAsia` | `String` | `"Microsoft YaHei"` (79) |
| `Size` | `Double` | `11` (82) |
| `Bold` | `Boolean` | `False` (85) |
| `Italic` | `Boolean` | `False` (88) |
| `Underline` | `Boolean` | `False` (91) |
| `ForeColor` | `String` | `WordColors.Black` = `"000000"` (94) |
| `BackColor` | `String` | `""` (no shading) (97) |
| `Alignment` | `String` | `"left"`; values `left` / `center` / `right` / `justify` (100) |
| `LineSpacing` | `Double` | `1.15` (103) |
| `SpaceBefore` | `Double` | `0` (106) |
| `SpaceAfter` | `Double` | `6` (109) |
| `FirstLineIndent` | `Double` | `0` (112) |
| `Clone()` | `WordStyle` | `MemberwiseClone()` deep copy (115-117) |

## `TableStyle` and `WordColors`

`TableStyle.vb:60-98`:

| Property | Type | Default |
|---|---|---|
| `HeaderBackColor` | `String` | `WordColors.TableHeaderBg` (`"4472C4"`) |
| `HeaderForeColor` | `String` | `WordColors.TableHeaderFg` (`"FFFFFF"`) |
| `HeaderBold` | `Boolean` | `True` |
| `BorderColor` | `String` | `WordColors.Black` (`"000000"`) |
| `BorderSize` | `Integer` | `4` (1/8 pt = 0.5 pt) |
| `AltRowBackColor` | `String` | `WordColors.TableAltRowBg` (`"F2F2F2"`) |
| `CellPadding` | `Integer` | `120` twips |
| `ThreeLineOuterSize` | `Integer` | `12` (1/8 pt = 1.5 pt) |
| `ThreeLineInnerSize` | `Integer` | `6` (1/8 pt = 0.75 pt) |
| `Clone()` | `TableStyle` | deep copy |

`WordColors.vb:59-86` constants (6-digit RGB): `Black`, `White`, `Red`, `Blue`, `Green`, `Yellow`, `Cyan`, `Magenta`, `Gray`, `DarkGray`, `LightGray`, `Navy`, `DarkBlue`, `Orange`, `Purple`, `Brown`, plus theme colors `Heading1Color` (`"2E74B5"`), `Heading2Color` (`"2E74B5"`), `Heading3Color` (`"1F4D78"`), `TableHeaderBg`, `TableHeaderFg`, `TableAltRowBg`, `CodeBg` (`"F5F5F5"`), `QuoteBg` (`"FFF8E1"`), `LinkColor` (`"0563C1"`).

## `ReportTheme`

`ReportTheme.vb:22-436`. A format-neutral bundle of page setup, text/table styles and detail settings reused by docx/pdf/rtf/xps/html.

| Property | Default | Notes |
|---|---|---|
| `Name` | `"default"` | identifier only |
| `Css` | `""` | raw CSS text; **only `HtmlRender` reads it** |
| `PageWidth` / `PageHeight` | `11906` / `16838` | twips (A4) |
| `MarginTop/Right/Bottom/Left` | `1440` | twips |
| `DefaultStyle` | `Nothing` in bare ctor | document default (`body`) |
| `TitleStyle` | `Nothing` | cover/doc title |
| `HeadingStyles` | `New WordStyle(5) {}` (6 `Nothing` slots) | index 0 = H1 … index 5 = H6 |
| `BodyStyle` | `Nothing` | paragraph body |
| `CodeStyle`, `BlockquoteStyle` | `Nothing` | |
| `TableTextStyle`, `CaptionStyle`, `ReferenceStyle` | `Nothing` | `Nothing` means writer default/fallback |
| `Table` | **`Nothing` in bare ctor** | `TableStyle`; set it or use `CreateDefault()` |
| `UseThreeLineTable` | `False` | three-line academic table |
| `HrColor` / `HrSize` | `"BFBFBF"` / `6` | 1/8 pt |
| `CodeBorderColor` / `CodeBorderSize` | `"D0D0D0"` / `4` | 1/8 pt |
| `CodeSpanBackColor` | `"F2F2F2"` | empty = none |
| `QuoteBorderColor` / `QuoteBorderSize` | `"4472C4"` / `24` | 1/8 pt |
| `QuoteIndent` | `720` | twips |
| `LinkColor` | `WordColors.LinkColor` | |
| `ImageAlignment` | `"center"` | `left` / `center` / `right` |
| `PageBreakBeforeHeading1` | `False` | break page before non-first H1 |

Methods:
- `ReportTheme.CreateDefault()` (`:131-183`): returns a fully initialized theme matching writer defaults (Microsoft YaHei headings `24/22/20/18/16/14` pt bold, Calibri + Microsoft YaHei body 11 pt 1.5 line spacing, Consolas code 10 pt, `Table = New TableStyle()`, etc.). **Prefer `CreateDefault()` over `New ReportTheme`** when you will call `ToCss()` or pass it to renderers.
- `Clone()` (`:187-232`): deep copy of all `WordStyle`/`TableStyle` entries and scalar fields; tolerates `Nothing` slots.
- `ToCss()` (`:243-343`): serializes the theme to CSS (`@page`, `body`, `.doc-title`, `h1`–`h6`, `p`, `pre`, `code`, `blockquote`, `table`, `th`, `td`, `tbody tr`, `caption, figcaption`, `hr`, `a`, `.reference`, optional `@media print` page break). Round-trips with `CssReportTheme.Load`. **Pitfall:** it dereferences `Table.BorderSize` etc.; if `Table Is Nothing` it throws `NullReferenceException`.
- `Css` is preserved/emitted verbatim; it is not regenerated automatically unless you assign `theme.Css = theme.ToCss()`.

## `ThesisFormatting`

`ThesisFormatting.vb`, namespace `Microsoft.VisualBasic.MIME.Office.WordDocument`. Implements the Jiangnan University 2025 graduate thesis format preset: A4, 2.5 cm margins (`1417` twips), Chinese body `宋体` + Latin `Times New Roman`, headings `黑体`/`宋体`, three-line tables enabled by default, and standard Chinese font sizes as constants (`SizeXiaoEr=18`, `SizeSanHao=16`, `SizeSiHao=14`, `SizeXiaoSi=12`, `SizeWuHao=10.5`, lines 117-125).

Public properties include page dimensions/margins, `LatinFont`, `ChineseBodyFont`, `ChineseHeadingFont`, `UseThreeLineTable` (default `True`), `Heading1Style`…`Heading6Style`, `BodyStyle`, `TitleStyle`, `CodeStyle`, `BlockquoteStyle`, `TableTextStyle`, `CaptionStyle`, `ReferenceStyle`, and `Table`. All style properties are writable to customize; subclass and override methods for another school format.

Methods:
- `ApplyTo(doc As WordDocument) As WordDocument` (`:383-412`): applies page setup, all styles, table style copy and `ThreeLineTable(UseThreeLineTable)` to a `WordDocument` and returns it. This only targets `WordDocument`.
- `ToReportTheme() As ReportTheme` (`:422-458`): returns a populated `ReportTheme` (`Name = "thesis"`, page, all styles, `UseThreeLineTable`, `PageBreakBeforeHeading1=True`, and `Css = theme.ToCss()`), usable with every renderer/writer via `CssTheme`/`Style`/`ApplyTheme`.
- `ToCss() As String` (`:461-463`): `ToReportTheme().Css`.

```vbnet
Dim formatting As New ThesisFormatting()
Call formatting.ApplyTo(wordDocument)                  ' docx writer directly
Dim theme As ReportTheme = formatting.ToReportTheme() ' cross-format theme
Dim css As String = formatting.ToCss()                ' CSS text for HtmlRender
```

## `CssReportTheme` (CSS → `ReportTheme`)

Namespace `Microsoft.VisualBasic.MIME.Html.Language.CSS.Report`, project `mime\text%html\html_netcore5.vbproj` (`CssReportTheme.vb:39-...`).

```vbnet
Imports Microsoft.VisualBasic.MIME.Html.Language.CSS.Report

Dim theme As ReportTheme = CssReportTheme.LoadFile("thesis.css")
' or: CssReportTheme.Load(cssText)
```

- Starts from `ReportTheme.CreateDefault()`, then sets `theme.Css = css` (`:51-57`); empty/whitespace CSS returns that default theme.
- Supported CSS subset (class remarks, lines 15-38): single tag selectors (`h1`, `p`, `table`, …), class selectors (`.doc-title`, `.reference`), descendant selectors using their last simple tag (`table thead th` → `th`), comma-separated selector lists, optional root prefix (`.markdown-body h1` → `h1`); ignores pseudo-classes/elements/attribute selectors/combinators/`!important`; supports `@page` (`size`, `margin`) and `@media print` (other media ignored); undeclared properties keep `CreateDefault()` values.
- Lengths (`pt/px/mm/cm/in/pc/em/%`) and colors (`#rgb`, `#rrggbb`, `rgb()`, common color names) are converted to theme units. Border properties map to `TableStyle.BorderSize`/`ThreeLine*`, code/pre rules map to code style/border, blockquote rules to quote style/border/indent, and `break-before: page` on `h1` sets `PageBreakBeforeHeading1`.

## How Each Renderer Consumes a Theme

| Renderer | Theme property | What is applied |
|---|---|---|
| `HtmlRender` | `Style As ReportTheme` | Only `Style.Css` (if non-empty) replaces built-in CSS. Other fields ignored. |
| `WordRender` | `Theme As ThesisFormatting` then `CssTheme As ReportTheme` | `Theme.ApplyTo(doc)` then `doc.ApplyTheme(CssTheme)`; later one wins on overlaps. `Css` ignored. |
| `PdfRender` | `CssTheme As ReportTheme` | `PdfDocument.ApplyTheme(theme)` |
| `RtfRender` | `CssTheme As ReportTheme` | `RtfDocument.ApplyTheme(theme)` |
| `XpsRender` | `CssTheme As ReportTheme` | `XpsDocument.ApplyTheme(theme)` (maps to XPS text styles as supported) |
| Writers | `ApplyTheme(theme As ReportTheme)` | `WordDocument`, `PdfDocument`, `RtfDocument` via `IDocumentWriter`; `XpsDocument` concrete method |

`ApplyTheme` behavior in writers (`WordDocument.vb:334-373`; analogous in `PdfDocument`, `RtfDocument`, `XpsDocument.ApplyTheme` at `XpsDocument.vb:193`): sets page setup, then each of `DefaultStyle`, `TitleStyle`, `BodyStyle`→paragraph, `CodeStyle`, `BlockquoteStyle`, `TableTextStyle`, `CaptionStyle`, `Table`, and `HeadingStyles(i)`→`HeadingStyle(i+1)`, but skips any entry that is `Nothing` (keeps writer default). It also sets format flags: three-line table, HR color/size, code border/back color, quote border/indent, link color, image alignment, page-break-before-H1. `ReportTheme.Css` is not used by binary writers.

Example building a custom theme:

```vbnet
Imports Microsoft.VisualBasic.ApplicationServices.Report

Dim theme = ReportTheme.CreateDefault()
theme.UseThreeLineTable = True
theme.TitleStyle = New WordStyle With {.FontName = "Microsoft YaHei", .FontNameEastAsia = "Microsoft YaHei", .Size = 22, .Bold = True, .Alignment = "center"}
theme.Table.BorderColor = "000000"
theme.Table.HeaderBackColor = "D9E2F3"
```

## `IDocumentWriter` Interface

`IDocumentWriter.vb:81-217`, namespace `Microsoft.VisualBasic.ApplicationServices.Report`. Every write method returns `IDocumentWriter` (`Me`) for fluent chaining; `Save` is the only `Sub`.

**Metadata properties:** `Author`, `Title`, `Subject`, `Description`, `Tags As String()`, `ApplicationName As String`.

**Style (fluent):**
- `HeadingStyle(level As Integer, style As WordStyle)`
- `ParagraphStyle(style As WordStyle)`, `DefaultStyle(style As WordStyle)`
- `TableStyle(style As TableStyle)`
- `CodeStyle(style As WordStyle)`, `BlockquoteStyle(style As WordStyle)`, `TitleStyle(style As WordStyle)`
- `ApplyTheme(theme As ReportTheme)`

**Page setup (twips):**
- `PageSetup(pageWidth, pageHeight, marginTop, marginRight, marginBottom, marginLeft)`
- `PageSetupA4()` (11906×16838, 1440 margins) / `PageSetupLetter()` (12240×15840, 1440 margins)

**Content:**
- `DocTitle(text)`
- `H1(text)` … `H6(text)`, `Heading(level, text)`
- `Paragraph(text)`, `Paragraph(text, style As WordStyle)`
- `CodeBlock(code, Optional language As String = "")`
- `Blockquote(text)`
- `List(items As String(), Optional ordered As Boolean = False)`
- `TaskList(items As String(), checked As Boolean())`
- `DefinitionList(terms As String(), definitions As String())`
- `Hr()`, `PageBreak()`, `Toc(Optional maxLevel As Integer = 3)`

**Tables:**
- `Table(headers As String(), data As String(,))`
- `Table(headers As String(), data As String(,), alignments As String())`
- `Table(headers As String(), rows As String()(), Optional alignments As String() = Nothing)`
- `TableAutoFitWindow(headers As String(), rows As String()(), Optional alignments As String() = Nothing, Optional center As Boolean = False, Optional threeLine As Boolean = False)`
- `TableAutoFitContents(headers As String(), rows As String()(), Optional alignments As String() = Nothing, Optional center As Boolean = False, Optional threeLine As Boolean = False)`
- Both autofit methods also have `(headers As String(,), rows As String(,), ...)` rectangular-array overloads.

**Images and blocks:**
- `Image(file As String, Optional width As Double = 0, Optional height As Double = 0, Optional caption As String = "")`
- `WriteBlocks(blocks As IEnumerable(Of Block))`

**Save:**
- `Save(filePath As String)`

## Concrete Writers

All four constructors share the shape `New(Optional author As String = "", Optional title As String = "", Optional tags As String() = Nothing, Optional subject As String = "", Optional description As String = "")` (`WordDocument.vb:231`, `PdfDocument.vb:127`, `RtfDocument.vb:155`, `XpsDocument.vb:85`).

| Writer | Namespace / project | Implements `IDocumentWriter` | Notes / extras |
|---|---|---|---|
| `WordDocument` | `Microsoft.VisualBasic.MIME.Office.WordDocument` / `docx\WordDocument.vbproj` | yes | Concrete methods return `WordDocument`; extras include `TableTextStyle`, `CaptionStyle`, `ThreeLineTable(use)`, `Formula(mathml, Optional equationNo)`, `ApplyTheme(ReportTheme)`, `WriteBlocks`; `Save` packs `.docx` with `DocxPackager`. |
| `PdfDocument` | `Microsoft.VisualBasic.MIME.application.pdf` / `Pdf.NET5.vbproj` | yes | Concrete methods return `PdfDocument`; explicit `IDW_*` members forward to interface. Extras `TableTextStyle`, `CaptionStyle`, `ApplyTheme`. Missing `Image(file)` logs `[警告]` and skips. `Save` runs layout and writes `.pdf`. |
| `RtfDocument` | `Microsoft.VisualBasic.MIME.RTF` / `RTF.vbproj` | yes | Concrete methods return `RtfDocument`; `ToRtfText()` returns RTF text; `Save` writes that text; extras `TableTextStyle`, `CaptionStyle`, `ApplyTheme`. |
| `XpsDocument` | `Microsoft.VisualBasic.MIME.OpenXPS` / `OXPS.vbproj` | **no** | Fluent API mirrors `IDocumentWriter` but returns `XpsDocument`; no `Implements IDocumentWriter`. Extra `Flavor`, `FontFile`, `EmbedFont`, `ApplyTheme`, `WriteBlocks`, `ToBytes()`, `Save`. `TableTextStyle`/`CaptionStyle` take `XpsTextStyle`. Missing image degrades to placeholder text. |

Using the interface lets one body of procedural code emit docx/pdf/rtf by swapping the instance:

```vbnet
Imports Microsoft.VisualBasic.ApplicationServices.Report
Imports Microsoft.VisualBasic.MIME.Office.WordDocument
Imports Microsoft.VisualBasic.MIME.application.pdf
Imports Microsoft.VisualBasic.MIME.RTF

Dim writer As IDocumentWriter = New WordDocument(author:="sciBASIC", title:="Report", tags:={"report"})
' Dim writer As IDocumentWriter = New PdfDocument(...)
' Dim writer As IDocumentWriter = New RtfDocument(...)

Call writer.PageSetupA4().DocTitle("Report").Toc(2).H1("Results")
Call writer.Paragraph("Hello").Table({"Name", "Value"}, {{"a", "1"}, {"b", "2"}})
Call writer.WriteBlocks(blocks)
Call writer.Save(path)
```
