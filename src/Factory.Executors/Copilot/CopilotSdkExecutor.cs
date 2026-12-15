using System.Text.Json;
using Factory.Core.Bundles;
using Factory.Core.Execution;
using Factory.Core.Runs;

namespace Factory.Executors.Copilot;

/// <summary>
/// Runs an agent on the orchestrator VM (REQ-014 AC1, AC4–AC9): clones a clean
/// workspace from the local source repository, copies in the bundle, lets the
/// agent work under the run's <see cref="ToolPolicy"/>, budget and timeout,
/// collects the patch, runs the test command and reads the run report.
/// Holds no Jira, Bitbucket or TeamCity token and never pushes (QUAL-001).
/// The runtime decides which model provider runs the agent: the Copilot SDK
/// (<see cref="CopilotSdkRuntime"/>, executor <c>copilot-sdk</c>) or Claude
/// (<see cref="Claude.ClaudeRuntime"/>, executor <c>claude</c>, ADR-0039).
/// </summary>
/// <param name="name">The executor's name, as runs and the run planner name it.</param>
public sealed class CopilotSdkExecutor(IAgentRuntime runtime, AgentOptions options, TimeProvider time, string name = CopilotSdkExecutor.ExecutorName) : IExecutor
{
  public const string ExecutorName = "copilot-sdk";

  public string Name => name;

  /// <summary>The test command, and the clone and the patch collection (git, five minutes each).</summary>
  public TimeSpan Overhead => options.TestTimeout + TimeSpan.FromMinutes(10);

  public async Task<ExecutionResult> ExecuteAsync(ContextBundle bundle, WorkspaceInfo workspace, IExecutionProgress progress, CancellationToken ct)
  {
    var started = time.GetUtcNow();
    var manifest = bundle.Manifest;
    progress.Phase(Phases.Preparing);
    await PrepareWorkspaceAsync(bundle, workspace, ct);

    var policy = new ToolPolicy(workspace.Path, manifest);
    var host = new Host(policy, workspace.Path, manifest.Budget, time, progress);
    using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
    stop.CancelAfter(manifest.Budget.Timeout);
    host.OverBudget += stop.Cancel;

    var model = manifest.Model ?? options.Model;
    var status = ExecutionStatus.Succeeded;
    string? error = null;
    progress.Phase(Phases.Agent);
    try
    {
      await runtime.RunAsync(new AgentRequest(workspace.Path, bundle.Prompt + RunReportFile.Protocol, model, policy.Kinds), host, stop.Token);
    }
    catch (OperationCanceledException) when (!ct.IsCancellationRequested)
    {
      status = host.BudgetExceeded ? ExecutionStatus.BudgetExceeded : ExecutionStatus.TimedOut;
      host.Record("stopped", host.StopReason is { } why ? $"{status}: {why}" : status.ToString());
    }
    catch (Exception e) when (e is not OperationCanceledException)
    {
      status = ExecutionStatus.Failed;
      error = e.Message;
      host.Record("error", e.Message);
    }

    progress.Phase(Phases.Collecting);
    var patch = await CollectPatchAsync(workspace, ct);
    var report = RunReportFile.Read(workspace.Path);
    // The error stands in the summary too, so the run's page says why it failed (REQ-006 AC10).
    report = error is null ? report : report with { Summary = FailureReasons.Append(report.Summary, $"The agent failed: {error}") };
    // A stop by the tool-call budget or a stall says why, as a token stop's status does (REQ-9p94 AC3).
    report = status == ExecutionStatus.BudgetExceeded && host.StopReason is { } stopReason ? report with { Summary = FailureReasons.Append(report.Summary, $"The factory stopped the agent: {stopReason}") } : report;
    var tests = new TestResults(manifest.TestCommand, 0, 0, 0, "Not run");
    if (status == ExecutionStatus.Succeeded)
    {
      progress.Phase(Phases.Tests);
      tests = await TestCommand.RunAsync(workspace.Path, manifest.TestCommand, options.TestTimeout, ct);
      // A report-only run's result is its report: no patch is what it should produce, and its findings
      // are open questions, not a reason to block (REQ-024 AC2). The patch guard rejects any change.
      status = manifest.ReportOnly ? ExecutionStatus.Succeeded
        : patch.Length == 0 && report.OpenQuestions.Count > 0 ? ExecutionStatus.Blocked
        : tests.Failed > 0 || patch.Length == 0 ? ExecutionStatus.Failed
        : ExecutionStatus.Succeeded;
    }

    return new ExecutionResult(
      status,
      patch,
      tests,
      report,
      [new TokenUsage { Source = "model", Tokens = host.Tokens }],
      host.Trajectory,
      time.GetUtcNow() - started,
      model ?? options.RuntimeDefaultModel);
  }

