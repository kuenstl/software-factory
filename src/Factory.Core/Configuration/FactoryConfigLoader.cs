using System.Globalization;
using System.Text.RegularExpressions;
using Factory.Core.Bundles;
using Factory.Core.Verification;
using YamlDotNet.Core;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace Factory.Core.Configuration;

/// <summary>The outcome of loading <c>factory/</c>: a configuration, or every problem found.</summary>
public sealed record ConfigLoadResult(FactoryConfig? Config, IReadOnlyList<ConfigProblem> Problems)
{
  public bool IsValid => Config is not null;

  /// <summary>The configuration, or <see cref="InvalidFactoryConfigException"/> listing the problems.</summary>
  public FactoryConfig RequireValid() => Config ?? throw new InvalidFactoryConfigException(Problems);
}

/// <summary>
/// Reads and validates <c>factory/</c> (REQ-010). Call it for every run: it
/// caches nothing, so edits take effect at the next load. All problems are
/// collected; a configuration is returned only when there are none.
/// </summary>
public sealed partial class FactoryConfigLoader(IConfigVersionSource versions)
{
  public const string RunTypesFile = "run-types.yaml";
  public const string BudgetsFile = "budgets.yaml";
  public const string RiskZonesFile = "risk-zones.yaml";

  /// <summary>Optional (REQ-010 AC11): without it, <see cref="SubIssuesConfig.Default"/>.</summary>
  public const string SubIssuesFile = "sub-issues.yaml";

  /// <summary>Optional (REQ-010 AC12, ADR-zw5m): without it, <see cref="PlanningToolsConfig.Default"/>.</summary>
  public const string PlanningToolsFile = "planning-tools.yaml";

  /// <summary>The prompt of a critic round (REQ-mj26 AC1); needed only by run types with <c>criticRounds</c>.</summary>
  public const string CriticFixPromptFile = "review/fix-critics.md";

  /// <summary>Files that must exist besides the three YAML files (used from milestones 5 and 7).</summary>
  public static readonly IReadOnlyList<string> RequiredDocuments = ["refinement/system.md", "refinement/spec-template.md", "refinement/steps.md", "review/reviewer.md"];

  private static readonly IDeserializer Yaml = new DeserializerBuilder()
    .WithNamingConvention(CamelCaseNamingConvention.Instance)
    .Build();

  public async Task<ConfigLoadResult> LoadAsync(string directory, CancellationToken ct = default)
  {
    var problems = new List<ConfigProblem>();
    if (!Directory.Exists(directory))
    {
      return new ConfigLoadResult(null, [new ConfigProblem(".", null, $"folder {directory} does not exist")]);
    }

    foreach (var document in RequiredDocuments.Where(d => !File.Exists(Path.Combine(directory, d))))
    {
      problems.Add(new ConfigProblem(document, null, "required file is missing"));
    }

    var budgets = ReadBudgets(Parse<Configuration.BudgetsFile>(directory, BudgetsFile, problems), problems);
    var runTypesFile = Parse<Configuration.RunTypesFile>(directory, RunTypesFile, problems);
    var runTypes = ReadRunTypes(directory, runTypesFile, budgets?.DefaultRunBudget, problems);
    var defaultRunType = ReadIssueTypes(runTypesFile, runTypes, problems);
    var reviewFixRunType = ReadReviewFixRunType(runTypesFile, runTypes, defaultRunType, problems);
    var criticFixPrompt = ReadCriticRounds(directory, runTypes, reviewFixRunType, problems);
    var zonesFile = Parse<Configuration.RiskZonesFile>(directory, RiskZonesFile, problems);
    var zones = ReadRiskZones(zonesFile, problems);
    var autoPost = ReadAutoPost(zonesFile, problems);
    var subIssues = File.Exists(Path.Combine(directory, SubIssuesFile))
      ? ReadSubIssues(Parse<Configuration.SubIssuesFile>(directory, SubIssuesFile, problems), problems)
      : SubIssuesConfig.Default;
    var planningTools = File.Exists(Path.Combine(directory, PlanningToolsFile))
      ? ReadPlanningTools(Parse<Configuration.PlanningToolsFile>(directory, PlanningToolsFile, problems), problems)
      : PlanningToolsConfig.Default;

    if (problems.Count > 0 || budgets is null || runTypes is null || zones is null)
    {
      return new ConfigLoadResult(null, problems);
    }

    var version = await versions.GetVersionAsync(directory, ct);
    return new ConfigLoadResult(new FactoryConfig(Path.GetFullPath(directory), version, runTypes, budgets, zones, autoPost, defaultRunType, reviewFixRunType, subIssues, planningTools, criticFixPrompt), []);
  }

