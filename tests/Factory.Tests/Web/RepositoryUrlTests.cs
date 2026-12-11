using Factory.Core;
using Factory.Web.Hosting;

namespace Factory.Tests.Web;

/// <summary>REQ-017 AC5.2, ADR-0057: the repository address a person copies from the browser or from git.</summary>
public sealed class RepositoryUrlTests
{
  [Theory]
  [InlineData("https://github.com/kuenstl/software-factory")]
  [InlineData("  https://github.com/kuenstl/software-factory.git  ")]
  [InlineData("https://github.com/kuenstl/software-factory/pull/12")]
  [InlineData("https://www.github.com/kuenstl/software-factory/")]
  [InlineData("git@github.com:kuenstl/software-factory.git")]
  public void TryParse_WhenGitHubDotCom_ShouldUseTheDefaultAddresses(string text)
  {
    Assert.True(RepositoryUrl.TryParse(text, out var url, out _));

    Assert.Equal(new RepositoryUrl(SourceControlSystem.GitHub, "kuenstl", "software-factory", "https://api.github.com", "https://github.com"), url);
    Assert.Equal("https://github.com/kuenstl/software-factory", url.BrowserUrl);
  }

  [Theory]
  [InlineData("https://github.example.test/team/shop", "https://github.example.test/api/v3", "https://github.example.test")]
  [InlineData("https://git.example.test:8443/team/shop.git", "https://git.example.test:8443/api/v3", "https://git.example.test:8443")]
  [InlineData("git@github.example.test:team/shop.git", "https://github.example.test/api/v3", "https://github.example.test")]
  public void TryParse_WhenAnotherHostNamesOwnerAndRepository_ShouldBeAnEnterpriseServer(string text, string api, string git)
  {
    Assert.True(RepositoryUrl.TryParse(text, out var url, out _));

    Assert.Equal(new RepositoryUrl(SourceControlSystem.GitHub, "team", "shop", api, git), url);
  }

  [Theory]
  [InlineData("https://bitbucket.example.test/scm/SHOP/webshop.git", "https://bitbucket.example.test")]
  [InlineData("https://bitbucket.example.test/projects/SHOP/repos/webshop/browse", "https://bitbucket.example.test")]
  [InlineData("https://example.test/bitbucket/scm/SHOP/webshop.git", "https://example.test/bitbucket")]
  [InlineData("https://example.test/bitbucket/projects/SHOP/repos/webshop/pull-requests", "https://example.test/bitbucket")]
  public void TryParse_WhenBitbucketDataCenter_ShouldTakeTheServerAndTheProject(string text, string baseUrl)
  {
    Assert.True(RepositoryUrl.TryParse(text, out var url, out _));

    Assert.Equal(new RepositoryUrl(SourceControlSystem.Bitbucket, "SHOP", "webshop", baseUrl, ""), url);
    Assert.Equal($"{baseUrl}/projects/SHOP/repos/webshop", url.BrowserUrl);
    Assert.True(RepositoryUrl.TryParse(url.BrowserUrl, out var again, out _));
    Assert.Equal(url, again);
  }

  [Fact]
  public void TryParse_WhenTheOwnerOnGitHubIsCalledScm_ShouldStillBeGitHub()
  {
    Assert.True(RepositoryUrl.TryParse("https://github.com/scm/foo/bar", out var url, out _));

    Assert.Equal((SourceControlSystem.GitHub, "scm", "foo"), (url.System, url.Owner, url.Name));
  }

  [Theory]
  [InlineData(null, "is empty")]
  [InlineData("  ", "is empty")]
  [InlineData("http://github.com/kuenstl/software-factory", "https://")]
  [InlineData("github.com/kuenstl/software-factory", "https://")]
  [InlineData("https://user:secret@github.com/kuenstl/software-factory", "https://")]
  [InlineData("https://github.com/kuenstl", "owner and a repository")]
  [InlineData("https://bitbucket.org/team/shop", "Bitbucket Cloud")]
  public void TryParse_WhenItIsNoRepositoryAddress_ShouldSayWhy(string? text, string named)
  {
    Assert.False(RepositoryUrl.TryParse(text, out var url, out var problem));

    Assert.Null(url);
    Assert.Contains(named, problem);
  }
}
