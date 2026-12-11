using Factory.Core;
using Factory.Web.Hosting;
using Microsoft.Extensions.Configuration;

namespace Factory.Tests.Web;

/// <summary>REQ-031 AC6, REQ-017 AC5: what real mode still needs, from the configuration this machine sets.</summary>
public sealed class RealModeReadinessTests
{
  private static readonly Dictionary<string, string?> Complete = new()
  {
    ["Factory:Hosting"] = "Desktop",
    ["Factory:Secrets"] = "Protected",
    ["Factory:JiraProjectKey"] = "SHOP",
    ["Factory:Repository:Owner"] = "SHOP",
    ["Factory:Repository:Name"] = "webshop",
    ["Factory:Jira:BaseUrl"] = "https://jira.example.test",
    ["Factory:Bitbucket:BaseUrl"] = "https://bitbucket.example.test",
    ["Factory:TeamCity:BaseUrl"] = "https://teamcity.example.test",
    ["Factory:Executors:CopilotSdk:Enabled"] = "true",
  };

  private static SetupReport Check(Dictionary<string, string?> settings, params string[] stored) =>
    RealModeReadiness.Check(new ConfigurationBuilder().AddInMemoryCollection(settings).Build(), FactoryMode.Demo, "/data", "/data/settings.json", stored);

  private static Dictionary<string, string?> With(params (string Key, string? Value)[] changes)
  {
    var settings = new Dictionary<string, string?>(Complete);
    foreach (var (key, value) in changes)
    {
      settings[key] = value;
    }

    return settings;
  }

  [Fact]
  public void Check_WhenCopilotHasNoToken_ShouldStillBeReady()
  {
    // Without a stored token the Copilot CLI's signed-in user is used.
    var report = Check(Complete, "jira-token", "bitbucket-token", "teamcity-token");

    Assert.True(report.Ready);
    var copilot = Assert.Single(report.Secrets, s => s.Name == "copilot-token");
    Assert.Equal((false, false), (copilot.Required, copilot.Stored));
  }

  [Fact]
  public void Check_WhenAUrlIsNotHttps_ShouldNameIt()
  {
    var report = Check(With(("Factory:Jira:BaseUrl", "http://jira.example.test")), "jira-token", "bitbucket-token", "teamcity-token");

    Assert.Equal(["Jira base URL (https://…)"], report.Items.Single(i => i.Key == "issueTracker").Missing);
  }

  [Fact]
  public void Check_WhenGitHubIsSourceControlAndActionsTheBuildServer_ShouldNeedOneGitHubToken()
  {
    var report = Check(With(("Factory:SourceControl", "GitHub"), ("Factory:BuildServer", "GitHubActions")), "jira-token", "github-token");

    Assert.True(report.Ready);
    Assert.Equal(["jira-token", "github-token", "copilot-token"], report.Secrets.Select(s => s.Name));
    Assert.Equal("Source control (GitHub)", report.Items.Single(i => i.Key == "sourceControl").Name);
  }

  [Fact]
  public void Check_WhenTheRepositoryIsOnGitHubWithoutOwner_ShouldAskForTheOwner()
  {
    var report = Check(With(("Factory:SourceControl", "GitHub"), ("Factory:Repository:Owner", null)), "jira-token", "github-token", "teamcity-token");

    Assert.Equal(["repository owner and name"], report.Items.Single(i => i.Key == "sourceControl").Missing);
  }

  [Fact]
  public void Check_WhenRunByHandWithoutTheDesktopArguments_ShouldNameTheHostingProblems()
  {
    var report = Check(With(("Factory:Hosting", null), ("Factory:Secrets", null), ("Factory:Executors:BuildAgent:Enabled", "true")), "jira-token", "bitbucket-token", "teamcity-token");

    Assert.False(report.Ready);
    Assert.True(report.Items.All(i => i.Done));
    Assert.Equal(["Factory:Hosting=Laptop", "Factory:Secrets=Environment"], report.Hosting.Select(p => p.Split(' ')[0]));
  }

  [Fact]
  public void Check_WhenBothAgentsAreOn_ShouldShowClaudeInTheWizard()
  {
    var report = Check(With(("Factory:Executors:Claude:Enabled", "true")), "jira-token", "bitbucket-token", "teamcity-token");

    Assert.Equal("claude", report.Settings.Executor);
    Assert.False(report.Ready);
    Assert.Equal(["token anthropic-api-key"], report.Items.Single(i => i.Key == "tokens").Missing);
  }

  [Fact]
  public void HostingProblems_WhenTheBuildAgentRunsBehindADesktopBackend_ShouldNameIt()
  {
    var problems = RealMode.HostingProblems(
      new FactoryOptions { Hosting = FactoryHosting.Desktop, Secrets = SecretStore.Protected },
      new Factory.Executors.BuildAgent.BuildAgentExecutorOptions { Enabled = true });

    Assert.StartsWith("Factory:Executors:BuildAgent:Enabled", Assert.Single(problems));
  }
}
