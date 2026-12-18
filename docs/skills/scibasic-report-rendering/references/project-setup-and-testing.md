# Project Setup, Verification and `DebugAudit` Testing

## Project References

All packages are source projects (`TargetFramework` `net10.0`; Core targets `net10.0` via `TargetFrameworks`) and have no native dependencies. Reference only what you use.

| Capability | Project file (under `G:\GCModeller\src\runtime\sciBASIC#\`) | Requires |
|---|---|---|
| `Block` / `ReportRender` / `TextRender` / `HtmlRender` / `PlainTextRender` / `ReportTheme` / `IDocumentWriter` | `Microsoft.VisualBasic.Core\src\Core.vbproj` | — |
| DOCX (`WordRender`, `WordDocument`, `ThesisFormatting`, `DocxTextReader`) | `mime\applicationvnd.openxmlformats-officedocument.wordprocessingml.document\docx\WordDocument.vbproj` | Core, `mime\application%xml\xml-netcore5.vbproj` |
| PDF (`PdfRender`, `PdfDocument`, `PDF.GetText`) | `mime\application%pdf\Pdf.NET5.vbproj` | Core |
| RTF (`RtfRender`, `RtfDocument`, `RtfTextReader`) | `mime\application%rtf\RTF.vbproj` | Core |
| XPS/OXPS (`XpsRender`, `XpsDocument`, `XpsTextReader`) | `mime\OXPS\OXPS.vbproj` | Core |
| `CssReportTheme` (CSS → `ReportTheme`) | `mime\text%html\html_netcore5.vbproj` | Core + `System.Configuration.ConfigurationManager` package |
| `MarkdownBlockParser` (markdown → `Block`) | `mime\text%markdown\markdown.NET5.vbproj` | Core + `mime\application%json\JSON-netcore5.vbproj` |
| `JsonReport` (JSON → `Block`) | `mime\application%json\JSON-netcore5.vbproj` | Core |

A console test/demo project that generates every format typically references Core plus all five MIME projects, as `mime\applicationvnd.openxmlformats-officedocument.wordprocessingml.document\test\test.vbproj` does:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <RootNamespace>test</RootNamespace>
    <TargetFramework>net10.0</TargetFramework>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="..\..\..\Microsoft.VisualBasic.Core\src\Core.vbproj" />
    <ProjectReference Include="..\..\application%json\JSON-netcore5.vbproj" />
    <ProjectReference Include="..\..\text%markdown\markdown.NET5.vbproj" />
    <ProjectReference Include="..\..\text%html\html_netcore5.vbproj" />
    <ProjectReference Include="..\..\application%pdf\Pdf.NET5.vbproj" />
    <ProjectReference Include="..\..\application%rtf\RTF.vbproj" />
    <ProjectReference Include="..\..\OXPS\OXPS.vbproj" />
    <ProjectReference Include="..\applicationvnd.openxmlformats-officedocument.wordprocessingml.document\docx\WordDocument.vbproj" />
  </ItemGroup>
</Project>
```

## Namespace / Import Map

| Type | Namespace |
|---|---|
| `Block`, `ReportRender`, `TextReportRender`, `TextRender`, `PlainTextRender`, `HtmlRender`, `ReportTheme`, `WordStyle`, `TableStyle`, `WordColors`, `IDocumentWriter`, `IFormulaRenderer`, `Extensions` (`ToMarkdown`, `ToHtml`, `ToPlainText`) | `Microsoft.VisualBasic.ApplicationServices.Report` |
| `WordRender`, `WordDocument`, `ThesisFormatting`, `DocxTextReader`, `WordDocument.WordStyle` helpers | `Microsoft.VisualBasic.MIME.Office.WordDocument` |
| `PdfRender`, `PdfDocument`, `PDF`, `PdfLayoutEngine`, `PdfWriter` | `Microsoft.VisualBasic.MIME.application.pdf` |
| `RtfRender`, `RtfDocument`, `RtfTextReader`, `Rtf` | `Microsoft.VisualBasic.MIME.RTF` |
| `XpsRender`, `XpsDocument`, `XpsFlavor`, `XpsTextReader`, `XpsDocumentInfo` | `Microsoft.VisualBasic.MIME.OpenXPS` |
| `CssReportTheme` | `Microsoft.VisualBasic.MIME.Html.Language.CSS.Report` |
| `MarkdownBlockParser` | `Microsoft.VisualBasic.MIME.text.markdown` (also contains unrelated `HtmlRender`/`TextRender`/`MarkdownRender` classes — avoid importing both namespaces without qualifying) |
| `JsonReport` | `Microsoft.VisualBasic.MIME.application.json` |
| `DebugAudit` | `Microsoft.VisualBasic.ApplicationServices.Debugging` |

Typical imports for multi-format generation:

```vbnet
Imports System.IO
Imports Microsoft.VisualBasic.ApplicationServices.Report
Imports Microsoft.VisualBasic.MIME.Html.Language.CSS.Report
Imports Microsoft.VisualBasic.MIME.Office.WordDocument
Imports Microsoft.VisualBasic.MIME.application.pdf
Imports Microsoft.VisualBasic.MIME.RTF
Imports Microsoft.VisualBasic.MIME.OpenXPS
```

## Reading Back Generated Documents (Verification)

Each format package provides a reader to prove generated files contain expected content:

| Format | Reader | API |
|---|---|---|
| DOCX | `DocxTextReader` (same namespace as `WordDocument`) | `New DocxTextReader().ExtractText(path) As String`; `ExtractParagraphs(path) As String()`; `ExtractMetadata(path) As Dictionary(Of String, String)` (all children of `docProps/core.xml`, local names) |
| PDF | `PDF` module (`Microsoft.VisualBasic.MIME.application.pdf`) | `PDF.GetText(file As Stream) As IEnumerable(Of String)` — **stream input only**; iterate pages, or `File.OpenRead(path)` + `String.Join` |
| RTF | `RtfTextReader` (`Microsoft.VisualBasic.MIME.RTF`) | `New RtfTextReader().ExtractText(path Or Stream)`; `ExtractParagraphs`; `ExtractMetadata(path) As RtfDocumentInfo` (`Title`, `Author`, `Subject`, `Keywords`, `Company`, `Comments`, `Generator`); shared iterator `RtfTextReader.GetText(path)` |
| XPS/OXPS | `XpsTextReader` (`Microsoft.VisualBasic.MIME.OpenXPS`) | `New XpsTextReader().ExtractText(path Or Stream)`; `ExtractPages`; `ExtractParagraphs`; `ExtractMetadata(path) As XpsDocumentInfo` (`Title`, `Author`, `Subject`, `Keywords`, `Description`, `Creator`) |

For RTF reading streams in legacy code pages (e.g. `cp936`) the lexer lazily calls `Encoding.RegisterProvider(CodePagesEncodingProvider.Instance)`; for direct code that performs that registration, `System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance)` is the standard call.

For package structure checks (DOCX/XPS are OPC zip packages), open with `System.IO.Compression.ZipFile.OpenRead(path)` and assert required parts (`word/document.xml` + `docProps/core.xml` for docx; `[Content_Types].xml`, `_rels/.rels`, `Documents/1/FixedDocument.fdoc`, `*.fpage` for XPS). Existing self-checks: `mime\application%pdf\test\Program.vb` (`--render`), `mime\OXPS\test\Program.vb`, `mime\applicationvnd.openxmlformats-officedocument.wordprocessingml.document\test\Program.vb`, `CssThemeDemo.vb`.

## Console Testing Rule: `DebugAudit`

Repository and user rules: console-style test programs record results through `DebugAudit` and emit a report. Canonical implementation: `Microsoft.VisualBasic.Core\src\ApplicationServices\Debugger\DebugAudit.vb` (pixelArtist tree: `g:\pixelArtist\src\framework\Microsoft.VisualBasic.Core\src\ApplicationServices\Debugger\DebugAudit.vb`). Real usage example: `mime\applicationvnd.openxmlformats-officedocument.wordprocessingml.document\test\CssThemeDemo.vb:25-94`.

Runner shape:

```vbnet
Imports Microsoft.VisualBasic.ApplicationServices.Debugging

Module Program
    Function Main(args As String()) As Integer
        Call DebugAudit.Reset()
        DebugAudit.ThrowOnFailure = False

        Dim outDir As String = Path.Combine(AppContext.BaseDirectory, "report-audit")
        Call Directory.CreateDirectory(outDir)

        Call DebugAudit.Mark("report rendering audit started", outDir)
        Call RunSuite(outDir)

        Call File.WriteAllText(Path.Combine(outDir, "audit.txt"), DebugAudit.Dump())
        Call DebugAudit.SaveReport(Path.Combine(outDir, "audit.json"))
        Call Console.WriteLine(DebugAudit.Dump())
        Call Console.WriteLine($"failures: {DebugAudit.FailureCount}")

        Return DebugAudit.FailureCount
    End Function
End Module
```

Assertion helpers (`DebugAudit.vb`):

| Member | Use |
|---|---|
| `Reset()` | clear records/captures at start |
| `Test(condition, Optional msg)` | records pass/fail and returns the condition |
| `Check(condition, Optional msg)` | records result without return |
| `AreEqual(Of T)(expected, actual, Optional msg)` | equality with diff text |
| `CheckThrows(Of TException)(code, Optional msg)` | assert exception type |
| `Require(condition, msg)` | record and throw on failure |
| `Mark(name, Optional message)` | checkpoint captured in the report |
| `Capture(name, value)` | attach detail value (e.g. file size, extracted text prefix) |
| `Dump(includeRecords:=True)` / `ToJson(indent:=True)` / `SaveReport(path)` | text / JSON report output |
| `FailureCount`, `LastFailure`, `Records`, `MaxEvents`, `ThrowOnFailure` | state/configuration |

Recommended assertions for report rendering tests:

1. Every generated file exists and has non-zero length.
2. Read back text with the format reader and assert it contains a unique heading/marker from the `Block` array (e.g. a distinctive heading and table cell).
3. Assert format-specific behavior: HTML contains the supplied CSS rule (or lacks the built-in `max-width:960px` default when a CSS theme is used) and `<h1>`; DOCX ZIP contains `word/document.xml`; RTF output starts with `{\rtf`; XPS ZIP contains `.fpage` parts.
4. Assert metadata round-trip (`DocxTextReader.ExtractMetadata`, `RtfTextReader.ExtractMetadata`, `XpsTextReader.ExtractMetadata`: `title`/`Author` as applicable).
5. Wrap each scenario in `Try/Catch` and report an unexpected exception as one failed assertion, then still write the audit report and exit with `DebugAudit.FailureCount`.
