using System.Text.Json.Nodes;
using Factory.Tests.Support;
using Factory.Web.Hosting;
using Microsoft.Extensions.Configuration;

namespace Factory.Tests.Web;

/// <summary>REQ-017 AC5, REQ-031 AC6, ADR-0054: <c>Factory.Web setup check|save</c> and the settings file.</summary>
public sealed class SetupCommandTests : IDisposable
{
  private readonly SetupMachine _machine = new();

  public void Dispose() => _machine.Dispose();

  [Theory]
  [InlineData]
  [InlineData("save", "now")]
  [InlineData("remove")]
  [InlineData("check", "--fast")]
  public async Task RunAsync_WhenTheArgumentsAreWrong_ShouldPrintTheUsage(params string[] words)
  {
    var (exit, _, error) = await _machine.SetupAsync("", words);

    Assert.Equal(2, exit);
    Assert.Contains(SetupCommand.Usage, error);
  }

  [Fact]
  public async Task SaveAsync_WhenTheFileHasOtherSettings_ShouldKeepThemAndRemoveAnEmptiedOne()
  {
    await File.WriteAllTextAsync(_machine.SettingsFile, """{ "Factory": { "Executors": { "Claude": { "Effort": "max" } }, "JiraProjectKey": "OLD" }, "Logging": { "LogLevel": { "Default": "Debug" } } }""");

    var problems = await SetupCommand.SaveAsync("""{ "jiraProjectKey": "", "executor": "claude" }""", _machine.SettingsFile);

    Assert.Empty(problems);
    var saved = JsonNode.Parse(await File.ReadAllTextAsync(_machine.SettingsFile))!;
    Assert.Equal("max", (string?)saved["Factory"]!["Executors"]!["Claude"]!["Effort"]);
    Assert.True((bool?)saved["Factory"]!["Executors"]!["Claude"]!["Enabled"]);
    Assert.False((bool?)saved["Factory"]!["Executors"]!["CopilotSdk"]!["Enabled"]);
    Assert.Null(saved["Factory"]!["JiraProjectKey"]);
    Assert.Equal("Debug", (string?)saved["Logging"]!["LogLevel"]!["Default"]);
  }

  [Fact]
  public async Task SaveAsync_WhenOnlyTheModeIsGiven_ShouldLeaveTheSystemsAsTheyAre()
  {
    await SetupCommand.SaveAsync("""{ "jiraBaseUrl": "https://jira.example.test" }""", _machine.SettingsFile);

    await SetupCommand.SaveAsync("""{ "mode": "Production" }""", _machine.SettingsFile);

    var saved = JsonNode.Parse(await File.ReadAllTextAsync(_machine.SettingsFile))!["Factory"]!;
    Assert.Equal(("Production", "https://jira.example.test"), ((string?)saved["Mode"], (string?)saved["Jira"]!["BaseUrl"]));
    Assert.Null(saved["Bitbucket"]);
  }

  [Fact]
  public async Task SaveAsync_WhenTheJsonIsBroken_ShouldSaySoAndWriteNothing()
  {
    var problems = await SetupCommand.SaveAsync("{ mode: ", _machine.SettingsFile);

    Assert.Contains("not valid JSON", Assert.Single(problems));
    Assert.False(File.Exists(_machine.SettingsFile));
  }

