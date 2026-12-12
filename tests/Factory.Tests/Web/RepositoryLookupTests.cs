using Factory.Web.Hosting;

namespace Factory.Tests.Web;

/// <summary>REQ-017 AC5.2, ADR-nqp9: the wizard asks git whether a repository answers at the address.</summary>
public sealed class RepositoryLookupTests
{
  [Theory]
  [InlineData("https://github.com/kuenstl/software-factory/pull/12", "https://github.com/kuenstl/software-factory.git")]
  [InlineData("git@github.com:kuenstl/software-factory.git", "https://github.com/kuenstl/software-factory.git")]
  [InlineData("https://github.example.test:8443/team/shop", "https://github.example.test:8443/team/shop.git")]
  [InlineData("https://bitbucket.example.test/bitbucket/scm/SHOP/webshop.git", "https://bitbucket.example.test/bitbucket/scm/shop/webshop.git")]
  [InlineData("https://bitbucket.example.test/projects/SHOP/repos/webshop/browse", "https://bitbucket.example.test/scm/shop/webshop.git")]
  public void CloneUrl_WhenAnAddressIsParsed_ShouldBeWhereGitClonesFromOverHttps(string address, string expected)
  {
    Assert.True(RepositoryUrl.TryParse(address, out var url, out _));

    Assert.Equal(expected, url.CloneUrl);
  }

  [Theory]
  [InlineData("remote: Repository not found.\nfatal: repository 'https://github.com/a/b.git/' not found\n")]
  [InlineData("fatal: Authentication failed for 'https://bitbucket.example.test/scm/shop/webshop.git/'\n")]
  [InlineData("fatal: could not read Username for 'https://github.com': terminal prompts disabled\n")]
  [InlineData("fatal: unable to access 'https://git.example.test/a/b.git/': The requested URL returned error: 403\n")]
  public async Task LookUpAsync_WhenGitSaysTheRepositoryIsMissingOrNeedsASignIn_ShouldAnswerMissing(string error)
  {
    var lookup = new RepositoryLookup((_, _) => Task.FromResult(new GitAnswer(128, error)));

    var result = await lookup.LookUpAsync("https://github.com/a/b");

    Assert.Equal(RepositoryLookup.Missing, result.Answer);
    Assert.Contains("not found, or private", result.Detail);
  }

  [Fact]
  public async Task LookUpAsync_WhenGitCannotConnect_ShouldAnswerUnreachableWithGitsLastLine()
  {
    var lookup = new RepositoryLookup((_, _) => Task.FromResult(new GitAnswer(128, "fatal: unable to access 'https://git.example.test/a/b.git/': Failed to connect to git.example.test port 443\n")));

    var result = await lookup.LookUpAsync("https://git.example.test/a/b");

    Assert.Equal(RepositoryLookup.Unreachable, result.Answer);
    Assert.Equal("unable to access 'https://git.example.test/a/b.git/': Failed to connect to git.example.test port 443", result.Detail);
  }

  [Fact]
  public async Task LookUpAsync_WhenGitDoesNotAnswerInTime_ShouldAnswerUnreachableWithTheReason()
  {
    var lookup = new RepositoryLookup((_, _) => Task.FromResult(new GitAnswer(null, "git.example.test did not answer within 20 seconds.")));

    var result = await lookup.LookUpAsync("https://git.example.test/a/b");

    Assert.Equal(new RepositoryLookupResult(RepositoryLookup.Unreachable, "git.example.test did not answer within 20 seconds.", "https://git.example.test/a/b.git"), result);
  }

  [Fact]
  public async Task LookUpAsync_WhenGitFindsTheRepository_ShouldAnswerFoundWithoutDetail()
  {
    string? asked = null;
    var lookup = new RepositoryLookup((url, _) =>
    {
      asked = url;
      return Task.FromResult(new GitAnswer(0, ""));
    });

    var result = await lookup.LookUpAsync("  https://github.com/kuenstl/software-factory  \n");

    Assert.Equal(new RepositoryLookupResult(RepositoryLookup.Found, "", "https://github.com/kuenstl/software-factory.git"), result);
    Assert.Equal("https://github.com/kuenstl/software-factory.git", asked);
  }

  [Theory]
  [InlineData("")]
  [InlineData("https://bitbucket.org/team/shop")]
  [InlineData("https://github.com/kuenstl")]
  public async Task LookUpAsync_WhenTheAddressNamesNoRepository_ShouldAnswerInvalidWithoutAskingGit(string address)
  {
    var asked = false;
    var lookup = new RepositoryLookup((_, _) =>
    {
      asked = true;
      return Task.FromResult(new GitAnswer(0, ""));
    });

    var result = await lookup.LookUpAsync(address);

    Assert.Equal(RepositoryLookup.Invalid, result.Answer);
    Assert.StartsWith("repositoryUrl ", result.Detail);
    Assert.False(asked);
  }

  [Fact]
  public async Task ThisMachine_WhenTheServerCannotBeResolved_ShouldAnswerUnreachableWithoutPrompting()
  {
    // Real git; .invalid never resolves (RFC 6761), so this needs no network.
    var result = await RepositoryLookup.ThisMachine().LookUpAsync("https://git.example.invalid/team/shop");

    Assert.Equal(RepositoryLookup.Unreachable, result.Answer);
    Assert.NotEmpty(result.Detail);
  }
}
