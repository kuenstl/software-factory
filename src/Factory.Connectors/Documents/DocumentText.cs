using System.Text;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using UglyToad.PdfPig.Exceptions;

namespace Factory.Connectors.Documents;

/// <summary>The text of a document, or the reason it cannot be read.</summary>
/// <param name="Text">The text; at most one character over the limit it was read with, so the caller can tell it was cut.</param>
public sealed record DocumentTextResult(string? Text, string? Problem)
{
  public static DocumentTextResult Refused(string problem) => new(null, problem);
}

/// <summary>
/// Reads the text of a PDF or Word (<c>.docx</c>) file added as refinement context (REQ-037 AC11,
/// ADR-0046). The file is untrusted: its size is limited before it is parsed, a Word part may not
/// exceed the limit (<c>OpenSettings.MaxCharactersInPart</c>), and reading stops once the text is
/// longer than the caller needs. APIs in docs/api-notes.md.
/// </summary>
public static class DocumentText
{
  /// <summary>The largest file read, in bytes.</summary>
  public const int MaxBytes = 10 * 1024 * 1024;

  /// <summary>Whether the file name says it is a document this class reads, or one it names in a refusal.</summary>
  public static bool IsDocument(string fileName) =>
    Path.GetExtension(fileName).ToLowerInvariant() is ".pdf" or ".docx" or ".doc" or ".odt" or ".rtf";

  /// <summary>Reads the text of <paramref name="bytes"/>, by the extension of <paramref name="fileName"/>.</summary>
  /// <param name="maxCharacters">Reading stops after this many characters (plus one, to show it was cut).</param>
  public static DocumentTextResult Read(string fileName, byte[] bytes, int maxCharacters)
  {
    if (bytes.Length > MaxBytes)
    {
      return DocumentTextResult.Refused($"{fileName} is larger than 10 MB; add the part that matters.");
    }

    var result = Path.GetExtension(fileName).ToLowerInvariant() switch
    {
      ".pdf" => Pdf(fileName, bytes, maxCharacters),
      ".docx" => Word(fileName, bytes, maxCharacters),
      ".doc" => DocumentTextResult.Refused($"{fileName} is in the old Word format; save it as .docx and add it again."),
      _ => DocumentTextResult.Refused($"{fileName} is not a format the factory reads; add a text file, a PDF or a Word .docx file."),
    };
    return result.Text is { } text && text.Trim().Length == 0
      ? DocumentTextResult.Refused($"{fileName} has no text the factory can read; a scanned document needs text recognition first.")
      : result;
  }

  private static DocumentTextResult Pdf(string fileName, byte[] bytes, int maxCharacters)
  {
    try
    {
      using var document = PdfDocument.Open(bytes);
      var text = new StringBuilder();
      foreach (var page in document.GetPages())
      {
        text.Append(ContentOrderTextExtractor.GetText(page, true).Trim()).Append("\n\n");
        if (text.Length > maxCharacters)
        {
          break;
        }
      }

      return new DocumentTextResult(Limit(text, maxCharacters), null);
    }
    catch (PdfDocumentEncryptedException)
    {
      return DocumentTextResult.Refused($"{fileName} is encrypted; add a copy without a password.");
    }
    catch (Exception e) when (IsUnreadable(e))
    {
      return Unreadable(fileName);
    }
  }

  // The paragraphs of the body, tables included, in order; w:t only, so deleted tracked changes (w:delText) stay out.
  private static DocumentTextResult Word(string fileName, byte[] bytes, int maxCharacters)
  {
    try
    {
      using var stream = new MemoryStream(bytes, writable: false);
      using var document = WordprocessingDocument.Open(stream, false, new OpenSettings { MaxCharactersInPart = MaxBytes * 4L });
      var body = document.MainDocumentPart?.Document?.Body;
      if (body is null)
      {
        return Unreadable(fileName);
      }

      var text = new StringBuilder();
      foreach (var paragraph in body.Descendants<Paragraph>())
      {
        foreach (var run in paragraph.Descendants<Text>())
        {
          text.Append(run.Text);
        }

        text.Append('\n');
        if (text.Length > maxCharacters)
        {
          break;
        }
      }

      return new DocumentTextResult(Limit(text, maxCharacters), null);
    }
    catch (Exception e) when (IsUnreadable(e))
    {
      return Unreadable(fileName);
    }
  }

  private static string Limit(StringBuilder text, int maxCharacters) =>
    text.Length > maxCharacters + 1 ? text.ToString(0, maxCharacters + 1) : text.ToString().TrimEnd();

  // A damaged or hostile file can fail in many ways inside the parsers; each one means "cannot be read".
  // Running out of memory and cancellation are not the file's fault and are not caught.
  private static bool IsUnreadable(Exception e) => e is not (OutOfMemoryException or OperationCanceledException);

  private static DocumentTextResult Unreadable(string fileName) =>
    DocumentTextResult.Refused($"{fileName} cannot be read; it may be damaged. Save it again or add its text as a text file.");
}
