using System.Text.Json.Nodes;
using Factory.Tests.Support;
using Factory.Web.Hosting;
using Microsoft.Extensions.Configuration;

namespace Factory.Tests.Web;

/// <summary>REQ-017 AC5, REQ-031 AC6, ADR-0053: <c>Factory.Web setup check|save</c> and the settings file.</summary>
public sealed class SetupCommandTests : IDisposable
{
  private readonly SetupMachine _machine = new();

  public void Dispose() => _machine.Dispose();

  [Theory]
  [InlineData]
  [InlineData("save", "now")]
  [InlineData("remove")]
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
}
