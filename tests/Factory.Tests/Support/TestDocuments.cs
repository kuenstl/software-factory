using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace Factory.Tests.Support;

/// <summary>Real PDF and Word files for the tests of document context (REQ-037 AC11), built with the same libraries that read them.</summary>
public static class TestDocuments
{
  /// <summary>A PDF with one page per entry of <paramref name="pages"/>, each line of a page as a line of text.</summary>
  public static byte[] Pdf(params string[] pages)
  {
    var builder = new PdfDocumentBuilder();
    var font = builder.AddStandard14Font(Standard14Font.Helvetica);
    foreach (var text in pages)
    {
      var page = builder.AddPage(UglyToad.PdfPig.Content.PageSize.A4);
      var y = 780.0;
      foreach (var line in text.Split('\n'))
      {
        page.AddText(line, 12, new PdfPoint(40, y), font);
        y -= 16;
      }
    }

    return builder.Build();
  }

  /// <summary>A Word document with one paragraph per entry, a table cell, and a deleted tracked change.</summary>
  public static byte[] Word(string deleted, string tableCell, params string[] paragraphs)
  {
    using var stream = new MemoryStream();
    using (var document = WordprocessingDocument.Create(stream, WordprocessingDocumentType.Document))
    {
      var main = document.AddMainDocumentPart();
      var body = new Body();
      foreach (var paragraph in paragraphs)
      {
        body.Append(new Paragraph(new Run(new Text(paragraph))));
      }

      body.Append(new Table(new TableRow(new TableCell(new Paragraph(new Run(new Text(tableCell)))))));
      body.Append(new Paragraph(new DeletedRun(new Run(new DeletedText(deleted))) { Id = "1", Author = "dev" }));
      main.Document = new Document(body);
    }

    return stream.ToArray();
  }
}