  /// <summary>The phases this executor reports (REQ-006 AC11).</summary>
  public static class Phases
  {
    public const string Preparing = "preparing the workspace";
    public const string Agent = "agent working";
    public const string Collecting = "collecting the patch";
    public const string Tests = "running the tests";
  }

  private static async Task PrepareWorkspaceAsync(ContextBundle bundle, WorkspaceInfo workspace, CancellationToken ct)
  {
    if (Directory.Exists(workspace.Path) && Directory.EnumerateFileSystemEntries(workspace.Path).Any())
    {
      throw new InvalidOperationException($"Workspace {workspace.Path} is not empty; every run gets a fresh one");
    }

    if (string.IsNullOrWhiteSpace(workspace.SourceRepository))
    {
      throw new InvalidOperationException("The workspace has no source repository to clone from");
    }

    var parent = Path.GetDirectoryName(Path.GetFullPath(workspace.Path))!;
    Directory.CreateDirectory(parent);
    await ProcessRunner.GitAsync(parent, ct, "clone", "--quiet", "--no-hardlinks", "--", workspace.SourceRepository, workspace.Path);
    await ProcessRunner.GitAsync(workspace.Path, ct, "checkout", "--quiet", "--detach", workspace.BaseCommit);
    await ApplyStartPatchAsync(workspace, ct);

    // The bundle and the run report live in .factory/, which git ignores locally, so they never reach the patch.
    await File.AppendAllTextAsync(Path.Combine(workspace.Path, ".git", "info", "exclude"), "\n/" + ToolPolicy.FactoryFolder + "/\n", ct);
    CopyFolder(bundle.Directory, Path.Combine(workspace.Path, ToolPolicy.FactoryFolder, "bundle"));

    // Kept outside the workspace: collecting the patch restores it, whatever the agent's code did to .git/.
    File.Copy(Path.Combine(workspace.Path, ".git", "config"), ConfigCopy(workspace), overwrite: true);
  }

  /// <summary>
  /// Applies the run's change so far to a critic round's workspace, not committed (REQ-mj26 AC4), before the bundle and
  /// the agent arrive. The file is written beside the workspace, never inside it.
  /// </summary>
  private static async Task ApplyStartPatchAsync(WorkspaceInfo workspace, CancellationToken ct)
  {
    if (workspace.StartPatch.Length == 0)
    {
      return;
    }

    var file = Path.GetFullPath(workspace.Path).TrimEnd(Path.DirectorySeparatorChar) + ".start.patch";
    await File.WriteAllTextAsync(file, workspace.StartPatch, ct);
    try
    {
      await ProcessRunner.GitAsync(workspace.Path, ct, "apply", "--whitespace=nowarn", file);
    }
    finally
    {
      File.Delete(file);
    }
  }