  private static T? Parse<T>(string directory, string file, List<ConfigProblem> problems)
    where T : class
  {
    var path = Path.Combine(directory, file);
    if (!File.Exists(path))
    {
      problems.Add(new ConfigProblem(file, null, "required file is missing"));
      return null;
    }

    try
    {
      var parsed = Yaml.Deserialize<T?>(File.ReadAllText(path));
      if (parsed is null)
      {
        problems.Add(new ConfigProblem(file, null, "file is empty"));
      }

      return parsed;
    }
    catch (YamlException e)
    {
      // YamlDotNet's marks are 1-based; the innermost exception names the real cause.
      var cause = e.InnerException as YamlException ?? e;
      problems.Add(new ConfigProblem(file, (int)e.Start.Line, Readable(cause.Message)));
      return null;
    }
  }

  // YamlDotNet names the C# class of the YAML shape; participants need the key and where it sits.
  private static readonly Dictionary<string, string> Places = new(StringComparer.Ordinal)
  {
    [nameof(NightEntry)] = " under night",
    [nameof(BudgetEntry)] = " in a budget",
    [nameof(RunTypeEntry)] = " in a run type",
    [nameof(RiskZoneEntry)] = " in a zone",
  };

  private static string Readable(string message)
  {
    var match = UnknownProperty().Match(message);
    if (!match.Success)
    {
      return message;
    }

    var type = match.Groups["type"].Value;
    return $"unknown key '{match.Groups["key"].Value}'{Places.GetValueOrDefault(type[(type.LastIndexOf('.') + 1)..], "")}";
  }

  private static BudgetsConfig? ReadBudgets(BudgetsFile? file, List<ConfigProblem> problems)
  {
    if (file is null)
    {
      return null;
    }

    var count = problems.Count;
    var night = file.Night;
    if (night is null)
    {
      problems.Add(new ConfigProblem(BudgetsFile, null, "night is missing"));
    }

    var start = Time(night?.Start, "night.start", problems);
    var end = Time(night?.End, "night.end", problems);
    var maxRuns = Positive(night?.MaxRunsPerNight, "night.maxRunsPerNight", BudgetsFile, problems, required: true);
    var maxParallel = Positive(night?.MaxParallelRuns, "night.maxParallelRuns", BudgetsFile, problems, required: true);
    var defaults = Budget(file.DefaultRunBudget, null, "defaultRunBudget", BudgetsFile, problems);
    return problems.Count > count || defaults is null
      ? null
      : new BudgetsConfig(new NightWindow(start, end, maxRuns!.Value, maxParallel!.Value, night?.WaitForSharedFiles ?? false), defaults);
  }

  private static IReadOnlyDictionary<string, RunTypeConfig>? ReadRunTypes(string directory, RunTypesFile? file, RunBudget? defaults, List<ConfigProblem> problems)
  {
    if (file is null)
    {
      return null;
    }

    if (file.RunTypes is not { Count: > 0 })
    {
      problems.Add(new ConfigProblem(RunTypesFile, null, "runTypes must name at least one run type"));
      return null;
    }

    var result = new Dictionary<string, RunTypeConfig>(StringComparer.Ordinal);
    foreach (var (name, entry) in file.RunTypes)
    {
      if (ReadRunType(directory, name, entry, defaults, problems) is { } runType)
      {
        result[name] = runType;
      }
    }

    return result;
  }

