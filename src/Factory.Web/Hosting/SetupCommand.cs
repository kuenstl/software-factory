using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Factory.Core;
using Factory.Executors.Claude;

namespace Factory.Web.Hosting;

/// <summary>
/// <c>Factory.Web setup check|save</c>: the backend's half of the desktop app's first-run wizard
/// (REQ-017 AC5, REQ-031 AC6, ADR-0054). <c>check</c> prints, as JSON, what real mode still needs on
/// this machine (<see cref="RealModeReadiness"/>) without starting it. <c>save</c> reads
/// <see cref="SetupSettings"/> as JSON from standard input and writes them into
/// <see cref="UserSettings"/>' file. Tokens never pass through here: they go through
/// <c>secrets set &lt;name&gt;</c>, and <c>save</c> refuses any field it does not know. <c>reach</c>
/// reads a repository address from standard input and prints whether git finds a repository there
/// (<see cref="RepositoryLookup"/>, AC5.2, ADR-nqp9). <c>tokens</c> prints only the tokens the saved
/// systems need and whether each is stored, without looking for the agent tools, so the wizard can
/// check a token's name before it stores it without waiting for them (AC5.3).
/// </summary>
public static class SetupCommand
{
  public const string Name = "setup";

  public const string Usage = "usage: setup check | setup tokens | setup save (settings as JSON on standard input) | setup reach (a repository address on standard input)";

  /// <summary>camelCase JSON, as the wizard's page reads and writes it.</summary>
  public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
  {
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    WriteIndented = true,
    // Read by the wizard as JSON, never as HTML: "https://…" stays readable in the file and the output.
    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
  };

  /// <summary>Runs the command; returns the process exit code.</summary>
  /// <param name="configuration">The backend's configuration, with the settings file added (<see cref="UserSettings.AddTo"/>).</param>
  /// <param name="detection">Looks for the Copilot and Claude command-line tools; <c>null</c> does not look (tests).</param>
  /// <param name="lookup">Asks git about a repository address for <c>reach</c>; <c>null</c> uses this machine's git.</param>
  public static async Task<int> RunAsync(
    IReadOnlyList<string> args, ConfigurationManager configuration, string contentRoot, string? keyProtectionDescriptor,
    TextReader input, TextWriter output, TextWriter error, AgentDetection? detection = null, RepositoryLookup? lookup = null)
  {
    var dataDirectory = SecretsCommand.DataDirectory(configuration, contentRoot);
    var settingsFile = UserSettings.PathOf(configuration, contentRoot);
    switch (args)
    {
      case ["check"]:
        var report = Check(configuration, dataDirectory, settingsFile, keyProtectionDescriptor, detection);
        await output.WriteLineAsync(JsonSerializer.Serialize(report, Json));
        return 0;
      case ["tokens"]:
        await output.WriteLineAsync(JsonSerializer.Serialize(Tokens(configuration, dataDirectory, keyProtectionDescriptor), Json));
        return 0;
      case ["save"]:
        var problems = await SaveAsync(await input.ReadToEndAsync(), settingsFile);
        foreach (var problem in problems)
        {
          await error.WriteLineAsync(problem);
        }

        if (problems.Count == 0)
        {
          await output.WriteLineAsync($"Saved {settingsFile}.");
        }

        return problems.Count == 0 ? 0 : 1;
      case ["reach"]:
        var answer = await (lookup ?? RepositoryLookup.ThisMachine()).LookUpAsync(await input.ReadToEndAsync());
        await output.WriteLineAsync(JsonSerializer.Serialize(answer, Json));
        return 0;
      default:
        await error.WriteLineAsync(Usage);
        return 2;
    }
  }

  /// <summary>The report of this machine. The secret store is only opened when its folder exists, so a check creates nothing.</summary>
  public static SetupReport Check(ConfigurationManager configuration, string dataDirectory, string settingsFile, string? keyProtectionDescriptor, AgentDetection? detection = null)
  {
    var mode = configuration.GetSection(FactoryOptions.Section).Get<FactoryOptions>()?.Mode ?? FactoryMode.Demo;
    return RealModeReadiness.Check(
      UserSettings.WithoutBundledSettings(configuration), mode, dataDirectory, settingsFile, StoredNames(dataDirectory, keyProtectionDescriptor), UserSettings.Overridden(configuration),
      detection?.Detect(configuration["Factory:Executors:CopilotSdk:CliPath"], configuration["Factory:Executors:Claude:CliPath"]));
  }

  /// <summary>The tokens of <see cref="Check"/>'s report alone: it runs no agent tool and creates nothing.</summary>
  public static IReadOnlyList<SetupSecret> Tokens(ConfigurationManager configuration, string dataDirectory, string? keyProtectionDescriptor) =>
    RealModeReadiness.SecretsOf(UserSettings.WithoutBundledSettings(configuration), StoredNames(dataDirectory, keyProtectionDescriptor));

  // The secret store is only opened when its folder exists, so a check creates nothing.
  private static IReadOnlyList<string> StoredNames(string dataDirectory, string? keyProtectionDescriptor) =>
    Directory.Exists(Path.Combine(dataDirectory, "secrets"))
      ? ProtectedSecretStore.Open(dataDirectory, keyProtectionDescriptor).Names()
      : [];

