using Factory.Core.Secrets;
using Factory.Web.Hosting;

namespace Factory.Tests.Executors;

/// <summary>QUAL-001, QUAL-005: processes that may run an agent's code get no secrets.</summary>
public class ChildEnvironmentTests
{
  [Theory]
  [InlineData("FACTORY_SECRET_JIRA_TOKEN")]
  [InlineData("factory_secret_anything")]
  [InlineData("COPILOT_GITHUB_TOKEN")]
  [InlineData("GH_TOKEN")]
  [InlineData("AWS_SECRET_ACCESS_KEY")]
  [InlineData("DB_PASSWORD")]
  [InlineData("OPENAI_API_KEY")]
  [InlineData("ConnectionStrings__Factory")]
  [InlineData("SSH_AUTH_SOCK")]
  public void IsSecret_WhenTheNameLooksLikeACredential_ShouldBeTrue(string name) => Assert.True(ChildEnvironment.IsSecret(name));

  [Theory]
  [InlineData("PATH")]
  [InlineData("HOME")]
  [InlineData("DOTNET_CLI_TELEMETRY_OPTOUT")]
  [InlineData("GIT_TERMINAL_PROMPT")]
  public void IsSecret_WhenTheNameIsOrdinary_ShouldBeFalse(string name) => Assert.False(ChildEnvironment.IsSecret(name));

  [Fact]
  public void Scrub_WhenGivenAnEnvironment_ShouldRemoveOnlyTheSecrets()
  {
    var environment = new Dictionary<string, string?> { ["PATH"] = "/bin", [EnvironmentSecretProvider.VariableName("jira-token")] = "x", ["GITHUB_TOKEN"] = "y" };

    ChildEnvironment.Scrub(environment);

    Assert.Equal(["PATH"], environment.Keys);
  }

  [Fact]
  public void VariableName_WhenASecretIsNamed_ShouldBeOneTheChildEnvironmentRemoves() =>
    Assert.True(ChildEnvironment.IsSecret(EnvironmentSecretProvider.VariableName("bitbucket-token")));

  [Fact]
  public void Current_WhenRead_ShouldHoldThisProcesssVariablesWithoutSecrets()
  {
    var current = ChildEnvironment.Current();

    Assert.NotEmpty(current);
    Assert.DoesNotContain(current.Keys, ChildEnvironment.IsSecret);
  }
}
