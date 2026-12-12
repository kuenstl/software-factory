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
/// <param name="IssueTracker">Jira or GitHubIssues (REQ-039).</param>
/// <param name="IssueRepositoryOwner">GitHub Issues: the owner of the repository whose issues are the tickets; empty means the code repository.</param>
/// <param name="SourceControl">Bitbucket or GitHub.</param>
/// <param name="BuildServer">TeamCity or GitHubActions.</param>
/// <param name="Executor">copilot-sdk or claude.</param>
/// <param name="RepositoryUrl">The code repository as the browser shows it (<see cref="Hosting.RepositoryUrl"/>); <c>save</c> expands it into the system, owner, name and addresses it names.</param>
/// <param name="IssueRepositoryUrl">GitHub Issues of another repository than the code; empty means the code repository's issues.</param>
/// <param name="CopilotCliPath">The installed Copilot CLI the SDK drives, with its signed-in user.</param>
/// <param name="ClaudeRuntime">Cli (the installed Claude CLI and its login) or ApiKey (the Anthropic API with a stored key).</param>
/// <param name="ClaudeCliPath">The installed Claude CLI.</param>
public sealed record SetupSettings(
  string? Mode = null,
  string? IssueTracker = null,
  string? JiraBaseUrl = null,
  string? JiraProjectKey = null,
  string? IssueRepositoryOwner = null,
  string? IssueRepositoryName = null,
  string? SourceControl = null,
  string? BitbucketBaseUrl = null,
  string? GitHubBaseUrl = null,
  string? GitHubGitUrl = null,
  string? RepositoryOwner = null,
  string? RepositoryName = null,
  string? BuildServer = null,
  string? TeamCityBaseUrl = null,
  string? Executor = null,
  string? RepositoryUrl = null,
  string? IssueRepositoryUrl = null,
  string? CopilotCliPath = null,
  string? ClaudeRuntime = null,
  string? ClaudeCliPath = null);

/// <summary>The answer of <c>setup check</c>: whether real mode could start on this machine, and what is missing.</summary>
/// <param name="Mode">The mode the backend would start in now.</param>
/// <param name="Agents">The Copilot and Claude command-line tools found on this machine; empty when the check did not look.</param>
/// <param name="Hosting">Problems of the hosting or the secret store; the desktop app's arguments always avoid them.</param>
/// <param name="Overridden">
/// Settings the wizard writes that an environment variable or argument sets too, and so overrides. An
/// overridden <c>Factory:Mode</c> keeps real mode from being ready: the wizard's choice would not take effect.
/// </param>
public sealed record SetupReport(
  string Mode,
  string DataDirectory,
  string SettingsFile,
  SetupSettings Settings,
  IReadOnlyList<SetupItem> Items,
  IReadOnlyList<SetupSecret> Secrets,
  IReadOnlyList<string> Hosting,
  IReadOnlyList<string> Overridden,
  IReadOnlyList<AgentTool>? Agents = null)
{
  /// <summary>Real mode would start: every item is done, the hosting is right and the mode is the wizard's to set.</summary>
  public bool Ready => Items.All(i => i.Done) && Hosting.Count == 0 && !Overridden.Contains(UserSettings.ModeKey);
}

/// <summary>
/// What real mode (REQ-031) still needs on this machine, without starting it: the issue tracker, source
/// control, build server, agent and their tokens (REQ-017 AC5, REQ-031 AC6, REQ-039). It reads the
/// configuration this machine sets (<see cref="UserSettings.WithoutBundledSettings"/>) and only the
/// names of the stored secrets, never their values.
/// </summary>
public static class RealModeReadiness
{
  public const string CopilotExecutor = "copilot-sdk";
  public const string ClaudeExecutor = "claude";

  /// <summary>The REST API of github.com; any other API URL is a GitHub Enterprise Server.</summary>
  public const string GitHubDotComApi = "https://api.github.com";