  private static RunTypeConfig? ReadRunType(string directory, string name, RunTypeEntry? entry, RunBudget? defaults, List<ConfigProblem> problems)
  {
    var count = problems.Count;
    void Problem(string message) => problems.Add(new ConfigProblem(RunTypesFile, null, $"run type {name}: {message}"));

    if (!RunTypeName().IsMatch(name))
    {
      Problem("name must be lower-case letters, digits and hyphens");
    }

    if (entry is null)
    {
      Problem("has no settings");
      return null;
    }

    var templates = new Dictionary<string, string>(StringComparer.Ordinal);
    if (string.IsNullOrWhiteSpace(entry.Prompt))
    {
      Problem("prompt is missing");
    }
    else
    {
      var folder = Path.Combine(directory, "prompts", entry.Prompt);
      if (!IsInside(directory, folder) || !Directory.Exists(folder))
      {
        Problem($"prompt folder prompts/{entry.Prompt} does not exist");
      }
      else
      {
        foreach (var file in Directory.EnumerateFiles(folder, "v*.md").Where(f => VersionFile().IsMatch(Path.GetFileName(f))).Order(StringComparer.Ordinal))
        {
          var text = File.ReadAllText(file);
          var relative = $"prompts/{entry.Prompt}/{Path.GetFileName(file)}";
          problems.AddRange(PromptTemplate.Check(text).Select(p => new ConfigProblem(relative, null, p)));
          templates[Path.GetFileNameWithoutExtension(file)] = text;
        }

        if (templates.Count == 0)
        {
          Problem($"prompts/{entry.Prompt} has no template v1.md, v2.md, …");
        }
        else if (entry.DefaultPromptVersion is null || !templates.ContainsKey(entry.DefaultPromptVersion))
        {
          Problem($"defaultPromptVersion '{entry.DefaultPromptVersion}' is not one of {string.Join(", ", templates.Keys)}");
        }
      }
    }

    if (string.IsNullOrWhiteSpace(entry.TestCommand))
    {
      Problem("testCommand is missing");
    }

    Positive(entry.MaxPatchLines, $"run type {name}: maxPatchLines", RunTypesFile, problems, required: true);
    foreach (var skill in entry.Skills ?? [])
    {
      var path = Path.Combine(directory, skill);
      if (!skill.StartsWith("skills/", StringComparison.Ordinal) || !IsInside(directory, path) || !File.Exists(path))
      {
        Problem($"skill {skill} does not exist under skills/");
      }
    }

    var autonomy = Enum.GetValues<Autonomy>().Where(a => RunTypeConfig.AutonomyName(a) == (entry.Autonomy ?? "pull-request")).Cast<Autonomy?>().FirstOrDefault();
    if (autonomy is null)
    {
      Problem($"autonomy '{entry.Autonomy}' is not one of report, branch, pull-request");
    }

    if (entry.Model is not null && (string.IsNullOrWhiteSpace(entry.Model) || entry.Model.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))))
    {
      Problem($"model '{entry.Model}' must be a model id without spaces");
    }

    if (entry.VerifyFailToPass == true && autonomy == Autonomy.Report)
    {
      Problem("verifyFailToPass needs a verified run; autonomy report verifies nothing");
    }

    if (entry.VerifyPassToPass == true && autonomy == Autonomy.Report)
    {
      Problem("verifyPassToPass needs a verified run; autonomy report verifies nothing");
    }

    if (entry.VerifyPassToPass == true && entry.VerifyFailToPass == true)
    {
      Problem("verifyPassToPass and verifyFailToPass exclude each other: a change either keeps the behaviour or changes it");
    }

    if (entry.MutationTesting == true && autonomy == Autonomy.Report)
    {
      Problem("mutationTesting needs a verified run; autonomy report verifies nothing");
    }

    if (entry.MutationThreshold is { } threshold && (threshold is < 1 or > 100 || entry.MutationTesting != true))
    {
      Problem(entry.MutationTesting == true
        ? $"mutationThreshold {threshold} must be a percentage from 1 to 100"
        : "mutationThreshold needs mutationTesting: true");
    }

    if (entry.CriticRounds is { } rounds && (rounds < 0 || rounds > Review.CriticRules.MaxRounds))
    {
      Problem($"criticRounds {rounds} must be from 0 to {Review.CriticRules.MaxRounds}");
    }
    else if (entry.CriticRounds > 0 && autonomy == Autonomy.Report)
    {
      Problem("criticRounds needs a verified run; autonomy report verifies nothing");
    }

    var budget = defaults is null ? null : Budget(entry.Budget, defaults, $"run type {name}: budget", RunTypesFile, problems);
    if (problems.Count > count || budget is null)
    {
      return null;
    }

    return new RunTypeConfig(
      name,
      entry.Description ?? "",
      entry.Prompt!,
      entry.DefaultPromptVersion!,
      templates,
      entry.TestCommand!,
      entry.DefinitionOfDone ?? [],
      entry.AllowedTools ?? [],
      entry.DeniedTools ?? [],
      entry.ProtectedPaths ?? [],
      entry.MaxPatchLines!.Value,
      entry.Skills ?? [],
      budget,
      autonomy!.Value,
      entry.VerifyFailToPass ?? false,
      entry.Model,
      entry.IssueTypes ?? [],
      entry.VerifyPassToPass ?? false,
      entry.MutationTesting == true ? new MutationSettings(entry.MutationThreshold) : null,
      entry.CriticRounds ?? 0);
  }

  /// <summary>
  /// Reads <c>review/fix-critics.md</c> and checks the run types with <c>criticRounds</c> (REQ-mj26 AC1): they need the
  /// file, and the review fix run type gets none, since a review fix already follows a review.
  /// </summary>
  /// <returns>The template, or <c>null</c> without the file.</returns>
  private static string? ReadCriticRounds(string directory, IReadOnlyDictionary<string, RunTypeConfig>? runTypes, string? reviewFixRunType, List<ConfigProblem> problems)
  {
    var path = Path.Combine(directory, CriticFixPromptFile);
    var template = File.Exists(path) ? File.ReadAllText(path) : null;
    if (template is not null)
    {
      problems.AddRange(PromptTemplate.Check(template).Select(p => new ConfigProblem(CriticFixPromptFile, null, p)));
    }

    foreach (var runType in (runTypes?.Values ?? []).Where(t => t.CriticRounds > 0))
    {
      if (template is null)
      {
        problems.Add(new ConfigProblem(RunTypesFile, null, $"run type {runType.Name}: criticRounds needs {CriticFixPromptFile}"));
      }

      if (runType.Name == reviewFixRunType)
      {
        problems.Add(new ConfigProblem(RunTypesFile, null, $"run type {runType.Name}: criticRounds is not for the reviewFixRunType, which already follows a review"));
      }
    }

    return template;
  }

  /// <summary>
  /// Checks <c>issueTypes</c> and <c>defaultRunType</c> (REQ-010 AC10): an issue type picks at most one run
  /// type, ignoring case. The issue types of a report run type are ignored (<see cref="RunTypeChooser"/>).
  /// </summary>
  private static string? ReadIssueTypes(RunTypesFile? file, IReadOnlyDictionary<string, RunTypeConfig>? runTypes, List<ConfigProblem> problems)
  {
    if (file is null || runTypes is null)
    {
      return null;
    }

    var owner = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    foreach (var runType in runTypes.Values)
    {
      foreach (var issueType in runType.IssueTypeNames)
      {
        if (string.IsNullOrWhiteSpace(issueType))
        {
          problems.Add(new ConfigProblem(RunTypesFile, null, $"run type {runType.Name}: an issue type is empty"));
        }
        else if (owner.TryGetValue(issueType.Trim(), out var other))
        {
          problems.Add(new ConfigProblem(RunTypesFile, null, $"issue type {issueType.Trim()} is listed by both {other} and {runType.Name}"));
        }
        else
        {
          owner[issueType.Trim()] = runType.Name;
        }
      }
    }

    if (file.DefaultRunType is null)
    {
      return null;
    }

    if (!runTypes.TryGetValue(file.DefaultRunType, out var fallback))
    {
      // A run type with problems of its own is reported once, not again here.
      if (file.RunTypes?.ContainsKey(file.DefaultRunType) == true)
      {
        return null;
      }

      problems.Add(new ConfigProblem(RunTypesFile, null, $"defaultRunType '{file.DefaultRunType}' is not one of {string.Join(", ", runTypes.Keys)}"));
      return null;
    }

    return fallback.Name;
  }

  /// <summary>
  /// Checks <c>reviewFixRunType</c> (REQ-nj7d AC1): it names a run type at autonomy pull-request without
  /// <c>issueTypes</c>, which is not the <c>defaultRunType</c>, so no plan ever starts it.
  /// </summary>
  private static string? ReadReviewFixRunType(RunTypesFile? file, IReadOnlyDictionary<string, RunTypeConfig>? runTypes, string? defaultRunType, List<ConfigProblem> problems)
  {
    if (file?.ReviewFixRunType is not { } name || runTypes is null)
    {
      return null;
    }

    if (!runTypes.TryGetValue(name, out var runType))
    {
      if (file.RunTypes?.ContainsKey(name) != true)
      {
        problems.Add(new ConfigProblem(RunTypesFile, null, $"reviewFixRunType '{name}' is not one of {string.Join(", ", runTypes.Keys)}"));
      }

      return null;
    }

    var before = problems.Count;
    if (runType.Autonomy != Autonomy.PullRequest)
    {
      problems.Add(new ConfigProblem(RunTypesFile, null, $"reviewFixRunType '{name}' must have autonomy pull-request: a review fix adds a commit to a pull request"));
    }

    if (runType.IssueTypeNames.Count > 0)
    {
      problems.Add(new ConfigProblem(RunTypesFile, null, $"reviewFixRunType '{name}' must not list issueTypes: only the review board starts it"));
    }

    if (name == defaultRunType)
    {
      problems.Add(new ConfigProblem(RunTypesFile, null, $"reviewFixRunType '{name}' cannot be the defaultRunType: only the review board starts it"));
    }

    return problems.Count == before ? name : null;
  }

  private static SubIssuesConfig? ReadSubIssues(SubIssuesFile? file, List<ConfigProblem> problems)
  {
    if (file is null)
    {
      return null;
    }

    var from = SubIssuesConfig.Default.From;
    if (file.From is { } spelled)
    {
      var known = Enum.GetValues<SubIssueSource>().Where(s => SubIssuesConfig.Spelling(s) == spelled.Trim()).ToList();
      if (known.Count == 1)
      {
        from = known[0];
      }
      else
      {
        problems.Add(new ConfigProblem(SubIssuesFile, null, $"from: \"{spelled}\" must be plan-tasks, rules or none"));
      }
    }

    var minTasks = SubIssuesConfig.Default.MinTasks;
    if (file.MinTasks is { } min)
    {
      if (min > 0)
      {
        minTasks = min;
      }
      else
      {
        problems.Add(new ConfigProblem(SubIssuesFile, null, $"minTasks must be positive, not {min}"));
      }
    }

    return new SubIssuesConfig(from, minTasks);
  }

  /// <summary>
  /// Checks <c>planning-tools.yaml</c> (REQ-010 AC12, ADR-zw5m). The planner reads and may run the commands the team
  /// allows; it never writes, so <c>write</c> is no allowed tool, and it runs in the orchestrator's source mirror, so a
  /// bare <c>shell</c> (every command) is none either (ADR-34y8). Unknown entries are problems, so a typo takes no tool away silently.
  /// </summary>
  private static PlanningToolsConfig? ReadPlanningTools(PlanningToolsFile? file, List<ConfigProblem> problems)
  {
    if (file is null)
    {
      return null;
    }

    var count = problems.Count;
    var allowed = file.AllowedTools ?? [.. PlanningToolsConfig.Default.AllowedTools];
    foreach (var tool in allowed)
    {
      if (tool?.Trim() == "write")
      {
        problems.Add(new ConfigProblem(PlanningToolsFile, null, "allowedTools: the planning agent never writes; remove \"write\""));
      }
      else if (tool?.Trim() == "shell")
      {
        problems.Add(new ConfigProblem(PlanningToolsFile, null, "allowedTools: the planning agent runs in the orchestrator's source mirror, so it may not run every command; name each one as shell(<command>), e.g. \"shell(dotnet build)\""));
      }
      else if (!IsPlanningTool(tool, denied: false))
      {
        problems.Add(new ConfigProblem(PlanningToolsFile, null, $"allowedTools: \"{tool}\" must be read or shell(<command>)"));
      }
    }

    var deniedTools = file.DeniedTools ?? [];
    foreach (var tool in deniedTools.Where(t => !IsPlanningTool(t, denied: true)))
    {
      problems.Add(new ConfigProblem(PlanningToolsFile, null, $"deniedTools: \"{tool}\" must be read, write, url, shell or shell(<command>)"));
    }

    return problems.Count == count ? new PlanningToolsConfig(allowed.Select(t => t.Trim()).ToList(), deniedTools.Select(t => t.Trim()).ToList()) : null;
  }

  private static bool IsPlanningTool(string? tool, bool denied) => tool?.Trim() switch
  {
    null or "" => false,
    "read" or "shell" => true,
    "write" or "url" => denied,
    var t => PlanningShellTool().IsMatch(t),
  };

  [GeneratedRegex(@"^shell\(\s*\S.*\)$")]
  private static partial Regex PlanningShellTool();

  private static IReadOnlyList<ZoneTier> ReadAutoPost(RiskZonesFile? file, List<ConfigProblem> problems)
  {
    var tiers = new List<ZoneTier>();
    foreach (var entry in file?.AutoPost ?? [])
    {
      if (Enum.TryParse<ZoneTier>(entry, ignoreCase: true, out var tier) && Enum.IsDefined(tier) && !int.TryParse(entry, out _))
      {
        tiers.Add(tier);
      }
      else
      {
        problems.Add(new ConfigProblem(RiskZonesFile, null, $"autoPost: \"{entry}\" must be high, medium or low"));
      }
    }

    return tiers;
  }

  private static IReadOnlyList<RiskZone>? ReadRiskZones(RiskZonesFile? file, List<ConfigProblem> problems)
  {
    if (file is null)
    {
      return null;
    }

    var count = problems.Count;
    var zones = new List<RiskZone>();
    foreach (var (entry, index) in (file.Zones ?? []).Select((z, i) => (z, i + 1)))
    {
      void Problem(string message) => problems.Add(new ConfigProblem(RiskZonesFile, null, $"zone {index}: {message}"));
      if (entry?.Paths is not { Count: > 0 } paths)
      {
        Problem("paths must list at least one glob");
        continue;
      }

      if (!Enum.TryParse<ZoneTier>(entry.Tier, ignoreCase: true, out var tier) || !Enum.IsDefined(tier) || int.TryParse(entry.Tier, out _))
      {
        Problem($"tier \"{entry.Tier}\" must be high, medium or low");
        continue;
      }

      zones.Add(new RiskZone(paths, tier, entry.Reason ?? ""));
    }

    return problems.Count > count ? null : zones;
  }

  // A run type's budget overrides the defaults field by field (REQ-010 business rule).
  private static RunBudget? Budget(BudgetEntry? entry, RunBudget? defaults, string what, string file, List<ConfigProblem> problems)
  {
    if (entry is null && defaults is null)
    {
      problems.Add(new ConfigProblem(file, null, $"{what} is missing"));
      return null;
    }

    var count = problems.Count;
    var tokens = Positive(entry?.MaxTokens, $"{what}.maxTokens", file, problems, required: false) ?? defaults?.MaxTokens;
    var credits = Positive(entry?.MaxAiCredits, $"{what}.maxAiCredits", file, problems) ?? defaults?.MaxAiCredits;
    var timeout = Positive(entry?.TimeoutMinutes, $"{what}.timeoutMinutes", file, problems, required: defaults is null);
    var toolCalls = Positive(entry?.MaxToolCalls, $"{what}.maxToolCalls", file, problems, required: false) ?? defaults?.MaxToolCalls;
    var repeats = Positive(entry?.RepeatsWithoutChange, $"{what}.repeatsWithoutChange", file, problems, required: false) ?? defaults?.RepeatsWithoutChange;
    if (repeats is 1)
    {
      problems.Add(new ConfigProblem(file, null, $"{what}.repeatsWithoutChange must be at least 2 (is 1): the first call of a command is never a repeat"));
    }

    if (problems.Count > count)
    {
      return null;
    }

    return new RunBudget(tokens, credits, timeout is { } minutes ? TimeSpan.FromMinutes(minutes) : defaults!.Timeout, toolCalls, repeats);
  }

  private static decimal? Positive(decimal? value, string what, string file, List<ConfigProblem> problems)
  {
    if (value <= 0)
    {
      problems.Add(new ConfigProblem(file, null, $"{what} must be greater than 0 (is {value.Value.ToString(CultureInfo.InvariantCulture)})"));
    }

    return value;
  }

  private static int? Positive(int? value, string what, string file, List<ConfigProblem> problems, bool required)
  {
    if (value is null)
    {
      if (required)
      {
        problems.Add(new ConfigProblem(file, null, $"{what} is missing"));
      }

      return null;
    }

    if (value <= 0)
    {
      problems.Add(new ConfigProblem(file, null, $"{what} must be greater than 0 (is {value})"));
    }

    return value;
  }

  private static TimeOnly Time(string? value, string what, List<ConfigProblem> problems)
  {
    if (TimeOnly.TryParseExact(value, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
    {
      return time;
    }

    problems.Add(new ConfigProblem(BudgetsFile, null, $"{what} \"{value}\" must be a time HH:mm"));
    return default;
  }

  private static bool IsInside(string directory, string path) =>
    Path.GetFullPath(path).StartsWith(Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.Ordinal);

  [GeneratedRegex(@"^Property '(?<key>[^']+)' not found on type '(?<type>[^']+)'")]
  private static partial Regex UnknownProperty();

  [GeneratedRegex("^[a-z0-9][a-z0-9-]*$")]
  private static partial Regex RunTypeName();

  [GeneratedRegex(@"^v\d+\.md$")]
  private static partial Regex VersionFile();
}
