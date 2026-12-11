using Factory.Connectors.Bitbucket;
using Factory.Connectors.GitHub;
using Factory.Connectors.Http;
using Factory.Connectors.Jira;
using Factory.Connectors.TeamCity;
using Factory.Core;
using Factory.Executors.BuildAgent;
using Factory.Executors.Claude;
using Factory.Executors.Copilot;

namespace Factory.Web.Hosting;

/// <summary>One thing real mode needs, as the first-run wizard lists it (REQ-017 AC5, REQ-031 AC6).</summary>
/// <param name="Key">issueTracker, sourceControl, buildServer, executor or tokens.</param>
/// <param name="Missing">What is still missing, in plain words; empty when the item is done.</param>
public sealed record SetupItem(string Key, string Name, IReadOnlyList<string> Missing)
{
  public bool Done => Missing.Count == 0;
}

/// <summary>A token real mode reads from the protected store: its name, what it is for, and whether it is stored. Never its value.</summary>
/// <param name="Required">False for the Copilot token: without it the Copilot CLI's signed-in user is used.</param>
public sealed record SetupSecret(string Name, string For, bool Required, bool Stored);

/// <summary>What the wizard has entered so far, without tokens; also the input of <c>setup save</c>.</summary>
/// <param name="Mode">Demo or Production.</param>
/// <param name="SourceControl">Bitbucket or GitHub.</param>
/// <param name="BuildServer">TeamCity or GitHubActions.</param>
/// <param name="Executor">copilot-sdk or claude.</param>
public sealed record SetupSettings(
  string? Mode = null,
  string? JiraBaseUrl = null,
  string? JiraProjectKey = null,
  string? SourceControl = null,
  string? BitbucketBaseUrl = null,
  string? GitHubBaseUrl = null,
  string? GitHubGitUrl = null,
  string? RepositoryOwner = null,
  string? RepositoryName = null,
  string? BuildServer = null,
  string? TeamCityBaseUrl = null,
  string? Executor = null);

/// <summary>The answer of <c>setup check</c>: whether real mode could start on this machine, and what is missing.</summary>
/// <param name="Mode">The mode the backend would start in now.</param>
/// <param name="Hosting">Problems of the hosting or the secret store; the desktop app's arguments always avoid them.</param>
public sealed record SetupReport(
  string Mode,
  string DataDirectory,
  string SettingsFile,
  SetupSettings Settings,
  IReadOnlyList<SetupItem> Items,
  IReadOnlyList<SetupSecret> Secrets,
  IReadOnlyList<string> Hosting)
{
  /// <summary>Real mode would start: every item is done and the hosting is right.</summary>
  public bool Ready => Items.All(i => i.Done) && Hosting.Count == 0;
}

/// <summary>
/// What real mode (REQ-031) still needs on this machine, without starting it: the issue tracker, source
/// control, build server, executor and their tokens (REQ-017 AC5, REQ-031 AC6). It reads the
/// configuration this machine sets (<see cref="UserSettings.WithoutBundledSettings"/>) and only the
/// names of the stored secrets, never their values.
/// </summary>
public static class RealModeReadiness
{
  public const string CopilotExecutor = "copilot-sdk";
  public const string ClaudeExecutor = "claude";

