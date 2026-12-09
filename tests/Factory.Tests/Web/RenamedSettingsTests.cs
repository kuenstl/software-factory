using Factory.Web.Hosting;
using Microsoft.Extensions.Configuration;

namespace Factory.Tests.Web;

/// <summary>REQ-032 AC7: a renamed setting stops the start with the new name instead of being ignored.</summary>
public class RenamedSettingsTests
{
  private static IConfiguration Settings(Dictionary<string, string?> values) => new ConfigurationBuilder().AddInMemoryCollection(values).Build();

  [Theory]
  [InlineData("Factory:BitbucketProjectKey", "Factory:Repository:Owner")]
  [InlineData("Factory:BitbucketRepositorySlug", "Factory:Repository:Name")]
  [InlineData("Factory:Executors:TeamCity:Enabled", "Factory:Executors:BuildAgent")]
  public void Check_WhenAnOldKeyIsSet_ShouldRefuseNamingTheNewKey(string old, string renamed)
  {
    var error = Assert.Throws<InvalidOperationException>(() => RenamedSettings.Check(Settings(new() { [old] = "x" })));

    Assert.Contains($"is now {renamed}", error.Message);
  }

  [Fact]
  public void Check_WhenOnlyNewKeysAreSet_ShouldPass()
  {
    var error = Record.Exception(() => RenamedSettings.Check(Settings(new() { ["Factory:Repository:Owner"] = "acme", ["Factory:Executors:BuildAgent:Enabled"] = "true" })));

    Assert.Null(error);
  }
}
