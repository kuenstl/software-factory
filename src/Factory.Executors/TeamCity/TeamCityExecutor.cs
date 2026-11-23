using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Factory.Core.Bundles;
using Factory.Core.Execution;
using Factory.Core.Outbound;
using Factory.Core.Ports;
using Factory.Core.Secrets;
using Factory.Executors.Copilot;

namespace Factory.Executors.TeamCity;

/// <summary>Settings of the TeamCityExecutor (<c>Factory:Executors:TeamCity</c>).</summary>
public sealed class TeamCityExecutorOptions
{
  public const string Section = "Factory:Executors:TeamCity";

  public bool Enabled { get; set; }

  /// <summary>The dedicated AI build configuration (teamcity/.teamcity/settings.kts).</summary>
  public string BuildTypeId { get; set; } = "SoftwareFactory_AiRun";

  /// <summary>The orchestrator's URL as the build agents reach it; the one-time bundle links start with it.</summary>
  public string OrchestratorUrl { get; set; } = "http://localhost:5114";

  /// <summary>How long a bundle link works (REQ-014 AC2: short-lived).</summary>
  public TimeSpan LinkLifetime { get; set; } = TimeSpan.FromMinutes(15);

  public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(15);

  /// <summary>How long a build may wait for an agent before the run gives up, on top of the run's timeout.</summary>
  public TimeSpan QueueAllowance { get; set; } = TimeSpan.FromMinutes(30);

  /// <summary>The secret holding the Copilot token, the only secret the build gets.</summary>
  public string CopilotTokenSecret { get; set; } = "copilot-token";

  /// <summary>Model id for the CLI; <c>null</c> lets the CLI choose.</summary>
  public string? Model { get; set; }
}

