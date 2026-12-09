using System.Text.Json;
using Factory.Tests.Support;

namespace Factory.Tests.Documentation;

/// <summary>
/// QUAL-012: the repository is MIT-licensed, every bundled third-party asset and every
/// package compiled into the built UI has its notice, and the UI build ships the notices.
/// </summary>
public class LicenseNoticesTests
{
  private static readonly string Notices = File.ReadAllText(RepositoryRoot.Combine("THIRD-PARTY-NOTICES.md"));

  [Fact]
  public void License_WhenRead_ShouldBeTheMitLicense()
  {
    var license = File.ReadAllText(RepositoryRoot.Combine("LICENSE"));

    Assert.StartsWith("MIT License", license, StringComparison.Ordinal);
    Assert.Contains("Permission is hereby granted, free of charge", license, StringComparison.Ordinal);
  }

  [Fact]
  public void BundledFonts_WhenChecked_ShouldHaveTheirLicenseFileAndANotice()
  {
    var fonts = RepositoryRoot.Combine("ui", "src", "styles", "fonts");

    Assert.NotEmpty(Directory.EnumerateFiles(fonts, "*.woff2"));
    Assert.All(Directory.EnumerateFiles(fonts, "*.woff2"), font => Assert.StartsWith("geist-", Path.GetFileName(font), StringComparison.Ordinal));
    Assert.True(File.Exists(Path.Combine(fonts, "OFL-Geist.txt")));
    Assert.Contains("SIL Open Font License 1.1", Notices, StringComparison.Ordinal);
  }

  [Theory]
  [InlineData("Lucide icons", "ISC License")]
  [InlineData("svelte ", "Svelte Contributors")]
  [InlineData("@sveltejs/kit ", "https://github.com/sveltejs/kit/graphs/contributors")]
  [InlineData("devalue ", "https://github.com/rich-harris/devalue/graphs/contributors")]
  public void BundledPackage_WhenListed_ShouldCarryItsLicenseText(string heading, string copyrightHolder)
  {
    Assert.Contains("### " + heading, Notices, StringComparison.Ordinal);
    Assert.Contains(copyrightHolder, Notices, StringComparison.Ordinal);
  }

  [Fact]
  public void UiBuild_WhenRun_ShouldCopyTheNoticesNextToTheBundle()
  {
    using var package = JsonDocument.Parse(File.ReadAllText(RepositoryRoot.Combine("ui", "package.json")));
    var build = package.RootElement.GetProperty("scripts").GetProperty("build").GetString();
    var script = File.ReadAllText(RepositoryRoot.Combine("ui", "scripts", "copy-notices.mjs"));

    Assert.Contains("node scripts/copy-notices.mjs", build, StringComparison.Ordinal);
    Assert.Contains("'LICENSE', 'THIRD-PARTY-NOTICES.md'", script, StringComparison.Ordinal);
    Assert.Contains("src/Factory.Web/wwwroot/ui/", script, StringComparison.Ordinal);
  }
}