  /// <param name="local">The configuration without the bundled settings.</param>
  /// <param name="mode">The mode the full configuration starts in.</param>
  /// <param name="storedSecrets">The names in the protected store.</param>
  public static SetupReport Check(IConfiguration local, FactoryMode mode, string dataDirectory, string settingsFile, IReadOnlyCollection<string> storedSecrets)
  {
    var factory = Bind<FactoryOptions>(local, FactoryOptions.Section);
    var jira = Bind<JiraOptions>(local, JiraOptions.Section);
    var bitbucket = Bind<BitbucketOptions>(local, BitbucketOptions.Section);
    var github = Bind<GitHubOptions>(local, GitHubOptions.Section);
    var teamCity = Bind<TeamCityOptions>(local, TeamCityOptions.Section);
    var copilot = Bind<CopilotSdkOptions>(local, CopilotSdkOptions.Section);
    var claude = Bind<ClaudeOptions>(local, ClaudeOptions.Section);
    var buildAgent = Bind<BuildAgentExecutorOptions>(local, BuildAgentExecutorOptions.Section);
    var usesGitHubSource = factory.SourceControl == SourceControlSystem.GitHub;
    var usesActions = factory.BuildServer == BuildServerSystem.GitHubActions;

    var tracker = new List<string>();
    Url(tracker, jira, "Jira base URL (https://…)");
    if (string.IsNullOrWhiteSpace(local[$"{FactoryOptions.Section}:{nameof(FactoryOptions.JiraProjectKey)}"]))
    {
      tracker.Add("Jira project key");
    }

    var source = new List<string>();
    if (usesGitHubSource)
    {
      Url(source, github, "GitHub API URL (https://…)");
    }
    else
    {
      Url(source, bitbucket, "Bitbucket base URL (https://…)");
    }

    if (string.IsNullOrWhiteSpace(local["Factory:Repository:Owner"]) || string.IsNullOrWhiteSpace(local["Factory:Repository:Name"]))
    {
      source.Add(usesGitHubSource ? "repository owner and name" : "repository project key and name");
    }

    var build = new List<string>();
    if (usesActions)
    {
      Url(build, github, "GitHub API URL (https://…)");
    }
    else
    {
      Url(build, teamCity, "TeamCity base URL (https://…)");
    }

    var executor = RealMode.ExecutorProblem(copilot, claude) is null ? [] : new List<string> { "Copilot or Claude as the agent" };

    var secrets = new List<SetupSecret>();
    void Need(string name, string purpose, bool required = true)
    {
      if (!string.IsNullOrWhiteSpace(name) && secrets.All(s => s.Name != name))
      {
        secrets.Add(new SetupSecret(name, purpose, required, storedSecrets.Contains(name)));
      }
    }

    Need(jira.TokenSecret, "Jira");
    if (usesGitHubSource || usesActions)
    {
      Need(github.TokenSecret, "GitHub (repository, Actions and issues)");
    }

    if (!usesGitHubSource)
    {
      Need(bitbucket.TokenSecret, "Bitbucket");
    }

    if (!usesActions)
    {
      Need(teamCity.TokenSecret, "TeamCity");
    }

    if (claude.Enabled)
    {
      Need(claude.ApiKeySecret, "Claude (Anthropic API key)");
    }

    if (copilot.Enabled)
    {
      Need(copilot.TokenSecret, "Copilot (optional: without it, the Copilot CLI's signed-in user)", required: false);
    }

    var tokens = secrets.Where(s => s.Required && !s.Stored).Select(s => $"token {s.Name}").ToList();

    return new SetupReport(
      mode.ToString(),
      dataDirectory,
      settingsFile,
      SettingsOf(local, factory, copilot, claude),
      [
        new SetupItem("issueTracker", "Issue tracker (Jira)", tracker),
        new SetupItem("sourceControl", usesGitHubSource ? "Source control (GitHub)" : "Source control (Bitbucket)", source),
        new SetupItem("buildServer", usesActions ? "Build server (GitHub Actions)" : "Build server (TeamCity)", build),
        new SetupItem("executor", "Agent", executor),
        new SetupItem("tokens", "Tokens", tokens),
      ],
      secrets,
      RealMode.HostingProblems(factory, buildAgent));
  }

  private static void Url(List<string> missing, ConnectorOptions options, string what)
  {
    try
    {
      options.BaseUri(what);
    }
    catch (InvalidOperationException)
    {
      missing.Add(what);
    }
  }

  // What the wizard shows in its fields: only what this machine set, so demo values never fill them.
  private static SetupSettings SettingsOf(IConfiguration local, FactoryOptions factory, CopilotSdkOptions copilot, ClaudeOptions claude) =>
    new(
      local["Factory:Mode"],
      local["Factory:Jira:BaseUrl"],
      local["Factory:JiraProjectKey"],
      factory.SourceControl.ToString(),
      local["Factory:Bitbucket:BaseUrl"],
      local["Factory:GitHub:BaseUrl"],
      local["Factory:GitHub:GitUrl"],
      local["Factory:Repository:Owner"],
      local["Factory:Repository:Name"],
      factory.BuildServer.ToString(),
      local["Factory:TeamCity:BaseUrl"],
      claude.Enabled ? ClaudeExecutor : copilot.Enabled ? CopilotExecutor : null);

  private static T Bind<T>(IConfiguration configuration, string section)
    where T : new() =>
    configuration.GetSection(section).Get<T>() ?? new T();
}