/// <summary>
/// Runs the agent on a TeamCity build agent (REQ-014 AC2). Runs inside the orchestrator: it
/// queues the AI build through the audited <see cref="OutboundWriter"/> with a one-time bundle
/// link and the Copilot token as the only password parameter, polls the build, and reads the
/// patch, tests, run report, trajectory and usage from its artifacts. The build gets no Jira,
/// Bitbucket or TeamCity token (QUAL-001) and never pushes.
/// </summary>
public sealed class TeamCityExecutor(
  OutboundWriter outbound,
  IBuildServer teamCity,
  BundleLinks links,
  ISecretProvider secrets,
  TeamCityExecutorOptions options,
  TimeProvider time,
  Func<TimeSpan, CancellationToken, Task>? wait = null) : IExecutor
{
  public const string ExecutorName = "teamcity";

  /// <summary>The build parameter that carries the one-time link.</summary>
  public const string BundleUrlParameter = "factory.bundleUrl";

  public const string RunIdParameter = "factory.runId";

  /// <summary>A TeamCity <c>env.</c> parameter becomes an environment variable of the build.</summary>
  public const string TokenParameter = "env." + CopilotCli.TokenVariable;

  /// <summary>The actor of the audited trigger.</summary>
  public const string Actor = "factory";

  private readonly Func<TimeSpan, CancellationToken, Task> _wait = wait ?? ((delay, ct) => Task.Delay(delay, time, ct));

  public string Name => ExecutorName;

  public async Task<ExecutionResult> ExecuteAsync(ContextBundle bundle, WorkspaceInfo workspace, CancellationToken ct)
  {
    var manifest = bundle.Manifest;
    var started = time.GetUtcNow();
    var trajectory = new List<string>();
    void Note(string step) => trajectory.Add(JsonSerializer.Serialize(new { seq = trajectory.Count + 1, run = manifest.RunId, source = "orchestrator", step }));

    var token = await secrets.GetSecretAsync(options.CopilotTokenSecret, ct);
    var link = links.Issue(manifest.RunId, Zip(bundle, workspace, options.Model), options.LinkLifetime);
    var url = options.OrchestratorUrl.TrimEnd('/') + "/factory/bundles/" + link.Token;
    var build = await outbound.TriggerTeamCityBuildAsync(
      Actor, options.BuildTypeId, workspace.Branch,
      new Dictionary<string, string> { [BundleUrlParameter] = url, [RunIdParameter] = manifest.RunId.ToString(System.Globalization.CultureInfo.InvariantCulture) },
      new Dictionary<string, string> { [TokenParameter] = token },
      ct);
    Note($"Queued TeamCity build {build.Id} of {options.BuildTypeId}; the bundle link expires at {link.ExpiresAt:u}");

    var deadline = started + options.QueueAllowance + manifest.Budget.Timeout;
    while (build.State != BuildState.Finished)
    {
      if (time.GetUtcNow() >= deadline)
      {
        Note($"Stopped waiting for build {build.Id} ({build.State}); TeamCity's execution timeout ends it");
        return Result(ExecutionStatus.TimedOut, "", NotRun(manifest), ($"Build {build.Id} did not finish within {options.QueueAllowance + manifest.Budget.Timeout}.", [], []), [], trajectory, started);
      }

      await _wait(options.PollInterval, ct);
      build = await teamCity.GetBuildAsync(build.Id, ct) ?? throw new InvalidOperationException($"TeamCity no longer knows build {build.Id}");
    }

    Note($"Build {build.Id} finished: {build.StatusText}");
    var artifacts = (await teamCity.ListArtifactsAsync(build.Id, ct)).Select(a => a.Path).ToHashSet(StringComparer.Ordinal);
    async Task<string?> Read(string path) =>
      artifacts.Contains(path) ? Encoding.UTF8.GetString(await teamCity.DownloadArtifactAsync(build.Id, path, ct)) : null;

    var agentExit = int.TryParse((await Read(AgentFiles.AgentExitCode))?.Trim(), out var code) ? code : (int?)null;
    var patch = await Read(AgentFiles.Patch) ?? "";
    var report = RunReportFile.Parse(await Read(AgentFiles.RunReport));
    trajectory.AddRange(((await Read(AgentFiles.Trajectory)) ?? "").Split('\n').Where(l => l.Trim().Length > 0));
    var tokens = UsageTokens(await Read(AgentFiles.Usage));
    var usage = tokens is null ? (IReadOnlyList<TokenUsage>)[] : [new TokenUsage { Source = "model", Tokens = tokens.Value }];

    if (agentExit is null)
    {
      return Result(ExecutionStatus.Failed, patch, NotRun(manifest), ($"Build {build.Id} ended without running the agent: {build.StatusText}.", [], []), usage, trajectory, started);
    }

    if (agentExit == AgentFiles.TimedOut)
    {
      return Result(ExecutionStatus.TimedOut, patch, NotRun(manifest), report, usage, trajectory, started);
    }

    if (manifest.Budget.MaxTokens is { } max && tokens > max)
    {
      // UNVERIFIED shape of the usage file; the CLI cannot be stopped at a token count, so the budget is checked afterwards.
      return Result(ExecutionStatus.BudgetExceeded, patch, NotRun(manifest), report, usage, trajectory, started);
    }

    var testOutput = await Read(AgentFiles.TestOutput);
    var tests = testOutput is null || !int.TryParse((await Read(AgentFiles.TestExitCode))?.Trim(), out var testExit)
      ? NotRun(manifest) with { Failed = agentExit == 0 ? 1 : 0, Output = "The build published no test result." }
      : TestCommand.Read(manifest.TestCommand, testOutput, testExit);
    var status = agentExit != 0 ? ExecutionStatus.Failed
      : patch.Length == 0 && report.OpenQuestions.Count > 0 ? ExecutionStatus.Blocked
      : tests.Failed > 0 || patch.Length == 0 ? ExecutionStatus.Failed
      : ExecutionStatus.Succeeded;
    return Result(status, patch, tests, report, usage, trajectory, started);
  }

  /// <summary>
  /// The zip the build downloads: the bundle under <c>bundle/</c>, and under <c>agent/</c> the prompt
  /// (with the run protocol), the CLI arguments one per line, the base commit, the test command and
  /// the timeout. No secret is in it.
  /// </summary>
  public static byte[] Zip(ContextBundle bundle, WorkspaceInfo workspace, string? model)
  {
    using var memory = new MemoryStream();
    using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
    {
      foreach (var file in Directory.EnumerateFiles(bundle.Directory, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
      {
        zip.CreateEntryFromFile(file, "bundle/" + Path.GetRelativePath(bundle.Directory, file).Replace('\\', '/'));
      }

      void Text(string name, string content)
      {
        using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
        writer.Write(content);
      }

      Text(AgentFiles.Script, AgentFiles.ScriptText());
      Text(AgentFiles.Prompt, bundle.Prompt + RunReportFile.Protocol);
      Text(AgentFiles.CopilotArguments, string.Join('\n', CopilotCli.Arguments(bundle.Manifest, model)) + "\n");
      Text(AgentFiles.BaseCommit, workspace.BaseCommit + "\n");
      Text(AgentFiles.TestCommand, bundle.Manifest.TestCommand + "\n");
      Text(AgentFiles.TimeoutMinutes, Math.Max(1, (int)Math.Ceiling(bundle.Manifest.Budget.Timeout.TotalMinutes)) + "\n");
    }

    return memory.ToArray();
  }

  /// <summary>
  /// Sums every number in the usage file whose property name ends in "tokens" (input, output, cache,
  /// reasoning). UNVERIFIED: the CLI's help names these counts but not the JSON shape.
  /// </summary>
  internal static long? UsageTokens(string? json)
  {
    if (string.IsNullOrWhiteSpace(json))
    {
      return null;
    }

    try
    {
      using var document = JsonDocument.Parse(json);
      long total = 0;
      void Walk(JsonElement element)
      {
        if (element.ValueKind == JsonValueKind.Object)
        {
          foreach (var property in element.EnumerateObject())
          {
            if (property.Value.ValueKind == JsonValueKind.Number && property.Name.EndsWith("tokens", StringComparison.OrdinalIgnoreCase) && property.Value.TryGetInt64(out var n))
            {
              total += n;
            }
            else
            {
              Walk(property.Value);
            }
          }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
          foreach (var item in element.EnumerateArray())
          {
            Walk(item);
          }
        }
      }

      Walk(document.RootElement);
      return total;
    }
    catch (JsonException)
    {
      return null;
    }
  }

  private static TestResults NotRun(RunManifest manifest) => new(manifest.TestCommand, 0, 0, 0, "Not run");

  private ExecutionResult Result(ExecutionStatus status, string patch, TestResults tests, (string Summary, IReadOnlyList<string> Questions, IReadOnlyList<string> Steps) report, IReadOnlyList<TokenUsage> usage, IReadOnlyList<string> trajectory, DateTimeOffset started) =>
    new(status, patch, tests, new RunReport(report.Summary, report.Questions, report.Steps), usage, trajectory, time.GetUtcNow() - started);
}
