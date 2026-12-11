using System.IO.Compression;
using Factory.Connectors.Documents;
using Factory.Tests.Support;

namespace Factory.Tests.Connectors;

/// <summary>REQ-037 AC11: the text of PDF and Word files added as refinement context.</summary>
public sealed class DocumentTextTests
{
  [Fact]
  public void Read_WhenThePdfHasTwoPages_ShouldReturnTheTextOfBothInOrder()
  {
    var result = DocumentText.Read("limits.pdf", TestDocuments.Pdf("Targets stay between 5 and 30 degrees", "Night mode lowers by 3 degrees"), 1000);

    Assert.Null(result.Problem);
    Assert.Contains("Targets stay between 5 and 30 degrees", result.Text);
    Assert.True(result.Text!.IndexOf("Targets", StringComparison.Ordinal) < result.Text.IndexOf("Night mode", StringComparison.Ordinal));
  }

  [Fact]
  public void Read_WhenTheWordDocumentHasATableAndADeletedChange_ShouldReadParagraphsAndCellsButNotTheDeletion()
  {
    var result = DocumentText.Read("installer.docx", TestDocuments.Word("REMOVED TEXT", "Cell text", "First paragraph", "Second paragraph"), 1000);

    Assert.Equal("First paragraph\nSecond paragraph\nCell text", result.Text);
  }

  [Fact]
  public void Read_WhenTheTextIsLongerThanTheLimit_ShouldStopOneCharacterAfterIt()
  {
    var paragraphs = Enumerable.Range(0, 200).Select(i => $"Paragraph {i} with some words").ToArray();

    var result = DocumentText.Read("long.docx", TestDocuments.Word("", "", paragraphs), 100);

    Assert.Equal(101, result.Text!.Length);
  }

  [Fact]
  public void Read_WhenThePdfHasNoText_ShouldSayItHasNoText()
  {
    var result = DocumentText.Read("scan.pdf", TestDocuments.Pdf(" "), 1000);

    Assert.Contains("no text", result.Problem);
  }

  [Theory]
  [InlineData("old.doc", "old Word format")]
  [InlineData("notes.odt", "not a format the factory reads")]
  public void Read_WhenTheFormatIsNotRead_ShouldSaySo(string name, string problem)
  {
    Assert.Contains(problem, DocumentText.Read(name, [1, 2, 3], 1000).Problem);
  }

  [Theory]
  [InlineData("broken.pdf")]
  [InlineData("broken.docx")]
  public void Read_WhenTheFileIsDamaged_ShouldSayItCannotBeRead(string name)
  {
    Assert.Contains("cannot be read", DocumentText.Read(name, "this is not a document"u8.ToArray(), 1000).Problem);
  }

  [Fact]
  public void Read_WhenTheZipHasNoWordDocument_ShouldSayItCannotBeRead()
  {
    using var stream = new MemoryStream();
    using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
    {
      using var writer = new StreamWriter(zip.CreateEntry("readme.txt").Open());
      writer.Write("not word");
    }

    Assert.Contains("cannot be read", DocumentText.Read("fake.docx", stream.ToArray(), 1000).Problem);
  }

  [Fact]
  public void Read_WhenTheFileIsLargerThanTenMegabytes_ShouldRefuseWithoutReadingIt()
  {
    Assert.Contains("larger than 10 MB", DocumentText.Read("big.pdf", new byte[DocumentText.MaxBytes + 1], 1000).Problem);
  }

  [Theory]
  [InlineData("a.PDF", true)]
  [InlineData("a.docx", true)]
  [InlineData("a.doc", true)]
  [InlineData("a.md", false)]
  public void IsDocument_WhenAskedByExtension_ShouldKnowTheDocumentFormats(string name, bool expected) =>
    Assert.Equal(expected, DocumentText.IsDocument(name));
}