  /// <summary>
  /// Validates <paramref name="json"/> and merges it into <paramref name="settingsFile"/>, keeping
  /// every other setting there. Returns the problems; the file is only written when there are none.
  /// </summary>
  public static async Task<IReadOnlyList<string>> SaveAsync(string json, string settingsFile)
  {
    SetupSettings settings;
    try
    {
      settings = JsonSerializer.Deserialize<SetupSettings>(json, Json) ?? new SetupSettings();
    }
    catch (JsonException e)
    {
      return [$"The settings are not valid JSON or name an unknown field: {e.Message}"];
    }

    var problems = Validate(settings);
    if (problems.Count > 0)
    {
      return problems;
    }

    JsonObject root;
    try
    {
      root = File.Exists(settingsFile) ? JsonNode.Parse(await File.ReadAllTextAsync(settingsFile)) as JsonObject ?? throw new FormatException("its top level is not an object") : [];
      Merge(root, Expand(settings));
    }
    catch (Exception e) when (e is JsonException or FormatException)
    {
      // A hand-edited file is never overwritten: the user fixes it, or removes it to start over.
      return [$"{settingsFile} cannot be updated: {e.Message}. Fix or delete it, then save again."];
    }

    Directory.CreateDirectory(Path.GetDirectoryName(settingsFile)!);
    var staging = settingsFile + ".tmp";
    await File.WriteAllTextAsync(staging, root.ToJsonString(Json));
    if (!OperatingSystem.IsWindows())
    {
      File.SetUnixFileMode(staging, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    File.Move(staging, settingsFile, overwrite: true);
    return [];
  }

  /// <summary>
  /// The problems of <paramref name="settings"/>: an unknown mode, system or executor, and any URL that
  /// is not https://. Missing values are no problem here: <c>check</c> lists them.
  /// </summary>
  public static IReadOnlyList<string> Validate(SetupSettings settings)
  {
    var problems = new List<string>();
    OneOf(problems, "mode", settings.Mode, nameof(FactoryMode.Demo), nameof(FactoryMode.Production));
    OneOf(problems, "issueTracker", settings.IssueTracker, nameof(IssueTrackerSystem.Jira), nameof(IssueTrackerSystem.GitHubIssues));
    OneOf(problems, "sourceControl", settings.SourceControl, nameof(SourceControlSystem.Bitbucket), nameof(SourceControlSystem.GitHub));
    OneOf(problems, "buildServer", settings.BuildServer, nameof(BuildServerSystem.TeamCity), nameof(BuildServerSystem.GitHubActions));
    OneOf(problems, "executor", settings.Executor, RealModeReadiness.CopilotExecutor, RealModeReadiness.ClaudeExecutor);
    OneOf(problems, "claudeRuntime", settings.ClaudeRuntime, nameof(ClaudeRuntimeKind.Cli), nameof(ClaudeRuntimeKind.ApiKey));
    foreach (var (field, text, gitHubOnly) in new[] { ("repositoryUrl", settings.RepositoryUrl, false), ("issueRepositoryUrl", settings.IssueRepositoryUrl, true) })
    {
      if (string.IsNullOrWhiteSpace(text))
      {
        continue;
      }

      if (!RepositoryUrl.TryParse(text, out var parsed, out var why))
      {
        problems.Add($"{field} {why}.");
      }
      else if (gitHubOnly && parsed.System != SourceControlSystem.GitHub)
      {
        problems.Add($"{field} must be a GitHub repository (is '{text}').");
      }
    }

    foreach (var (field, url) in new[]
    {
      ("jiraBaseUrl", settings.JiraBaseUrl), ("bitbucketBaseUrl", settings.BitbucketBaseUrl), ("gitHubBaseUrl", settings.GitHubBaseUrl),
      ("gitHubGitUrl", settings.GitHubGitUrl), ("teamCityBaseUrl", settings.TeamCityBaseUrl),
    })
    {
      if (!string.IsNullOrWhiteSpace(url) && !(Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps))
      {
        problems.Add($"{field} must be an absolute https:// URL (is '{url}').");
      }
    }

    return problems;
  }

  private static void OneOf(List<string> problems, string field, string? value, params string[] allowed)
  {
    if (!string.IsNullOrWhiteSpace(value) && !allowed.Contains(value))
    {
      problems.Add($"{field} must be {string.Join(" or ", allowed)} (is '{value}').");
    }
  }

  /// <summary>
  /// Fills in what the repository addresses name (ADR-0059): the system, the owner and name, the
  /// addresses of GitHub or Bitbucket, and the systems that usually go with it (GitHub: its Issues and
  /// Actions; Bitbucket: Jira and TeamCity). A field the wizard sets itself wins over these defaults.
  /// Call only for settings <see cref="Validate"/> accepted.
  /// </summary>
  public static SetupSettings Expand(SetupSettings s)
  {
    if (RepositoryUrl.TryParse(s.IssueRepositoryUrl, out var issues, out _))
    {
      s = s with
      {
        IssueTracker = s.IssueTracker ?? nameof(IssueTrackerSystem.GitHubIssues),
        IssueRepositoryOwner = s.IssueRepositoryOwner ?? issues.Owner,
        IssueRepositoryName = s.IssueRepositoryName ?? issues.Name,
        GitHubBaseUrl = s.GitHubBaseUrl ?? issues.ApiUrl,
        GitHubGitUrl = s.GitHubGitUrl ?? (issues.GitUrl == "https://github.com" ? "" : issues.GitUrl),
      };
    }

    if (!RepositoryUrl.TryParse(s.RepositoryUrl, out var repo, out _))
    {
      return s;
    }

    s = s with
    {
      SourceControl = s.SourceControl ?? repo.System.ToString(),
      RepositoryOwner = s.RepositoryOwner ?? repo.Owner,
      RepositoryName = s.RepositoryName ?? repo.Name,
      IssueRepositoryOwner = s.IssueRepositoryOwner ?? "",
      IssueRepositoryName = s.IssueRepositoryName ?? "",
    };
    return repo.System == SourceControlSystem.GitHub
      ? s with
      {
        BitbucketBaseUrl = s.BitbucketBaseUrl ?? "",
        GitHubBaseUrl = s.GitHubBaseUrl ?? repo.ApiUrl,
        GitHubGitUrl = s.GitHubGitUrl ?? (repo.GitUrl == "https://github.com" ? "" : repo.GitUrl),
        IssueTracker = s.IssueTracker ?? nameof(IssueTrackerSystem.GitHubIssues),
        BuildServer = s.BuildServer ?? nameof(BuildServerSystem.GitHubActions),
      }
      : s with
      {
        BitbucketBaseUrl = s.BitbucketBaseUrl ?? repo.ApiUrl,
        GitHubBaseUrl = s.GitHubBaseUrl ?? (s.IssueRepositoryUrl is null ? "" : null),
        GitHubGitUrl = s.GitHubGitUrl ?? (s.IssueRepositoryUrl is null ? "" : null),
        IssueTracker = s.IssueTracker ?? nameof(IssueTrackerSystem.Jira),
        BuildServer = s.BuildServer ?? nameof(BuildServerSystem.TeamCity),
      };
  }

  private static void Merge(JsonObject root, SetupSettings s)
  {
    var factory = Section(root, "Factory");
    Set(factory, "Mode", s.Mode);
    Set(factory, "IssueTracker", s.IssueTracker);
    Set(factory, "JiraProjectKey", s.JiraProjectKey);
    Set(Section(factory, "IssueRepository"), "Owner", s.IssueRepositoryOwner);
    Set(Section(factory, "IssueRepository"), "Name", s.IssueRepositoryName);
    Set(factory, "SourceControl", s.SourceControl);
    Set(factory, "BuildServer", s.BuildServer);
    Set(Section(factory, "Repository"), "Owner", s.RepositoryOwner);
    Set(Section(factory, "Repository"), "Name", s.RepositoryName);
    Set(Section(factory, "Jira"), "BaseUrl", s.JiraBaseUrl);
    Set(Section(factory, "Bitbucket"), "BaseUrl", s.BitbucketBaseUrl);
    Set(Section(factory, "GitHub"), "BaseUrl", s.GitHubBaseUrl);
    Set(Section(factory, "GitHub"), "GitUrl", s.GitHubGitUrl);
    Set(Section(factory, "TeamCity"), "BaseUrl", s.TeamCityBaseUrl);
    var executors = Section(factory, "Executors");
    if (!string.IsNullOrWhiteSpace(s.Executor))
    {
      Section(executors, "CopilotSdk")["Enabled"] = s.Executor == RealModeReadiness.CopilotExecutor;
      Section(executors, "Claude")["Enabled"] = s.Executor == RealModeReadiness.ClaudeExecutor;
    }

    Set(Section(executors, "CopilotSdk"), "CliPath", s.CopilotCliPath);
    Set(Section(executors, "Claude"), "Runtime", s.ClaudeRuntime);
    Set(Section(executors, "Claude"), "CliPath", s.ClaudeCliPath);

    RemoveEmpty(root);
  }

  // Sections a choice left empty, e.g. Bitbucket after choosing GitHub.
  private static void RemoveEmpty(JsonObject section)
  {
    foreach (var (key, value) in section.ToList())
    {
      if (value is JsonObject child)
      {
        RemoveEmpty(child);
        if (child.Count == 0)
        {
          section.Remove(key);
        }
      }
    }
  }

  private static JsonObject Section(JsonObject parent, string name)
  {
    if (parent[name] is JsonObject section)
    {
      return section;
    }

    if (parent[name] is not null)
    {
      throw new FormatException($"'{name}' is not an object");
    }

    section = [];
    parent[name] = section;
    return section;
  }

  // Null leaves the setting as it is; an empty value removes it.
  private static void Set(JsonObject section, string key, string? value)
  {
    if (value is null)
    {
      return;
    }

    if (string.IsNullOrWhiteSpace(value))
    {
      section.Remove(key);
    }
    else
    {
      section[key] = value.Trim();
    }
  }
}