  /// <summary>
  /// Collects the patch with the git configuration the executor wrote, not one the agent's code
  /// may have changed (REQ-014 AC6): <c>.git/config</c> is restored and git runs
  /// with no hooks, no file system monitor, no replacement objects, no external diff and no textconv.
  /// </summary>
  private static async Task<string> CollectPatchAsync(WorkspaceInfo workspace, CancellationToken ct)
  {
    var git = Path.Combine(workspace.Path, ".git");
    if (new DirectoryInfo(git).LinkTarget is not null || !Directory.Exists(git))
    {
      throw new InvalidOperationException("The workspace's .git folder was replaced; the patch cannot be collected");
    }

    var config = Path.Combine(git, "config");
    File.Delete(config); // a link the agent put there is removed, not written through
    File.Copy(ConfigCopy(workspace), config);

    await ProcessRunner.GitAsync(workspace.Path, ct, "add", "--all");
    return await ProcessRunner.GitAsync(workspace.Path, ct, "diff", "--cached", "--binary", "--no-ext-diff", "--no-textconv", workspace.BaseCommit);
  }

  private static string ConfigCopy(WorkspaceInfo workspace) => Path.GetFullPath(workspace.Path).TrimEnd(Path.DirectorySeparatorChar) + ".gitconfig";

  private static void CopyFolder(string source, string target)
  {
    foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
    {
      var destination = Path.Combine(target, Path.GetRelativePath(source, file));
      Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
      File.Copy(file, destination);
    }
  }

  /// <summary>The executor's side of one session: policy, budget, trajectory.</summary>
  private sealed class Host(ToolPolicy policy, string workspace, RunBudget budget, TimeProvider time, IExecutionProgress progress) : IAgentHost
  {
    private readonly object _gate = new();
    private readonly List<string> _trajectory = [];
    private readonly ToolCallBudget _calls = new(budget.MaxToolCalls, budget.RepeatsWithoutChange);
    private decimal _aiCredits;

    /// <summary>Why the tool-call budget or a stall stopped the session (REQ-9p94); <c>null</c> otherwise.</summary>
    public string? StopReason { get; private set; }

    public event Action? OverBudget;

    public long Tokens { get; private set; }

    public bool BudgetExceeded { get; private set; }

    public IReadOnlyList<string> Trajectory
    {
      get
      {
        lock (_gate)
        {
          return _trajectory.ToList();
        }
      }
    }

    public ToolDecision Decide(ToolRequest request)
    {
      var decision = policy.Decide(request);
      string? stop;
      lock (_gate)
      {
        stop = _calls.Count(request, decision.Allowed);
        if (stop is not null && StopReason is null)
        {
          StopReason = stop;
          BudgetExceeded = true;
        }
      }

      // The call that crosses the limit does not run (REQ-9p94 AC1, AC2).
      decision = stop is null ? decision : ToolDecision.Deny($"The factory stopped the run: {stop}");
      Append(new
      {
        kind = "tool",
        tool = request.Name,
        request = request.Kind.ToString().ToLowerInvariant(),
        command = request.Command,
        path = ToolActivity.Relative(request.Path, workspace),
        pattern = request.Pattern,
        allowed = decision.Allowed,
        reason = decision.Reason,
      });
      if (stop is not null)
      {
        OverBudget?.Invoke();
      }

      return decision;
    }

    public void ReportUsage(long inputTokens, long outputTokens, decimal aiCredits)
    {
      bool over;
      long total;
      lock (_gate)
      {
        Tokens += inputTokens + outputTokens;
        total = Tokens;
        _aiCredits += aiCredits;
        over = budget.MaxTokens is { } maxTokens && Tokens > maxTokens
          || budget.MaxAiCredits is { } maxCredits && _aiCredits > maxCredits;
        BudgetExceeded |= over;
      }

      Append(new { kind = "usage", inputTokens, outputTokens, aiCredits, total });
      progress.Tokens(total);
      if (over)
      {
        OverBudget?.Invoke();
      }
    }

    public void Record(string kind, string text) => Append(new { kind, text });

    private void Append(object entry)
    {
      string text;
      lock (_gate)
      {
        var line = JsonSerializer.SerializeToNode(entry)!.AsObject();
        line.Insert(0, "seq", _trajectory.Count + 1);
        line.Insert(1, "at", time.GetUtcNow().ToString("O"));
        text = line.ToJsonString();
        _trajectory.Add(text);
      }

      progress.Line(text);
    }
  }
}
