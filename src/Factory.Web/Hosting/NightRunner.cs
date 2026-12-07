using System.Text;
using Factory.Core;
using Factory.Core.Audit;
using Factory.Core.Bundles;
using Factory.Core.Configuration;
using Factory.Core.Domain;
using Factory.Core.Execution;
using Factory.Core.Guard;
using Factory.Core.Outbound;
using Factory.Core.Ports;
using Factory.Core.Runs;
using Factory.Core.Verification;
using Factory.Executors.TaskLoop;
using Factory.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Factory.Web.Hosting;

/// <summary>
/// Starts due runs and takes each through the night pipeline (REQ-004, REQ-005,
/// REQ-012, REQ-013): bundle, executor (or the task loop of REQ-026), patch guard,
/// verification, failure category, then branch, pull request and Jira comment through the
/// <see cref="OutboundWriter"/>. The <see cref="NightScheduler"/> calls
/// <see cref="TickAsync"/>; tests call it by hand.
/// </summary>
public sealed class NightRunner(
  IDbContextFactory<FactoryDbContext> contexts,
  FactoryConfigSource config,
  BundleStore bundles,
  ISourceMirror mirror,
  IEnumerable<IExecutor> executors,
  TaskLoopRunner taskLoop,
  IVerifier verifier,
  OutboundWriter outbound,
  ReviewService review,
  IAuditLog audit,
  IOptions<FactoryOptions> options,
  TimeProvider time,
  IHostEnvironment environment,
  ILogger<NightRunner> log)
{
  /// <summary>The actor of every write the scheduler makes.</summary>
  public const string Actor = "factory";

  private readonly SemaphoreSlim _tick = new(1, 1);

  private string DataDirectory => Path.GetFullPath(options.Value.DataDirectory, environment.ContentRootPath);

  public const string Stopped = "Stopped: the factory shut down while the run was going.";

  public const string Interrupted = "Interrupted: the factory stopped while the run was going.";

  /// <summary>
  /// Ends runs left Running by a factory that stopped without finishing them, e.g. after a
  /// crash (REQ-004 business rule). Called once when the scheduler starts. They are not
  /// restarted: a run's bundle is built once and its workspace may be half written.
  /// </summary>
  /// <returns>The ids of the runs it ended.</returns>
  public async Task<IReadOnlyList<int>> RecoverAsync(CancellationToken ct = default)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    var stale = await db.Runs.Where(r => r.Status == RunStatus.Running).Select(r => r.Id).ToListAsync(ct);
    foreach (var id in stale)
    {
      await FinishAsync(id, RunStatus.Cancelled, new RunResult { Summary = Interrupted, FailureCategory = FailureCategory.Infrastructure }, ct);
    }

    return stale;
  }

  /// <summary>Runs the due runs, at most <c>maxParallelRuns</c> at a time, and waits for them.</summary>
  /// <returns>The ids of the runs this tick started.</returns>
  public async Task<IReadOnlyList<int>> TickAsync(CancellationToken ct = default)
  {
    await _tick.WaitAsync(ct);
    try
    {
      var window = (await config.LoadAsync(ct)).RequireValid().Budgets.Night;
      var now = time.GetLocalNow();
      await using var db = await contexts.CreateDbContextAsync(ct);
      var planned = await db.Runs.Where(r => r.Status == RunStatus.Planned).OrderBy(r => r.Id).ToListAsync(ct);
      var due = planned.Where(r => IsDue(r, now, window)).Take(window.MaxParallelRuns).ToList();
      foreach (var run in due)
      {
        run.Status = RunStatus.Running;
        run.StartedAt = time.GetUtcNow();
      }

      await db.SaveChangesAsync(ct);
      await Task.WhenAll(due.Select(r => RunSafelyAsync(r.Id, ct)));
      return due.Select(r => r.Id).ToList();
    }
    finally
    {
      _tick.Release();
    }
  }

  /// <summary>Start-now runs are due at once; night runs inside their night's window (REQ-004 AC1).</summary>
  public static bool IsDue(Run run, DateTimeOffset localNow, NightWindow window) =>
    run.NotBefore is null || (localNow >= run.NotBefore && NightClock.IsInWindow(localNow, window, run.Night));

  private async Task RunSafelyAsync(int runId, CancellationToken ct)
  {
    try
    {
      await RunAsync(runId, ct);
    }
    catch (OperationCanceledException) when (ct.IsCancellationRequested)
    {
      // The factory is shutting down: the run must not stay Running (REQ-004 business rule).
      await FinishAsync(runId, RunStatus.Cancelled, new RunResult { Summary = Stopped, FailureCategory = FailureCategory.Infrastructure }, CancellationToken.None);
    }
    catch (Exception e)
    {
      log.LogError(e, "Run {RunId} failed in the factory", runId);
      await FinishAsync(runId, RunStatus.Failed, new RunResult { Summary = $"The factory failed: {e.Message}", FailureCategory = FailureCategory.Infrastructure }, CancellationToken.None);
    }
  }

  private async Task RunAsync(int runId, CancellationToken ct)
  {
    var factory = (await config.LoadAsync(ct)).RequireValid();
    Run run;
    Refinement refinement;
    Ticket ticket;
    await using (var db = await contexts.CreateDbContextAsync(ct))
    {
      run = await db.Runs.AsNoTracking().SingleAsync(r => r.Id == runId, ct);
      refinement = await db.Refinements.AsNoTracking().SingleAsync(r => r.Id == run.RefinementId, ct);
      ticket = await db.Tickets.AsNoTracking().SingleAsync(t => t.Key == run.TicketKey, ct);
    }

    await audit.RecordAsync(Actor, "run.start", $"run {run.Id}", $"{run.TicketKey} {run.RunType} {run.PromptVersion} on {run.Executor}", ct);
    var runType = factory.RunType(run.RunType);
    var stored = bundles.Create(new BundleRequest(run.Id, ticket, refinement.Spec, refinement.ImpactFiles, run.RunType, run.PromptVersion), factory, refinement.HiddenScenarios.Select(h => h.Content));
    await UpdateAsync(run.Id, r => r.BundlePath = stored.ZipPath, ct);

    var source = await mirror.RefreshAsync(options.Value.BaseBranch, ct);
    var executor = executors.Single(e => e.Name == run.Executor);
    if (runType.TaskLoop is not null && !TaskLoopRunner.SupportedExecutors.Contains(executor.Name))
    {
      // Planned before the run type became a task loop (REQ-026 AC10).
      await FinishAsync(run.Id, RunStatus.Failed, new RunResult { Summary = RunPlanner.TaskLoopNotSupported(run.RunType, executor.Name) + ".", BaseCommit = source.Commit }, ct);
      return;
    }

    var workspace = new WorkspaceInfo(Fresh("workspaces", run.Id), options.Value.BaseBranch, source.Commit, source.Path);
    var execution = runType.TaskLoop is null
      ? await ExecuteAsync(stored.Bundle, token => executor.ExecuteAsync(stored.Bundle, workspace, token), ct)
      : await ExecuteAsync(stored.Bundle, token => taskLoop.RunAsync(
          new TaskLoopRequest(executor, stored.Bundle, workspace, runType, factory.TaskLoop!, refinement.Spec, ticket.AcceptanceCriteria), token), ct);
    var result = ResultOf(execution, source.Commit);
    result.TrajectoryPath = await SaveTrajectoryAsync(run.Id, execution.Trajectory, ct);

    if (execution.Status != ExecutionStatus.Succeeded)
    {
      await FinishAsync(run.Id, RunStatus.Failed, result, ct);
      return;
    }

    var guard = PatchGuard.Check(execution.Patch, runType);
    result.GuardFindings = guard.Findings.Select(f => f.ToString()).ToList();
    if (guard.Rejected)
    {
      await FinishAsync(run.Id, RunStatus.Rejected, result, ct);
      return;
    }

    var verification = await verifier.VerifyAsync(
      new VerificationRequest(source.Path, source.Commit, execution.Patch, runType.TestCommand, refinement.HiddenScenarios, Fresh("verify", run.Id)), ct);
    result.Verified = verification.PatchApplied;
    result.TestsPassed = verification.Tests.Passed;
    result.TestsFailed = verification.Tests.Failed;
    result.ScenariosTotal = verification.Scenarios.Count;
    result.ScenariosPassed = verification.ScenariosPassed;
    result.ScenarioFailures = verification.Scenarios.Where(s => !s.Passed).Select(s => $"{s.Feature}: {s.Scenario}: {s.Message}").ToList();
    if (!verification.PatchApplied || verification.Tests.Failed > 0)
    {
      if (!verification.PatchApplied)
      {
        result.Summary += " The patch did not apply to a clean checkout.";
      }

      await FinishAsync(run.Id, RunStatus.Failed, result, ct);
      return;
    }

    await PublishAsync(run, ticket, result, ct);
    await FinishAsync(run.Id, RunStatus.Succeeded, result, ct);
    await ReviewAsync(result.PullRequestId!.Value, ct);
  }

  // The run's timeout covers the whole execution; for a task loop, every session in it (REQ-026 AC9).
  private static async Task<ExecutionResult> ExecuteAsync(ContextBundle bundle, Func<CancellationToken, Task<ExecutionResult>> execute, CancellationToken ct)
  {
    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
    timeout.CancelAfter(bundle.Manifest.Budget.Timeout);
    try
    {
      var result = await execute(timeout.Token);

      // The task loop returns its ledger when it is cancelled; a shutdown must still end the run as Cancelled.
      ct.ThrowIfCancellationRequested();
      return result;
    }
    catch (OperationCanceledException) when (!ct.IsCancellationRequested)
    {
      var tests = new TestResults(bundle.Manifest.TestCommand, 0, 0, 0, "Not run");
      return new ExecutionResult(ExecutionStatus.TimedOut, "", tests, new RunReport($"Stopped after the timeout of {bundle.Manifest.Budget.Timeout}.", [], []), [], [], bundle.Manifest.Budget.Timeout);
    }
  }

  private static RunResult ResultOf(ExecutionResult execution, string baseCommit) => new()
  {
    Status = execution.Status,
    Patch = execution.Patch,
    TestsPassed = execution.Tests.Passed,
    TestsFailed = execution.Tests.Failed,
    ExecutorTestsPassed = execution.Tests.Passed,
    ExecutorTestsFailed = execution.Tests.Failed,
    Summary = execution.Report.Summary,
    OpenQuestions = execution.Report.OpenQuestions.ToList(),
    StepsTaken = execution.Report.StepsTaken.ToList(),
    TokenUsage = execution.TokenUsage.ToList(),
    Duration = execution.Duration,
    BaseCommit = baseCommit,
  };

  /// <summary>Branch, pull request, Jira comment and the review request (REQ-005), all audited.</summary>
  private async Task PublishAsync(Run run, Ticket ticket, RunResult result, CancellationToken ct)
  {
    var repo = new RepositoryRef(options.Value.BitbucketProjectKey, options.Value.BitbucketRepositorySlug);
    var branch = $"factory/{run.TicketKey}-{run.Id}";
    var title = $"{run.TicketKey}: {ticket.Summary} (run {run.Id})";
    await outbound.PushBitbucketBranchAsync(Actor, repo, branch, options.Value.BaseBranch, result.Patch, title, ct);
    var pullRequest = await outbound.CreateBitbucketPullRequestAsync(Actor, repo, new NewPullRequest(title, RunReportOf(run, result), branch, options.Value.BaseBranch), ct);
    await outbound.AddJiraCommentAsync(Actor, run.TicketKey, $"The factory opened pull request #{pullRequest.Id} in {repo} from {branch}: {title}", ct);
    await audit.RecordAsync(Actor, "review.requested", $"{repo} #{pullRequest.Id}", "awaits the risk-based review (REQ-007)", ct);
    result.Branch = branch;
    result.PullRequestId = pullRequest.Id;
  }

  // The review must not fail a run whose pull request is already open; a person can review again from the board.
  private async Task ReviewAsync(int pullRequestId, CancellationToken ct)
  {
    try
    {
      await review.ReviewAsync(pullRequestId, Actor, ct);
    }
    catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
    {
      log.LogError(e, "The review of pull request #{PullRequestId} failed", pullRequestId);
      await audit.RecordAsync(Actor, "review.failed", $"#{pullRequestId}", e.Message, CancellationToken.None);
    }
  }

  /// <summary>The pull request description (REQ-005 AC6).</summary>
  public static string RunReportOf(Run run, RunResult result)
  {
    var text = new StringBuilder();
    text.AppendLine($"## Run {run.Id}: {run.TicketKey}, {run.RunType} {run.PromptVersion} on {run.Executor}").AppendLine();
    text.AppendLine(result.Summary).AppendLine();
    text.AppendLine($"- Tests: {result.TestsPassed} passed, {result.TestsFailed} failed (verified on a clean checkout of {result.BaseCommit})");
    text.AppendLine($"- Hidden scenarios: {result.ScenariosPassed ?? 0} of {result.ScenariosTotal ?? 0} passed");
    text.AppendLine($"- Tokens: {result.TokenUsage.Sum(t => t.Tokens)}");
    text.AppendLine($"- Factory configuration: {run.FactoryConfigCommit}");
    foreach (var finding in result.GuardFindings)
    {
      text.AppendLine($"- Patch guard: {finding}");
    }

    text.AppendLine().AppendLine("### Steps");
    foreach (var step in result.StepsTaken)
    {
      text.AppendLine($"- {step}");
    }

    text.AppendLine().AppendLine("### Open questions");
    text.AppendLine(result.OpenQuestions.Count == 0 ? "- None" : string.Join(Environment.NewLine, result.OpenQuestions.Select(q => $"- {q}")));
    foreach (var failure in result.ScenarioFailures)
    {
      text.AppendLine($"- Hidden scenario failed: {failure}");
    }

    return text.ToString();
  }

  private async Task FinishAsync(int runId, RunStatus status, RunResult result, CancellationToken ct)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    var run = await db.Runs.Include(r => r.Result).SingleAsync(r => r.Id == runId, ct);
    if (run.Result is not null)
    {
      db.RunResults.Remove(run.Result);
    }

    result.FailureCategory ??= FailureCategories.Of(status, result);
    run.Status = status;
    run.FinishedAt = time.GetUtcNow();
    run.Result = result;
    await db.SaveChangesAsync(ct);
    var category = result.FailureCategory is { } c ? $", {FailureCategories.Name(c)}" : "";
    await audit.RecordAsync(Actor, "run.finish", $"run {runId}", $"{status.ToString().ToLowerInvariant()}{category}", ct);
  }

  private async Task UpdateAsync(int runId, Action<Run> change, CancellationToken ct)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    change(await db.Runs.SingleAsync(r => r.Id == runId, ct));
    await db.SaveChangesAsync(ct);
  }

  /// <summary>The trajectory is sensitive (QUAL-010): a file only the service account can read.</summary>
  private async Task<string> SaveTrajectoryAsync(int runId, IReadOnlyList<string> trajectory, CancellationToken ct)
  {
    var folder = Path.Combine(DataDirectory, "trajectories");
    Directory.CreateDirectory(folder);
    Factory.Web.Secrets.FilePermissions.RestrictToOwner(folder);
    var file = Path.Combine(folder, $"run-{runId}.jsonl");
    await File.WriteAllLinesAsync(file, trajectory, ct);
    Factory.Web.Secrets.FilePermissions.RestrictToOwner(file);
    return file;
  }

  private string Fresh(string kind, int runId)
  {
    var path = Path.Combine(DataDirectory, kind, $"run-{runId}");
    if (Directory.Exists(path))
    {
      Directory.Delete(path, recursive: true);
    }

    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    return path;
  }
}

/// <summary>Ticks the <see cref="NightRunner"/> every 30 seconds (REQ-004 business rule).</summary>
public sealed class NightScheduler(NightRunner runner, IOptions<FactoryOptions> options, TimeProvider time, ILogger<NightScheduler> log) : BackgroundService
{
  public static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

  protected override async Task ExecuteAsync(CancellationToken stoppingToken)
  {
    try
    {
      await runner.RecoverAsync(stoppingToken);
    }
    catch (Exception e) when (e is not OperationCanceledException)
    {
      log.LogError(e, "Ending runs left over from the last start failed");
    }

    if (!options.Value.SchedulerEnabled)
    {
      return;
    }

    using var timer = new PeriodicTimer(Interval, time);
    while (await timer.WaitForNextTickAsync(stoppingToken))
    {
      try
      {
        await runner.TickAsync(stoppingToken);
      }
      catch (Exception e) when (e is not OperationCanceledException)
      {
        log.LogError(e, "The scheduler tick failed");
      }
    }
  }
}