  /// <param name="local">The configuration without the bundled settings.</param>
  /// <param name="mode">The mode the full configuration starts in.</param>
  /// <param name="storedSecrets">The names in the protected store.</param>
  /// <param name="overridden">Settings the wizard writes that an environment variable or argument overrides.</param>
  /// <param name="agents">What <see cref="AgentDetection"/> found; <c>null</c> skips the check of the command-line tools.</param>
  public static SetupReport Check(
    IConfiguration local, FactoryMode mode, string dataDirectory, string settingsFile, IReadOnlyCollection<string> storedSecrets, IReadOnlyList<string>? overridden = null,
    IReadOnlyList<AgentTool>? agents = null)
  {
    var factory = Bind<FactoryOptions>(local, FactoryOptions.Section);
    var jira = Bind<JiraOptions>(local, JiraOptions.Section);
    var bitbucket = Bind<BitbucketOptions>(local, BitbucketOptions.Section);
    var github = Bind<GitHubOptions>(local, GitHubOptions.Section);
    var teamCity = Bind<TeamCityOptions>(local, TeamCityOptions.Section);
    var copilot = Bind<CopilotSdkOptions>(local, CopilotSdkOptions.Section);
    var claude = Bind<ClaudeOptions>(local, ClaudeOptions.Section);
    var buildAgent = Bind<BuildAgentExecutorOptions>(local, BuildAgentExecutorOptions.Section);
    var usesGitHubIssues = factory.IssueTracker == IssueTrackerSystem.GitHubIssues;
    var usesGitHubSource = factory.SourceControl == SourceControlSystem.GitHub;
    var usesActions = factory.BuildServer == BuildServerSystem.GitHubActions;
    var codeRepositorySet = Set(local, "Factory:Repository:Owner") && Set(local, "Factory:Repository:Name");

    var tracker = new List<string>();
    if (usesGitHubIssues)
    {
      Url(tracker, github, "GitHub API URL (https://…)");
      if (!(Set(local, "Factory:IssueRepository:Owner") && Set(local, "Factory:IssueRepository:Name")) && !codeRepositorySet)
      {
        tracker.Add("repository of the issues (owner and name)");
      }
    }
    else
    {
      Url(tracker, jira, "Jira base URL (https://…)");
      if (!Set(local, "Factory:JiraProjectKey"))
      {
        tracker.Add("Jira project key");
      }
    }

    var source = new List<string>();
    if (usesGitHubSource)
    {
      Url(source, github, "GitHub API URL (https://…)");
      // An Enterprise Server's git is not at github.com, the default of GitUrl.
      if (!github.BaseUrl.TrimEnd('/').Equals(GitHubDotComApi, StringComparison.OrdinalIgnoreCase) && !Set(local, "Factory:GitHub:GitUrl"))
      {
        source.Add("GitHub Enterprise Server's address for git (https://…)");
      }
    }
    else
    {
      Url(source, bitbucket, "Bitbucket base URL (https://…)");
    }

    if (!codeRepositorySet)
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
    var viaClaudeCli = claude.Enabled && claude.Runtime == ClaudeRuntimeKind.Cli;
    if (agents is not null)
    {
      var copilotTool = agents.FirstOrDefault(a => a.Executor == CopilotExecutor);
      var claudeTool = agents.FirstOrDefault(a => a.Executor == ClaudeExecutor);
      if (copilot.Enabled && string.IsNullOrWhiteSpace(copilot.CliPath) && copilotTool is { Found: false })
      {
        executor.Add("the Copilot CLI (install it and sign in)");
      }

      if (viaClaudeCli && claudeTool is { Found: false })
      {
        executor.Add("the Claude CLI (install it and run `claude auth login`)");
      }
      else if (viaClaudeCli && claudeTool is { SignedIn: false })
      {
        executor.Add("a Claude CLI login (run `claude auth login`)");
      }
    }

    var secrets = SecretsOf(local, storedSecrets);
    var tokens = secrets.Where(s => s.Required && !s.Stored).Select(s => $"token {s.Name}").ToList();

    return new SetupReport(
      mode.ToString(),
      dataDirectory,
      settingsFile,
      SettingsOf(local, factory, copilot, claude),
      [
        new SetupItem("issueTracker", usesGitHubIssues ? "Issue tracker (GitHub Issues)" : "Issue tracker (Jira)", tracker),
        new SetupItem("sourceControl", usesGitHubSource ? "Source control (GitHub)" : "Source control (Bitbucket)", source),
        new SetupItem("buildServer", usesActions ? "Build server (GitHub Actions)" : "Build server (TeamCity)", build),
        new SetupItem("executor", "Agent", executor),
        new SetupItem("tokens", "Tokens", tokens),
      ],
      secrets,
      RealMode.HostingProblems(factory, buildAgent),
      overridden ?? [],
      agents ?? []);
  }

