using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Factory.Core.Bundles;
using Factory.Core.Execution;
using Factory.Core.Outbound;
using Factory.Core.Ports;
using Factory.Core.Secrets;
using Factory.Executors.Copilot;

namespace Factory.Executors.BuildAgent;

/// <summary>Settings of the BuildAgentExecutor (<c>Factory:Executors:BuildAgent</c>).</summary>
public sealed class BuildAgentExecutorOptions
{
  public const string Section = "Factory:Executors:BuildAgent";

  public bool Enabled { get; set; }

  /// <summary>
  /// The dedicated AI build: the TeamCity build configuration id (teamcity/.teamcity/settings.kts) or the
  /// GitHub Actions workflow file name (github-actions/factory-ai-run.yml).
  /// </summary>
  public string BuildTypeId { get; set; } = "SoftwareFactory_AiRun";

  /// <summary>The orchestrator's URL as the build agents reach it; the one-time bundle links start with it.</summary>
  public string OrchestratorUrl { get; set; } = "http://localhost:5114";

  /// <summary>
  /// How long a bundle link works (REQ-014 AC2: short-lived). It must cover <see cref="QueueAllowance"/>:
  /// a build downloads the bundle when it starts, which may be after it waited for an agent.
  /// </summary>
  public TimeSpan LinkLifetime { get; set; } = TimeSpan.FromMinutes(30);

  public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(15);

  /// <summary>How long a build may wait for an agent before the run gives up, on top of the run's timeout.</summary>
  public TimeSpan QueueAllowance { get; set; } = TimeSpan.FromMinutes(30);

  /// <summary>Time limit of the test command on the agent, after the agent finished.</summary>
  public TimeSpan TestTimeout { get; set; } = TimeSpan.FromMinutes(15);

  /// <summary>The secret holding the Copilot token, the only secret the build gets.</summary>
  public string CopilotTokenSecret { get; set; } = "copilot-token";

  /// <summary>
  /// Whether the Copilot token travels with every build as a password parameter (TeamCity). GitHub Actions
  /// has no secret dispatch inputs: there the token is a repository secret and this is <c>false</c> (REQ-033).
  /// </summary>
  public bool SendCopilotToken { get; set; } = true;

  /// <summary>Model id for the CLI; <c>null</c> lets the CLI choose.</summary>
  public string? Model { get; set; }
}

