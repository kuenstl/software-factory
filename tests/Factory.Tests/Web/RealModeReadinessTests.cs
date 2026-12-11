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

  private static readonly string[] GitHubOnly = ["github-token"];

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
  public void Check_WhenGitHubIssuesIsTheTrackerWithGitHubEverywhere_ShouldNeedOnlyTheGitHubToken()
  {
    var report = Check(With(
      ("Factory:IssueTracker", "GitHubIssues"), ("Factory:JiraProjectKey", null), ("Factory:Jira:BaseUrl", null),
      ("Factory:SourceControl", "GitHub"), ("Factory:BuildServer", "GitHubActions")), GitHubOnly);

    Assert.True(report.Ready);
    Assert.Equal(["github-token", "copilot-token"], report.Secrets.Select(s => s.Name));
    Assert.Equal("GitHub (issues, repository, Actions)", report.Secrets[0].For);
    Assert.Equal(("Issue tracker (GitHub Issues)", "GitHubIssues"), (report.Items.Single(i => i.Key == "issueTracker").Name, report.Settings.IssueTracker));
  }

  [Fact]
  public void Check_WhenGitHubIssuesHasNoRepository_ShouldAskForIt()
  {
    var report = Check(With(("Factory:IssueTracker", "GitHubIssues"), ("Factory:Repository:Owner", null)), "github-token", "bitbucket-token", "teamcity-token");

    Assert.Equal(["repository of the issues (owner and name)"], report.Items.Single(i => i.Key == "issueTracker").Missing);
    Assert.DoesNotContain(report.Secrets, s => s.Name == "jira-token");
  }

  [Fact]
  public void Check_WhenGitHubEnterpriseHasNoGitAddress_ShouldAskForIt()
  {
    var enterprise = With(("Factory:SourceControl", "GitHub"), ("Factory:GitHub:BaseUrl", "https://github.example.test/api/v3"));

    var missing = Check(enterprise, "jira-token", "github-token", "teamcity-token").Items.Single(i => i.Key == "sourceControl").Missing;
    enterprise["Factory:GitHub:GitUrl"] = "https://github.example.test";
    var ready = Check(enterprise, "jira-token", "github-token", "teamcity-token");

    Assert.Equal(["GitHub Enterprise Server's address for git (https://…)"], missing);
    Assert.True(ready.Ready);
  }

  [Fact]
  public void Check_WhenTheModeIsOverridden_ShouldNotBeReady()
  {
    var report = RealModeReadiness.Check(
      new ConfigurationBuilder().AddInMemoryCollection(Complete).Build(), FactoryMode.Demo, "/data", "/data/settings.json",
      ["jira-token", "bitbucket-token", "teamcity-token"], [UserSettings.ModeKey]);

    Assert.True(report.Items.All(i => i.Done));
    Assert.False(report.Ready);
    Assert.Equal([UserSettings.ModeKey], report.Overridden);
  }

  [Fact]
  public void Overridden_WhenAnEnvironmentVariableSetsTheMode_ShouldNameOnlyThatSetting()
  {
    var dir = Directory.CreateTempSubdirectory();
    try
    {
      var configuration = new ConfigurationManager();
      configuration.AddJsonFile(Path.Combine(dir.FullName, "appsettings.json"), optional: true);
      configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Factory:DataDirectory"] = dir.FullName });
      UserSettings.AddTo(configuration, dir.FullName);
      configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Factory:Mode"] = "Demo", ["Factory:Hosting"] = "Desktop" });

      Assert.Equal([UserSettings.ModeKey], UserSettings.Overridden(configuration));
    }
    finally
    {
      dir.Delete(recursive: true);
    }
  }

  [Fact]
  public void Overridden_WhenTheSettingsFileWasNotAdded_ShouldBeEmpty()
  {
    Assert.Empty(UserSettings.Overridden(new ConfigurationBuilder().AddInMemoryCollection(Complete)));
  }

  [Fact]
  public void HostingProblems_WhenTheBuildAgentRunsBehindADesktopBackend_ShouldNameIt()
  {
    var problems = RealMode.HostingProblems(
      new FactoryOptions { Hosting = FactoryHosting.Desktop, Secrets = SecretStore.Protected },
      new Factory.Executors.BuildAgent.BuildAgentExecutorOptions { Enabled = true });

    Assert.StartsWith("Factory:Executors:BuildAgent:Enabled", Assert.Single(problems));
  }

  private static readonly AgentTool CopilotCli = new("copilot-sdk", "Copilot CLI", true, "/bin/copilot", "1", null);

  private static SetupReport CheckWithAgents(Dictionary<string, string?> settings, AgentTool[] agents, params string[] stored) =>
    RealModeReadiness.Check(new ConfigurationBuilder().AddInMemoryCollection(settings).Build(), FactoryMode.Demo, "/data", "/data/settings.json", stored, null, agents);

  [Fact]
  public void Check_WhenClaudeUsesTheCli_ShouldAskForNoApiKey()
  {
    var settings = With(("Factory:Executors:CopilotSdk:Enabled", "false"), ("Factory:Executors:Claude:Enabled", "true"), ("Factory:Executors:Claude:Runtime", "Cli"));

    var report = Check(settings, "jira-token", "bitbucket-token", "teamcity-token");

    Assert.True(report.Ready);
    Assert.DoesNotContain(report.Secrets, s => s.Name == "anthropic-api-key");
    Assert.Equal("Cli", report.Settings.ClaudeRuntime);
  }

  [Fact]
  public void Check_WhenClaudeKeepsTheApiKeyRuntime_ShouldStillAskForTheKey()
  {
    var settings = With(("Factory:Executors:CopilotSdk:Enabled", "false"), ("Factory:Executors:Claude:Enabled", "true"));

    var report = Check(settings, "jira-token", "bitbucket-token", "teamcity-token");

    Assert.False(report.Ready);
    Assert.Contains(report.Secrets, s => s is { Name: "anthropic-api-key", Required: true });
  }

  [Fact]
  public void Check_WhenTheChosenCliToolsAreMissingOrSignedOut_ShouldNameWhatToDo()
  {
    var settings = With(("Factory:Executors:Claude:Enabled", "true"), ("Factory:Executors:Claude:Runtime", "Cli"));
    var missing = new AgentTool("claude", "Claude CLI", false, "", "", null);
    var signedOut = new AgentTool("claude", "Claude CLI", true, "/bin/claude", "2", false);

    Assert.Equal(
      ["the Copilot CLI (install it and sign in)", "the Claude CLI (install it and run `claude auth login`)"],
      CheckWithAgents(settings, [new("copilot-sdk", "Copilot CLI", false, "", "", null), missing]).Items.Single(i => i.Key == "executor").Missing);
    Assert.Equal(
      ["a Claude CLI login (run `claude auth login`)"],
      CheckWithAgents(settings, [CopilotCli, signedOut]).Items.Single(i => i.Key == "executor").Missing);
  }

  [Fact]
  public void Check_WhenCopilotHasAChosenCliPath_ShouldNotNeedItOnThePath()
  {
    var settings = With(("Factory:Executors:CopilotSdk:CliPath", "/opt/copilot"));

    var report = CheckWithAgents(settings, [new("copilot-sdk", "Copilot CLI", false, "", "", null)], "jira-token", "bitbucket-token", "teamcity-token");

    Assert.True(report.Ready);
    Assert.Equal("/opt/copilot", report.Settings.CopilotCliPath);
  }

  [Theory]
  [InlineData("GitHub", "Factory:GitHub:BaseUrl", null, null, "https://github.com/team/shop")]
  [InlineData("GitHub", "Factory:GitHub:GitUrl", "https://git.example.test", null, "https://git.example.test/team/shop")]
  [InlineData("Bitbucket", "Factory:Bitbucket:BaseUrl", "https://bitbucket.example.test/", null, "https://bitbucket.example.test/projects/team/repos/shop")]
  public void Check_WhenARepositoryIsSet_ShouldShowItAsOneAddress(string source, string key, string? value, string? unused, string address)
  {
    _ = unused;
    var settings = new Dictionary<string, string?> { ["Factory:SourceControl"] = source, ["Factory:Repository:Owner"] = "team", ["Factory:Repository:Name"] = "shop", [key] = value ?? "https://api.github.com" };

    Assert.Equal(address, Check(settings).Settings.RepositoryUrl);
  }
}
