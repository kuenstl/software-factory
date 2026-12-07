using Factory.Tests.Support;
using Factory.Web.Hosting;

namespace Factory.Tests.Web;

/// <summary>REQ-020: the web UI's folder may appear after the backend started.</summary>
public sealed class LateDirectoryFileProviderTests : IDisposable
{
  private readonly TempDirectory _temp = new();

  public void Dispose() => _temp.Dispose();

  [Fact]
  public void Provider_WhenTheFolderIsMissing_ShouldAnswerNotFound()
  {
    using var provider = new LateDirectoryFileProvider(Path.Combine(_temp.Path, "ui"));

    Assert.False(provider.GetFileInfo("index.html").Exists);
    Assert.False(provider.GetDirectoryContents("").Exists);
    Assert.False(provider.Watch("*.js").HasChanged);
  }

  [Fact]
  public void Provider_WhenTheFolderAppearsLater_ShouldServeItsFiles()
  {
    var root = Path.Combine(_temp.Path, "ui");
    using var provider = new LateDirectoryFileProvider(root);
    Assert.False(provider.GetFileInfo("index.html").Exists);

    Directory.CreateDirectory(root);
    File.WriteAllText(Path.Combine(root, "index.html"), "<html></html>");

    Assert.True(provider.GetFileInfo("index.html").Exists);
    Assert.Contains(provider.GetDirectoryContents(""), f => f.Name == "index.html");
    Assert.NotNull(provider.Watch("index.html"));
  }
}