/// <summary>
/// Runs the agent on a build agent of TeamCity or GitHub Actions (REQ-014 AC2, REQ-033). Runs inside the orchestrator: it
/// queues the AI build through the audited <see cref="OutboundWriter"/> with a one-time bundle
/// link and, on TeamCity, the Copilot token as the only password parameter, polls the build, and reads the
/// patch, tests, run report, trajectory and usage from its artifacts. The build gets no issue tracker,
/// source control or build server token (QUAL-001) and never pushes.
/// </summary>
public sealed class BuildAgentExecutor(
  OutboundWriter outbound,
  IBuildServer buildServer,
  BundleLinks links,
  ISecretProvider secrets,
  BuildAgentExecutorOptions options,
  TimeProvider time,
  Func<TimeSpan, CancellationToken, Task>? wait = null) : IExecutor
{
  public const string ExecutorName = "build-agent";

  /// <summary>The build parameter that carries the one-time link.</summary>
  public const string BundleUrlParameter = "factory.bundleUrl";

  public const string RunIdParameter = "factory.runId";

  /// <summary>A TeamCity <c>env.</c> parameter becomes an environment variable of the build.</summary>
  public const string TokenParameter = "env." + CopilotCli.TokenVariable;

  /// <summary>The actor of the audited trigger.</summary>
  public const string Actor = "factory";

  private readonly Func<TimeSpan, CancellationToken, Task> _wait = wait ?? ((delay, ct) => Task.Delay(delay, time, ct));

  public string Name => ExecutorName;

  /// <summary>The queue allowance and the test timeout (REQ-014 AC13), and a last poll and the artifact downloads.</summary>
  public TimeSpan Overhead => options.QueueAllowance + options.TestTimeout + options.PollInterval + TimeSpan.FromMinutes(5);

  public async Task<ExecutionResult> ExecuteAsync(ContextBundle bundle, WorkspaceInfo workspace, IExecutionProgress progress, CancellationToken ct)
  {
    var manifest = bundle.Manifest;
    var started = time.GetUtcNow();
    var trajectory = new List<string>();
    void Note(string step)
    {
      var line = JsonSerializer.Serialize(new { seq = trajectory.Count + 1, run = manifest.RunId, source = "orchestrator", step });
      trajectory.Add(line);
      progress.Line(line);
    }

    progress.Phase(Phases.Queueing);

    var passwords = new Dictionary<string, string>();
    if (options.SendCopilotToken)
    {
      passwords[TokenParameter] = await secrets.GetSecretAsync(options.CopilotTokenSecret, ct);
    }

    var link = links.Issue(manifest.RunId, Zip(bundle, workspace, options.Model, options.TestTimeout), options.LinkLifetime);
    var url = options.OrchestratorUrl.TrimEnd('/') + "/factory/bundles/" + link.Token;
    var build = await outbound.QueueBuildAsync(
      Actor, options.BuildTypeId, workspace.Branch,
      new Dictionary<string, string> { [BundleUrlParameter] = url, [RunIdParameter] = manifest.RunId.ToString(System.Globalization.CultureInfo.InvariantCulture) },
      passwords,
      ct);
    Note($"Queued build {build.Id} of {options.BuildTypeId}; the bundle link expires at {link.ExpiresAt:u}");

    var wait = options.QueueAllowance + manifest.Budget.Timeout + options.TestTimeout;
    var deadline = started + wait;
    try
    {
      while (build.State != BuildState.Finished)
      {
        progress.Phase(build.State == BuildState.Running ? Phases.Running : Phases.Queued);
        if (time.GetUtcNow() >= deadline)
        {
          await StopAsync(build.Id, link, $"the run did not finish within {wait}", Note);
          return Result(manifest, ExecutionStatus.TimedOut, "", NotRun(manifest), new RunReport($"Build {build.Id} did not finish within {wait}.", [], []), [], trajectory, started);
        }

        await _wait(options.PollInterval, ct);
        build = await buildServer.GetBuildAsync(build.Id, ct) ?? throw new InvalidOperationException($"The build server no longer knows build {build.Id}");
      }
    }
    catch (OperationCanceledException) when (ct.IsCancellationRequested)
    {
      // The orchestrator stopped the run (its time limit, or shutdown): the build and its link end too.
      await StopAsync(build.Id, link, "the factory stopped the run", Note);
      throw;
    }

    links.Revoke(link.Token);

    progress.Phase(Phases.Reading);
    Note($"Build {build.Id} finished: {build.StatusText}");
    var artifacts = (await buildServer.ListArtifactsAsync(build.Id, ct)).Select(a => a.Path).ToHashSet(StringComparer.Ordinal);
    async Task<string?> Read(string path) =>
      artifacts.Contains(path) ? Encoding.UTF8.GetString(await buildServer.DownloadArtifactAsync(build.Id, path, ct)) : null;

    var agentExit = int.TryParse((await Read(AgentFiles.AgentExitCode))?.Trim(), out var code) ? code : (int?)null;
    var patch = await Read(AgentFiles.Patch) ?? "";
    var report = RunReportFile.Parse(await Read(AgentFiles.RunReport));
    trajectory.AddRange(((await Read(AgentFiles.Trajectory)) ?? "").Split('\n').Where(l => l.Trim().Length > 0));
    var tokens = UsageTokens(await Read(AgentFiles.Usage));
    var usage = tokens is null ? (IReadOnlyList<TokenUsage>)[] : [new TokenUsage { Source = "model", Tokens = tokens.Value }];

    var stderr = Tail(await Read(AgentFiles.AgentStderr), 600);
    if (agentExit is null)
    {
      var why = stderr.Length > 0 ? stderr : build.StatusText;
      return Result(manifest, ExecutionStatus.Failed, patch, NotRun(manifest), new RunReport($"Build {build.Id} ended without running the agent: {why}", [], []), usage, trajectory, started);
    }

    if (agentExit is not 0 and not AgentFiles.TimedOut && stderr.Length > 0)
    {
      report = report with { Summary = $"{report.Summary} The agent exited with {agentExit}: {stderr}" };
    }
    else if (agentExit == 0 && patch.Length == 0 && stderr.Length > 0)
    {
      // The script removed a patch the tests changed, or found .git replaced: it says so on stderr.
      report = report with { Summary = $"{report.Summary} The build published no patch: {stderr}" };
    }

    if (agentExit == AgentFiles.TimedOut)
    {
      return Result(manifest, ExecutionStatus.TimedOut, patch, NotRun(manifest), report, usage, trajectory, started);
    }

    if (manifest.Budget.MaxTokens is { } max && tokens > max)
    {
      // UNVERIFIED shape of the usage file; the CLI cannot be stopped at a token count, so the budget is checked afterwards.
      return Result(manifest, ExecutionStatus.BudgetExceeded, patch, NotRun(manifest), report, usage, trajectory, started);
    }

    var testOutput = await Read(AgentFiles.TestOutput);
    var tests = testOutput is null || !int.TryParse((await Read(AgentFiles.TestExitCode))?.Trim(), out var testExit)
      ? NotRun(manifest) with { Failed = agentExit == 0 ? 1 : 0, Output = "The build published no test result." }
      : TestCommand.Read(manifest.TestCommand, testOutput, testExit);
    // A report-only run's result is its report; the patch guard rejects any change (REQ-024 AC2).
    var status = agentExit != 0 ? ExecutionStatus.Failed
      : manifest.ReportOnly ? ExecutionStatus.Succeeded
      : patch.Length == 0 && report.OpenQuestions.Count > 0 ? ExecutionStatus.Blocked
      : tests.Failed > 0 || patch.Length == 0 ? ExecutionStatus.Failed
      : ExecutionStatus.Succeeded;
    return Result(manifest, status, patch, tests, report, usage, trajectory, started);
  }

  /// <summary>
  /// The phases this executor reports (REQ-006 AC11). The agent's own trajectory arrives with the build's
  /// artifacts, so while the build runs only the orchestrator's notes are shown.
  /// </summary>
  public static class Phases
  {
    public const string Queueing = "queueing the build";
    public const string Queued = "waiting in the build queue";
    public const string Running = "agent working on the build agent";
    public const string Reading = "reading the build's artifacts";
  }

  // Cancels the build so it no longer holds an agent and the Copilot token, and ends its link (REQ-014 AC13).
  private async Task StopAsync(long buildId, BundleLink link, string reason, Action<string> note)
  {
    links.Revoke(link.Token);
    try
    {
      await outbound.StopBuildAsync(Actor, buildId, $"Software Factory: {reason}", CancellationToken.None);
      note($"Cancelled build {buildId}: {reason}");
    }
    catch (Exception e) when (e is not OperationCanceledException)
    {
      note($"Could not cancel build {buildId} ({e.Message}); the build's own time limit ends it");
    }
  }

  /// <summary>
  /// The zip the build downloads: the bundle under <c>bundle/</c>, and under <c>agent/</c> the prompt
  /// (with the run protocol), the CLI arguments one per line, the base commit, the change so far of a critic round
  /// (REQ-mj26 AC4), the test command and the timeout. No secret is in it.
  /// </summary>
  /// <summary>Linux limits one command-line argument to 128 KiB; the prompt is one (<c>copilot -p</c>).</summary>
  public const int MaxPromptBytes = 100 * 1024;

  /// <exception cref="ArgumentException">The prompt is longer than <see cref="MaxPromptBytes"/>.</exception>
  public static byte[] Zip(ContextBundle bundle, WorkspaceInfo workspace, string? model, TimeSpan? testTimeout = null)
  {
    var prompt = bundle.Prompt + RunReportFile.Protocol;
    var size = Encoding.UTF8.GetByteCount(prompt);
    if (size > MaxPromptBytes)
    {
      throw new ArgumentException($"The prompt of run {bundle.Manifest.RunId} has {size / 1024} KiB; a build-agent run takes at most {MaxPromptBytes / 1024} KiB. Shorten the spec or the skills, or use the Copilot SDK executor.");
    }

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
      Text(AgentFiles.Prompt, prompt);
      Text(AgentFiles.CopilotArguments, string.Join('\n', CopilotCli.Arguments(bundle.Manifest, model)) + "\n");
      Text(AgentFiles.BaseCommit, workspace.BaseCommit + "\n");
      Text(AgentFiles.StartPatch, workspace.StartPatch);
      Text(AgentFiles.TestCommand, bundle.Manifest.TestCommand + "\n");
      Text(AgentFiles.TimeoutMinutes, Minutes(bundle.Manifest.Budget.Timeout) + "\n");
      Text(AgentFiles.TestTimeoutMinutes, Minutes(testTimeout ?? TimeSpan.FromMinutes(15)) + "\n");
    }

    return memory.ToArray();
  }

  /// <summary>
  /// Sums every number in the usage file whose property name ends in "tokens" (input, output, cache,
  /// reasoning), except totals ("totalTokens"), which would count them twice.
  /// UNVERIFIED: the CLI's help names these counts but not the JSON shape.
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
            if (property.Value.ValueKind == JsonValueKind.Number && property.Name.EndsWith("tokens", StringComparison.OrdinalIgnoreCase)
              && !property.Name.Contains("total", StringComparison.OrdinalIgnoreCase) && property.Value.TryGetInt64(out var n))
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

  private static int Minutes(TimeSpan span) => Math.Max(1, (int)Math.Ceiling(span.TotalMinutes));

  private static string Tail(string? text, int max)
  {
    var trimmed = (text ?? "").Trim();
    return trimmed.Length <= max ? trimmed : "…" + trimmed[^max..];
  }

  private static TestResults NotRun(RunManifest manifest) => new(manifest.TestCommand, 0, 0, 0, "Not run");

  // The model the Copilot CLI was asked for, as CopilotCli.Arguments chooses it; null lets the CLI choose (REQ-005 AC10).
  private ExecutionResult Result(RunManifest manifest, ExecutionStatus status, string patch, TestResults tests, RunReport report, IReadOnlyList<TokenUsage> usage, IReadOnlyList<string> trajectory, DateTimeOffset started) =>
    new(status, patch, tests, report, usage, trajectory, time.GetUtcNow() - started, manifest.Model ?? options.Model);
}
