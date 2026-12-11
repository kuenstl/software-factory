# PDF and Word text (REQ-037, ADR-0046)

Checked on 2026-12-10 against the XML documentation shipped in the NuGet packages `PdfPig` 0.1.16
and `DocumentFormat.OpenXml` 3.5.1 (with `DocumentFormat.OpenXml.Framework` 3.5.1), and tried in
`Connectors/DocumentTextTests` on files the packages' own writers build (`Support/TestDocuments`)
and, in Playwright, on a hand-written PDF.

| Call | Where | Tried |
| --- | --- | --- |
| `UglyToad.PdfPig.PdfDocument.Open(byte[], ParsingOptions?)`, `GetPages()` | `UglyToad.PdfPig.xml` | yes: page order kept |
| `ContentOrderTextExtractor.GetText(Page, bool addDoubleNewline)` (namespace `UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor`) | `UglyToad.PdfPig.DocumentLayoutAnalysis.xml` | yes |
| `PdfDocumentEncryptedException` (thrown by `Open` for a PDF that needs a password) | `UglyToad.PdfPig.xml` | not tried: the builder writes no encrypted PDF |
| `PdfDocumentBuilder.AddStandard14Font`, `AddPage(PageSize)`, `PdfPageBuilder.AddText`, `Build()` (tests only) | `UglyToad.PdfPig.xml` | yes |
| `WordprocessingDocument.Open(Stream, bool isEditable, OpenSettings)`, `OpenSettings.MaxCharactersInPart`; `MainDocumentPart.Document.Body` | `DocumentFormat.OpenXml.xml`, `DocumentFormat.OpenXml.Framework.xml` | yes |
| `Paragraph.Descendants<Text>()`: `w:t` only, so `DeletedText` (`w:delText`) of a tracked deletion is not read; table paragraphs are body descendants | `DocumentFormat.OpenXml.xml` | yes: the deletion is left out, the table cell is read |
| `OpenXmlPackageException`, `InvalidDataException` for a file that is not a Word package | — (caught as any exception) | yes: a damaged `.docx` and a zip without a Word document are refused |