  [Fact]
  public async Task SaveAsync_WhenSaved_ShouldBeReadableOnlyByTheUser()
  {
    Assert.Empty(await SetupCommand.SaveAsync("""{ "mode": "Demo" }""", _machine.SettingsFile));

    if (!OperatingSystem.IsWindows())
    {
      Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(_machine.SettingsFile));
    }
  }

  [Fact]
  public void Validate_WhenEveryChoiceIsUnknown_ShouldNameEachOne()
  {
    var problems = SetupCommand.Validate(new SetupSettings(Mode: "Live", SourceControl: "GitLab", BuildServer: "Jenkins", Executor: "build-agent", TeamCityBaseUrl: "teamcity"));

    Assert.Equal(["mode", "sourceControl", "buildServer", "executor", "teamCityBaseUrl"], problems.Select(p => p.Split(' ')[0]));
  }

  [Fact]
  public async Task RunAsync_WhenCheckedWithoutAgents_ShouldNotStartTheirTools()
  {
    var started = 0;
    _machine.Detection = new AgentDetection(c => "/bin/" + c, (_, _) =>
    {
      Interlocked.Increment(ref started);
      return "1.0";
    });

    var (exit, output, _) = await _machine.SetupAsync("", "check", SetupCommand.WithoutAgents);

    Assert.Equal((0, 0), (exit, started));
    Assert.Empty(JsonNode.Parse(output)!["agents"]!.AsArray());
  }

  [Fact]
  public async Task RunAsync_WhenSaveSucceeds_ShouldNameTheFile()
  {
    var (exit, output, _) = await _machine.SetupAsync("""{ "mode": "Demo" }""", "save");

    Assert.Equal(0, exit);
    Assert.Contains(_machine.SettingsFile, output);
  }

  [Fact]
  public void AddTo_WhenTheFileExists_ShouldOverrideTheBundledSettingsButNotTheArguments()
  {
    File.WriteAllText(_machine.SettingsFile, """{ "Factory": { "Mode": "Production", "JiraProjectKey": "SHOP", "Hosting": "Laptop" } }""");

    var configuration = _machine.Configuration();

    Assert.Equal(("Production", "SHOP", "Desktop"), (configuration["Factory:Mode"], configuration["Factory:JiraProjectKey"], configuration["Factory:Hosting"]));
  }

  [Theory]
  [InlineData("{ \"Factory\": ", "Fix or delete it")]
  [InlineData("[1, 2]", "top level is not an object")]
  [InlineData("{ \"Factory\": \"Demo\" }", "'Factory' is not an object")]
  [InlineData("{ \"Factory\": { \"Jira\": 3 } }", "'Jira' is not an object")]
  public async Task SaveAsync_WhenTheSettingsFileIsBroken_ShouldSaySoAndLeaveItAsItIs(string content, string reason)
  {
    await File.WriteAllTextAsync(_machine.SettingsFile, content);

    var problems = await SetupCommand.SaveAsync("""{ "mode": "Production", "jiraBaseUrl": "https://jira.example.test" }""", _machine.SettingsFile);

    var problem = Assert.Single(problems);
    Assert.Contains("cannot be updated", problem);
    Assert.Contains(reason, problem, StringComparison.OrdinalIgnoreCase);
    Assert.Equal(content, await File.ReadAllTextAsync(_machine.SettingsFile));
  }

  [Fact]
  public async Task SaveAsync_WhenGitHubIssuesIsChosen_ShouldWriteTheTrackerAndItsRepository()
  {
    var problems = await SetupCommand.SaveAsync("""{ "issueTracker": "GitHubIssues", "issueRepositoryOwner": "acme", "issueRepositoryName": "webshop" }""", _machine.SettingsFile);

    Assert.Empty(problems);
    var saved = JsonNode.Parse(await File.ReadAllTextAsync(_machine.SettingsFile))!["Factory"]!;
    Assert.Equal(("GitHubIssues", "acme", "webshop"), ((string?)saved["IssueTracker"], (string?)saved["IssueRepository"]!["Owner"], (string?)saved["IssueRepository"]!["Name"]));
  }

  [Fact]
  public void Validate_WhenTheIssueTrackerIsUnknown_ShouldNameIt()
  {
    var problems = SetupCommand.Validate(new SetupSettings(IssueTracker: "YouTrack"));

    Assert.Equal(["issueTracker"], problems.Select(p => p.Split(' ')[0]));
  }

  [Fact]
  public void AddTo_WhenThereIsNoFile_ShouldKeepTheBundledSettings()
  {
    var configuration = _machine.Configuration();

    Assert.Equal(("Demo", "ACME"), (configuration["Factory:Mode"], configuration["Factory:JiraProjectKey"]));
  }

  [Fact]
  public void AddTo_WhenTheConfigurationHasNoJsonFile_ShouldPutTheFileFirst()
  {
    var configuration = new ConfigurationManager();
    configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Factory:DataDirectory"] = _machine.DataDirectory, ["Factory:Mode"] = "Demo" });
    File.WriteAllText(_machine.SettingsFile, """{ "Factory": { "Mode": "Production" } }""");

    UserSettings.AddTo(configuration, _machine.DataDirectory);

    Assert.Equal("Demo", configuration["Factory:Mode"]);
  }

  [Fact]
  public void Expand_WhenAGitHubAddressIsGiven_ShouldDefaultTheIssuesAndTheBuildsToGitHub()
  {
    var s = SetupCommand.Expand(new SetupSettings(RepositoryUrl: "https://github.example.test/team/shop"));

    Assert.Equal(
      ("GitHub", "team", "shop", "https://github.example.test/api/v3", "https://github.example.test", "GitHubIssues", "GitHubActions", ""),
      (s.SourceControl, s.RepositoryOwner, s.RepositoryName, s.GitHubBaseUrl, s.GitHubGitUrl, s.IssueTracker, s.BuildServer, s.BitbucketBaseUrl));
  }

  [Fact]
  public void Expand_WhenAFieldIsGivenToo_ShouldKeepTheFieldOverTheAddress()
  {
    var s = SetupCommand.Expand(new SetupSettings(RepositoryUrl: "https://github.com/team/shop", IssueTracker: "Jira", BuildServer: "TeamCity", RepositoryName: "other"));

    Assert.Equal(("Jira", "TeamCity", "other", ""), (s.IssueTracker, s.BuildServer, s.RepositoryName, s.GitHubGitUrl));
  }

  [Fact]
  public void Expand_WhenBitbucketCodeHasGitHubIssues_ShouldKeepTheGitHubAddressesForTheIssues()
  {
    var s = SetupCommand.Expand(new SetupSettings(RepositoryUrl: "https://bitbucket.example.test/scm/SHOP/webshop.git", IssueRepositoryUrl: "https://github.com/team/tickets"));

    Assert.Equal(
      ("Bitbucket", "SHOP", "webshop", "https://bitbucket.example.test", "GitHubIssues", "team", "tickets", "https://api.github.com", "TeamCity"),
      (s.SourceControl, s.RepositoryOwner, s.RepositoryName, s.BitbucketBaseUrl, s.IssueTracker, s.IssueRepositoryOwner, s.IssueRepositoryName, s.GitHubBaseUrl, s.BuildServer));
  }

  [Fact]
  public void Expand_WhenBitbucketCodeHasJira_ShouldClearTheGitHubAddresses()
  {
    var s = SetupCommand.Expand(new SetupSettings(RepositoryUrl: "https://bitbucket.example.test/scm/SHOP/webshop.git"));

    Assert.Equal(("Jira", "", ""), (s.IssueTracker, s.GitHubBaseUrl, s.GitHubGitUrl));
  }

  [Fact]
  public void Expand_WhenNoAddressIsGiven_ShouldChangeNothing()
  {
    var given = new SetupSettings(Mode: "Demo", JiraBaseUrl: "https://jira.example.test");

    Assert.Equal(given, SetupCommand.Expand(given));
  }

  [Fact]
  public async Task SaveAsync_WhenTheAgentsAreChosen_ShouldWriteTheCliPathsAndTheClaudeRuntime()
  {
    var problems = await SetupCommand.SaveAsync("""{ "executor": "claude", "claudeRuntime": "Cli", "claudeCliPath": "/usr/bin/claude", "copilotCliPath": "/usr/bin/copilot" }""", _machine.SettingsFile);

    Assert.Empty(problems);
    var executors = JsonNode.Parse(await File.ReadAllTextAsync(_machine.SettingsFile))!["Factory"]!["Executors"]!;
    Assert.Equal(("Cli", "/usr/bin/claude", "/usr/bin/copilot"), ((string?)executors["Claude"]!["Runtime"], (string?)executors["Claude"]!["CliPath"], (string?)executors["CopilotSdk"]!["CliPath"]));
  }

  [Fact]
  public void Validate_WhenTheClaudeRuntimeIsUnknown_ShouldNameIt()
  {
    var problems = SetupCommand.Validate(new SetupSettings(ClaudeRuntime: "Sdk"));

    Assert.StartsWith("claudeRuntime must be Cli or ApiKey", Assert.Single(problems));
  }
}
