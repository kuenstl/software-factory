# ADR-0046: The orchestrator reads the text of PDF and Word context files

- **Status:** Accepted
- **Date:** 2026-12-10
- **Requirements:** REQ-037, QUAL-001, QUAL-004

## Context

ADR-0045 let developers add text files as refinement context and left PDF and Word documents for
later. Specifications, customer requirements and minutes usually arrive as PDF or `.docx`, so
developers had to copy their text by hand. The agent must still get only text, as delimited
untrusted data, and no file may reach Jira (ADR-0045).

## Decision

- **The browser sends a `.pdf`, `.docx`, `.doc`, `.odt` or `.rtf` file as bytes** (base64 in the
  `data` field of `POST /api/refinements/{id}/context`); text files are still read in the browser.
- **The orchestrator extracts the text** in `Factory.Connectors/Documents/DocumentText`, with
  **PdfPig** (Apache-2.0) for PDF (`ContentOrderTextExtractor`, page by page) and
  **DocumentFormat.OpenXml** (MIT) for `.docx` (the paragraphs of the body, tables included; text
  of deleted tracked changes is left out). Both are pure .NET, run in-process and need no
  installed program.
- **Only the text is kept**, as a `File` item through `RefinementContext.Document`, with the same
  limits as an issue: cut at 100 000 characters and marked. The bytes are not stored.
- **Limits and refusals:** at most 10 MB a document (also bounds an OpenXml part at 40 M
  characters); a PDF without text (a scan; no OCR), an encrypted PDF, an old Word `.doc` (asked to
  save it as `.docx`), OpenDocument and RTF, and a file that cannot be parsed are refused with a
  reason.

## Alternatives

- **Extracting in the browser** (pdf.js, mammoth): no parser in the orchestrator, but two large
  JavaScript dependencies in the UI, and the API would have to trust what the browser sends anyway.
- **Sending the document to the agent** (Copilot reads files): the agent would get a binary file
  from outside, and the text could not be limited or shown to the user first.
- **An external converter** (LibreOffice, `pdftotext`): more formats, but an installed program on
  every host and the desktop app, and another process to keep safe.
- **OCR for scans:** large, slow and rarely needed for refinement; left out.

## Consequences

The orchestrator parses untrusted documents in its own process (RISK-012). The parsers are limited
by the size cap, their exceptions become a refusal, and the result is only text. Two packages more
in `Factory.Connectors` and in the notices. Old `.doc` and OpenDocument files must be saved as
`.docx` first.
