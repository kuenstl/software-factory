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
    var link = links.Issue(manifest.RunId, Zip(bundle, workspace, options.Model, options.TestTimeout), options.LinkLifetime);
    var url = options.OrchestratorUrl.TrimEnd('/') + "/factory/bundles/" + link.Token;
    var build = await outbound.QueueBuildAsync(
      Actor, options.BuildTypeId, workspace.Branch,
      new Dictionary<string, string> { [BundleUrlParameter] = url, [RunIdParameter] = manifest.RunId.ToString(System.Globalization.CultureInfo.InvariantCulture) },
      new Dictionary<string, string> { [TokenParameter] = token },
      ct);
    Note($"Queued TeamCity build {build.Id} of {options.BuildTypeId}; the bundle link expires at {link.ExpiresAt:u}");

    var wait = options.QueueAllowance + manifest.Budget.Timeout + options.TestTimeout;
    var deadline = started + wait;
    while (build.State != BuildState.Finished)
    {
      if (time.GetUtcNow() >= deadline)
      {
        Note($"Stopped waiting for build {build.Id} ({build.State}); TeamCity's execution timeout ends it");
        return Result(ExecutionStatus.TimedOut, "", NotRun(manifest), ($"Build {build.Id} did not finish within {wait}.", [], []), [], trajectory, started);
      }

      await _wait(options.PollInterval, ct);
      build = await teamCity.GetBuildAsync(build.Id, ct) ?? throw new InvalidOperationException($"TeamCity no longer knows build {build.Id}");
    }

    Note($"Build {build.Id} finished: {build.StatusText}");
    var artifacts = (await teamCity.ListArtifactsAsync(build.Id, ct)).Select(a => a.Path).ToHashSet(StringComparer.Ordinal);
    async Task<string?> Read(string path) =>
      artifacts.Contains(path) ? Encoding.UTF8.GetString(await teamCity.DownloadArtifactAsync(build.Id, path, ct)) : null;

    return await AgentArtifacts.ResultAsync(Read, manifest, trajectory, $"Build {build.Id}", build.StatusText, started, time);
  }

  /// <summary>Linux limits one command-line argument to 128 KiB; the prompt is one (<c>copilot -p</c>).</summary>
  public const int MaxPromptBytes = 100 * 1024;

  /// <summary>
  /// The zip the build downloads: the bundle under <c>bundle/</c>, and under <c>agent/</c> the script,
  /// the prompt (with the run protocol), the CLI arguments one per line, the base commit, the test
  /// command and the timeouts. No secret is in it.
  /// </summary>
  /// <exception cref="ArgumentException">The prompt is longer than <see cref="MaxPromptBytes"/>.</exception>
  public static byte[] Zip(ContextBundle bundle, WorkspaceInfo workspace, string? model, TimeSpan? testTimeout = null)
  {
    var prompt = bundle.Prompt + RunReportFile.Protocol;
    var size = Encoding.UTF8.GetByteCount(prompt);
    if (size > MaxPromptBytes)
    {
      throw new ArgumentException($"The prompt of run {bundle.Manifest.RunId} has {size / 1024} KiB; a TeamCity run takes at most {MaxPromptBytes / 1024} KiB. Shorten the spec or the skills, or use the Copilot SDK executor.");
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
      Text(AgentFiles.TestCommand, bundle.Manifest.TestCommand + "\n");
      Text(AgentFiles.TimeoutMinutes, Minutes(bundle.Manifest.Budget.Timeout) + "\n");
      Text(AgentFiles.TestTimeoutMinutes, Minutes(testTimeout ?? TimeSpan.FromMinutes(15)) + "\n");
    }

    return memory.ToArray();
  }

  internal static long? UsageTokens(string? json) => AgentArtifacts.UsageTokens(json);

  private static int Minutes(TimeSpan span) => Math.Max(1, (int)Math.Ceiling(span.TotalMinutes));

  private static TestResults NotRun(RunManifest manifest) => new(manifest.TestCommand, 0, 0, 0, "Not run");

  private ExecutionResult Result(ExecutionStatus status, string patch, TestResults tests, (string Summary, IReadOnlyList<string> Questions, IReadOnlyList<string> Steps) report, IReadOnlyList<TokenUsage> usage, IReadOnlyList<string> trajectory, DateTimeOffset started) =>
    new(status, patch, tests, new RunReport(report.Summary, report.Questions, report.Steps), usage, trajectory, time.GetUtcNow() - started);
}