  /// <summary>
  /// The tokens real mode reads from the protected store for the systems <paramref name="configuration"/>
  /// names, in the order the setup check lists them; never their values (REQ-031 AC6, REQ-008 AC2).
  /// </summary>
  /// <param name="storedSecrets">The names in the protected store.</param>
  public static IReadOnlyList<SetupSecret> SecretsOf(IConfiguration configuration, IReadOnlyCollection<string> storedSecrets)
  {
    var factory = Bind<FactoryOptions>(configuration, FactoryOptions.Section);
    var jira = Bind<JiraOptions>(configuration, JiraOptions.Section);
    var bitbucket = Bind<BitbucketOptions>(configuration, BitbucketOptions.Section);
    var github = Bind<GitHubOptions>(configuration, GitHubOptions.Section);
    var teamCity = Bind<TeamCityOptions>(configuration, TeamCityOptions.Section);
    var copilot = Bind<CopilotSdkOptions>(configuration, CopilotSdkOptions.Section);
    var claude = Bind<ClaudeOptions>(configuration, ClaudeOptions.Section);
    var usesGitHubIssues = factory.IssueTracker == IssueTrackerSystem.GitHubIssues;
    var usesGitHubSource = factory.SourceControl == SourceControlSystem.GitHub;
    var usesActions = factory.BuildServer == BuildServerSystem.GitHubActions;
    var secrets = new List<SetupSecret>();
    void Need(string name, string purpose, bool required = true)
    {
      if (!string.IsNullOrWhiteSpace(name) && secrets.All(s => s.Name != name))
      {
        secrets.Add(new SetupSecret(name, purpose, required, storedSecrets.Contains(name)));
      }
    }

    if (!usesGitHubIssues)
    {
      Need(jira.TokenSecret, "Jira");
    }

    if (usesGitHubIssues || usesGitHubSource || usesActions)
    {
      Need(github.TokenSecret, "GitHub (" + string.Join(", ", new[]
      {
        usesGitHubIssues ? "issues" : null, usesGitHubSource ? "repository" : null, usesActions ? "Actions" : null,
      }.Where(p => p is not null)) + ")",
        // With TokenSource=GhCli the GitHub CLI's sign-in will do, so the token is optional (REQ-039 AC8, ADR-0056);
        // the check reads only stored names and does not run gh.
        required: github.TokenSource == GitHubTokenSource.Store);
    }

    if (!usesGitHubSource)
    {
      Need(bitbucket.TokenSecret, "Bitbucket");
    }

    if (!usesActions)
    {
      Need(teamCity.TokenSecret, "TeamCity");
    }

    if (claude.Enabled && claude.Runtime == ClaudeRuntimeKind.ApiKey)
    {
      Need(claude.ApiKeySecret, "Claude (Anthropic API key)");
    }

    if (copilot.Enabled)
    {
      Need(copilot.TokenSecret, "Copilot (optional: without it, the Copilot CLI's signed-in user)", required: false);
    }

    return secrets;
  }

  private static bool Set(IConfiguration local, string key) => !string.IsNullOrWhiteSpace(local[key]);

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
  private static SetupSettings SettingsOf(IConfiguration local, FactoryOptions factory, CopilotSdkOptions copilot, ClaudeOptions claude)
  {
    var sourceControl = factory.SourceControl.ToString();
    var owner = local["Factory:Repository:Owner"];
    var name = local["Factory:Repository:Name"];
    return new(
      local["Factory:Mode"],
      factory.IssueTracker.ToString(),
      local["Factory:Jira:BaseUrl"],
      local["Factory:JiraProjectKey"],
      local["Factory:IssueRepository:Owner"],
      local["Factory:IssueRepository:Name"],
      factory.SourceControl.ToString(),
      local["Factory:Bitbucket:BaseUrl"],
      local["Factory:GitHub:BaseUrl"],
      local["Factory:GitHub:GitUrl"],
      local["Factory:Repository:Owner"],
      local["Factory:Repository:Name"],
      factory.BuildServer.ToString(),
      local["Factory:TeamCity:BaseUrl"],
      claude.Enabled ? ClaudeExecutor : copilot.Enabled ? CopilotExecutor : null,
      RepositoryAddress(factory, local["Factory:GitHub:BaseUrl"], local["Factory:GitHub:GitUrl"], local["Factory:Bitbucket:BaseUrl"], owner, name),
      null,
      local["Factory:Executors:CopilotSdk:CliPath"],
      local["Factory:Executors:Claude:Runtime"],
      local["Factory:Executors:Claude:CliPath"]);
  }

  // What the wizard shows in its one repository field: the address that was saved, as a browser shows it.
  private static string? RepositoryAddress(FactoryOptions factory, string? gitHubApi, string? gitHubGit, string? bitbucket, string? owner, string? name)
  {
    if (string.IsNullOrWhiteSpace(owner) || string.IsNullOrWhiteSpace(name))
    {
      return null;
    }

    if (factory.SourceControl == SourceControlSystem.GitHub)
    {
      var git = !string.IsNullOrWhiteSpace(gitHubGit) ? gitHubGit.TrimEnd('/') : "https://github.com";
      return string.IsNullOrWhiteSpace(gitHubApi) && string.IsNullOrWhiteSpace(gitHubGit) ? $"https://github.com/{owner}/{name}" : $"{git}/{owner}/{name}";
    }

    return string.IsNullOrWhiteSpace(bitbucket) ? null : $"{bitbucket.TrimEnd('/')}/projects/{owner}/repos/{name}";
  }

  private static T Bind<T>(IConfiguration configuration, string section)
    where T : new() =>
    configuration.GetSection(section).Get<T>() ?? new T();
}
