using System.Globalization;
using System.Text;
using Factory.Core;
using Factory.Core.Audit;
using Factory.Core.Bundles;
using Factory.Core.Configuration;
using Factory.Core.Domain;
using Factory.Core.Execution;
using Factory.Core.Guard;
using Factory.Core.Outbound;
using Factory.Core.Planning;
using Factory.Core.Ports;
using Factory.Core.Refinement;
using Factory.Core.Review;
using Factory.Core.Runs;
using Factory.Core.Verification;
using Factory.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Factory.Web.Hosting;

/// <summary>
/// Starts due runs and takes each through the night pipeline (REQ-004, REQ-005,
/// REQ-012, REQ-013): bundle, executor, patch guard, verification, failure
/// category, then branch, pull request and Jira comment through the
/// <see cref="OutboundWriter"/>. The <see cref="NightScheduler"/> calls
/// <see cref="TickAsync(bool, CancellationToken)"/>; tests call it by hand.
/// </summary>
public sealed partial class NightRunner(
  IDbContextFactory<FactoryDbContext> contexts,
  FactoryConfigSource config,
  BundleStore bundles,
  TrajectoryStore trajectories,
  RunProgress progress,
  RunWaits waits,
  ISourceMirror mirror,
  IEnumerable<IExecutor> executors,
  IVerifier verifier,
  ISourceControl sourceControl,
  OutboundWriter outbound,
  ReviewService review,
  IAuditLog audit,
  IOptions<FactoryOptions> options,
  TimeProvider time,
  IHostEnvironment environment,
  ILogger<NightRunner> log,
  EvidenceWriter evidence,
  WorkflowTransitions? workflow = null)
{
  /// <summary>The actor of every write the scheduler makes.</summary>
  public const string Actor = "factory";

  private readonly SemaphoreSlim _tick = new(1, 1);

  // Runs in progress, started by any tick; a slot frees as soon as its run ends (REQ-004 AC5).
  private readonly object _gate = new();
  private readonly List<Task> _running = [];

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

  /// <summary>Starts the due runs in the free slots (at most <c>maxParallelRuns</c> running at once) and waits for them.</summary>
  /// <returns>The ids of the runs this tick started.</returns>
  public Task<IReadOnlyList<int>> TickAsync(CancellationToken ct = default) => TickAsync(waitForRuns: true, ct);

  /// <summary>
  /// Starts the due runs in the free slots. The scheduler does not wait for them
  /// (<paramref name="waitForRuns"/> <c>false</c>), so the next tick fills a slot as soon as its run
  /// ended instead of after the slowest run of a batch.
  /// </summary>
  /// <returns>The ids of the runs this tick started.</returns>
  public async Task<IReadOnlyList<int>> TickAsync(bool waitForRuns, CancellationToken ct = default)
  {
    List<Task> started;
    List<int> ids;
    await _tick.WaitAsync(ct);
    try
    {
      var window = (await config.LoadAsync(ct)).RequireValid().Budgets.Night;
      int free;
      lock (_gate)
      {
        _running.RemoveAll(t => t.IsCompleted);
        free = Math.Max(0, window.MaxParallelRuns - _running.Count);
      }

      var now = time.GetLocalNow();
      await using var db = await contexts.CreateDbContextAsync(ct);
      var planned = await db.Runs.Where(r => r.Status == RunStatus.Planned).OrderBy(r => r.Id).ToListAsync(ct);
      waits.KeepOnly(planned.Select(r => r.Id).ToList());
      var dueNow = planned.Where(r => IsDue(r, now, window)).ToList();
      var due = window.WaitForSharedFiles ? await OutOfTheWayAsync(db, dueNow, free, ct) : dueNow.Take(free).ToList();
      // Followed before the runs are saved as running, so a run's page never shows a running run without progress (REQ-006 AC11).
      var trackers = due.ToDictionary(r => r.Id, r => progress.Start(r.Id, RunProgress.Phases.Bundle));
      try
      {
        ids = await StartAsync(db, due, ct);
      }
      catch
      {
        foreach (var id in trackers.Keys)
        {
          progress.End(id);
        }

        throw;
      }

      foreach (var id in trackers.Keys.Except(ids))
      {
        progress.End(id);
      }

      started = ids.Select(id => RunSafelyAsync(id, trackers[id], ct)).ToList();
      lock (_gate)
      {
        _running.AddRange(started);
      }
    }
    finally
    {
      _tick.Release();
    }

    if (waitForRuns)
    {
      await Task.WhenAll(started);
    }

    return ids;
  }

  /// <summary>
  /// Saves the runs as running, each only if it still waits to start (ADR-p72h): between reading them and now a person
  /// may have withdrawn the approval of a run's plan, which cancelled it (REQ-034 AC18). The status is read again and
  /// saved in one transaction that holds the database's write lock, so no withdrawal commits in between.
  /// </summary>
  /// <returns>The ids of the runs that started, in the order given.</returns>
  private async Task<List<int>> StartAsync(FactoryDbContext db, List<Run> due, CancellationToken ct)
  {
    if (due.Count == 0)
    {
      return [];
    }

    await using var transaction = await db.Database.BeginTransactionAsync(ct);
    var ids = due.Select(r => r.Id).ToList();
    var waiting = await db.Runs.AsNoTracking().Where(r => ids.Contains(r.Id) && r.Status == RunStatus.Planned).Select(r => r.Id).ToListAsync(ct);
    var starting = due.Where(r => waiting.Contains(r.Id)).ToList();
    foreach (var run in starting)
    {
      run.Status = RunStatus.Running;
      run.StartedAt = time.GetUtcNow();
    }

    await db.SaveChangesAsync(ct);
    await transaction.CommitAsync(ct);
    return starting.Select(r => r.Id).ToList();
  }

  /// <summary>
  /// The first <paramref name="free"/> of the due runs that wait for no run changing the same files (REQ-bzw6,
  /// ADR-c4wf), in planned order. A run that waits gets its reason in <see cref="RunWaits"/> and holds its own
  /// files for the runs planned after it (AC3).
  /// </summary>
  private async Task<List<Run>> OutOfTheWayAsync(FactoryDbContext db, List<Run> due, int free, CancellationToken ct)
  {
    var chosen = new List<Run>();
    if (free == 0 || due.Count == 0)
    {
      return chosen;
    }

    var laned = due.Where(InLane).ToList();
    if (laned.Count == 0)
    {
      return due.Take(free).ToList();
    }

    var running = await db.Runs.AsNoTracking().Where(r => r.Status == RunStatus.Running && r.PlanId != null && r.FixOfRunId == null).ToListAsync(ct);
    var reviewing = await OpenPullRequestRunsAsync(db, ct);
    var planIds = laned.Concat(running).Concat(reviewing.Select(r => r.Run)).Select(r => r.PlanId!.Value).Distinct().ToList();
    var files = (await db.Plans.AsNoTracking().Where(p => planIds.Contains(p.Id)).ToListAsync(ct))
      .ToDictionary(p => p.Id, p => FileLanes.FilesOf(p.Tasks.SelectMany(t => t.Files)));
    IReadOnlyCollection<string> FilesOf(Run run) => files.GetValueOrDefault(run.PlanId!.Value) ?? [];

    var holders = running.Select(r => new LaneHolder(r.Id, r.TicketKey, FilesOf(r), LaneHold.Running))
      .Concat(reviewing.Select(r => new LaneHolder(r.Run.Id, r.Run.TicketKey, FilesOf(r.Run), LaneHold.OpenPullRequest, r.PullRequestId)))
      .ToList();
    foreach (var run in due)
    {
      if (chosen.Count == free)
      {
        break;
      }

      if (!InLane(run))
      {
        chosen.Add(run);
        continue;
      }

      var wait = FileLanes.WaitsFor(run.TicketKey, FilesOf(run), holders);
      if (wait is not null)
      {
        waits.Set(run.Id, wait.Reason);
        holders.Add(new LaneHolder(run.Id, run.TicketKey, FilesOf(run), LaneHold.PlannedBefore));
        continue;
      }

      waits.Clear(run.Id);
      chosen.Add(run);
      holders.Add(new LaneHolder(run.Id, run.TicketKey, FilesOf(run), LaneHold.Running));
    }

    return chosen;
  }

  // Review fix runs and runs without a plan never wait and hold no file back (REQ-bzw6 AC4).
  private static bool InLane(Run run) => run.PlanId is not null && run.FixOfRunId is null;

  // Runs whose factory pull request is open (REQ-bzw6 AC2); none when the pull requests cannot be listed (ADR-c4wf).
  private async Task<List<(Run Run, int PullRequestId)>> OpenPullRequestRunsAsync(FactoryDbContext db, CancellationToken ct)
  {
    IReadOnlyList<PullRequest> open;
    try
    {
      open = await sourceControl.ListPullRequestsAsync(new RepositoryRef(options.Value.Repository.Owner, options.Value.Repository.Name), ct);
    }
    catch (Exception e) when (e is not OperationCanceledException)
    {
      log.LogWarning(e, "The open pull requests could not be listed; runs do not wait for them this tick");
      return [];
    }

    var ids = open.Where(p => p.FromBranch.StartsWith(ReviewService.BranchPrefix, StringComparison.Ordinal)).Select(p => p.Id).ToList();
    if (ids.Count == 0)
    {
      return [];
    }

    var runs = await db.Runs.AsNoTracking().Include(r => r.Result)
      .Where(r => r.FixOfRunId == null && r.PlanId != null && r.Result!.PullRequestId != null && ids.Contains(r.Result.PullRequestId!.Value))
      .ToListAsync(ct);
    return runs.Select(r => (r, r.Result!.PullRequestId!.Value)).ToList();
  }

  /// <summary>Waits until every started run has ended, e.g. when the factory shuts down.</summary>
  public Task WhenIdleAsync()
  {
    lock (_gate)
    {
      return Task.WhenAll(_running.ToList());
    }
  }

  /// <summary>
  /// Runs are due at once (REQ-004 AC4, ADR-0040). Only a run planned for the night window before
  /// runs started now, with <see cref="Run.NotBefore"/> set, still waits for its window.
  /// </summary>
  public static bool IsDue(Run run, DateTimeOffset localNow, NightWindow window) =>
    run.NotBefore is null || (localNow >= run.NotBefore && NightClock.IsInWindow(localNow, window, run.Night));

  // The progress is followed until the run's end is stored (REQ-006 AC11).
  private async Task RunSafelyAsync(int runId, IExecutionProgress tracker, CancellationToken shutdown)
  {
    // Registered before the first await, so a run saved as running can be stopped at once (REQ-006 AC13).
    var source = CancellationTokenSource.CreateLinkedTokenSource(shutdown);
    var stop = new RunStop(source);
    _stops[runId] = stop;
    try
    {
      await RunAsync(runId, tracker, source.Token);
    }
    catch (OperationCanceledException) when (stop.By is { } user)
    {
      await EndStoppedAsync(runId, user);
    }
    catch (OperationCanceledException) when (shutdown.IsCancellationRequested)
    {
      // The factory is shutting down: the run must not stay Running (REQ-004 business rule).
      await FinishIfRunningAsync(runId, RunStatus.Cancelled, new RunResult { Summary = Stopped, FailureCategory = FailureCategory.Infrastructure });
    }
    catch (Exception e)
    {
      log.LogError(e, "Run {RunId} failed in the factory", runId);
      await FinishIfRunningAsync(runId, RunStatus.Failed, new RunResult { Summary = $"The factory failed: {e.Message}", FailureCategory = FailureCategory.Infrastructure });
    }
    finally
    {
      _stops.TryRemove(runId, out _);
      source.Dispose();
      progress.End(runId);
    }
  }

  private async Task RunAsync(int runId, IExecutionProgress tracker, CancellationToken ct)
  {
    try
    {
      await RunPipelineAsync(runId, tracker, ct);
    }
    finally
    {
      // The results are in the database; the checkouts hold built agent code and only fill the disk (REQ-004 AC7).
      foreach (var kind in new[] { "workspaces", "verify" })
      {
        foreach (var round in Enumerable.Range(0, CriticRules.MaxRounds + 1))
        {
          DeleteQuietly(Path.Combine(DataDirectory, kind, FolderName(runId, round == 0 ? null : round)));
        }
      }
    }
  }

  private async Task RunPipelineAsync(int runId, IExecutionProgress tracker, CancellationToken ct)
  {
    var factory = (await config.LoadAsync(ct)).RequireValid();
    Run run;
    Refinement? refinement;
    ImplementationPlan? plan;
    Ticket ticket;
    await using (var db = await contexts.CreateDbContextAsync(ct))
    {
      run = await db.Runs.AsNoTracking().SingleAsync(r => r.Id == runId, ct);
      // Report-level runs may be planned without a refinement (REQ-024 AC4).
      refinement = run.RefinementId is { } refinementId ? await db.Refinements.AsNoTracking().SingleAsync(r => r.Id == refinementId, ct) : null;
      plan = run.PlanId is { } planId ? await db.Plans.AsNoTracking().SingleAsync(p => p.Id == planId, ct) : null;
      ticket = await db.Tickets.AsNoTracking().SingleAsync(t => t.Key == run.TicketKey, ct);
    }

    // With hidden scenarios off, nothing of the refinement grades the run or goes into its pull request (REQ-038 AC10, ADR-xj9m).
    var hiddenOn = options.Value.Scenarios.Hidden;
    var graded = hiddenOn ? refinement : null;
    var hidden = graded?.HiddenScenarios ?? [];
    // The hidden features and the step definitions the factory wrote for them grade the run (REQ-qj87, ADR-phw6).
    var suite = graded is null ? AcceptanceSuite.Of([]) : AcceptanceSuites.For(graded);

    await audit.RecordAsync(Actor, "run.start", $"run {run.Id}", $"{run.TicketKey} {run.RunType} {run.PromptVersion} on {run.Executor}", ct);
    var runType = factory.RunType(run.RunType);
    // A review fix starts from the pull request's head and adds a commit to its branch (REQ-nj7d, ADR-wkm7).
    var fix = run.FixOfRunId is { } openerId ? await FixTargetAsync(run, openerId, factory, ct) : null;
    if (workflow is not null && runType.Autonomy != Autonomy.Report && fix is null)
    {
      // REQ-jby9 AC6: a run that may change code moves its ticket; a report run and a review fix leave it where it is.
      await workflow.MoveAsync(Actor, run.TicketKey, WorkflowStep.RunStarted, ct);
    }

    var history = await RunHistoryAsync(run, runType, ct);
    var planText = plan is null ? "" : PlanReview.Markdown(plan, refinement?.Answers.Rules.Select(r => r.Name).ToList() ?? [], factory.RiskZones);
    // The plan's files; a run without a plan keeps an older refinement's impact files (ADR-0048).
    var impactFiles = plan is null ? refinement?.ImpactFiles ?? [] : PlanReview.Files(plan);
    var stored = bundles.Create(new BundleRequest(run.Id, ticket, refinement?.Spec ?? "", impactFiles, run.RunType, run.PromptVersion, history, planText, refinement?.VisibleScenarios ?? [], fix?.Input, graded is null ? null : [.. AcceptanceSuites.GuardedPaths(graded, options.Value.Scenarios, run.TicketKey)]), factory, hidden.Select(h => h.Content));
    await UpdateAsync(run.Id, r => r.BundlePath = stored.ZipPath, ct);

    tracker.Phase(RunProgress.Phases.Source);
    var sourceBranch = fix?.Branch ?? options.Value.BaseBranch;
    var source = await mirror.RefreshAsync(sourceBranch, ct);
    var executor = executors.Single(e => e.Name == run.Executor);
    var workspace = new WorkspaceInfo(Fresh("workspaces", FolderName(run.Id)), sourceBranch, source.Commit, source.Path);
    var execution = await ExecuteAsync(executor, stored.Bundle, workspace, tracker, ct);
    var result = ResultOf(execution, source.Commit);
    result.TrajectoryPath = trajectories.Write(run.Id, execution.Trajectory);
    result.ChangeNotes = ChangeNotes.Of(execution.Patch, execution.Report.ChangeNotes);

    if (execution.Status != ExecutionStatus.Succeeded)
    {
      result.Summary = FailureReasons.Append(result.Summary, FailureReasons.Of(execution));
      await FinishAsync(run.Id, RunStatus.Failed, result, ct);
      return;
    }

    tracker.Phase(RunProgress.Phases.Guard);
    result.UnplannedFiles = UnplannedFiles.Of(execution.Patch, impactFiles);
    var guard = PatchGuard.Check(
      execution.Patch,
      fix is null ? runType : ReviewFix.GuardRules(runType, fix.OpenerRunType),
      graded is null ? null : AcceptanceSuites.GuardedPaths(graded, options.Value.Scenarios, run.TicketKey),
      fix is null ? null : ReviewFix.AddedFiles(fix.Input.Diff));
    result.GuardFindings = guard.Findings.Select(f => f.ToString()).ToList();
    if (guard.Rejected)
    {
      await FinishAsync(run.Id, RunStatus.Rejected, result, ct);
      return;
    }

    if (runType.Autonomy == Autonomy.Report)
    {
      // Nothing to verify or publish: the report is the result (REQ-024 AC2).
      await FinishAsync(run.Id, RunStatus.Succeeded, result, ct);
      return;
    }

    tracker.Phase(RunProgress.Phases.Verify);
    // Fail-to-pass and pass-to-pass need hidden scenarios; with them off the tests alone grade the run (ADR-xj9m).
    var failToPass = hiddenOn && runType.VerifyFailToPass;
    var passToPass = hiddenOn && runType.VerifyPassToPass;
    if (!hiddenOn && (runType.VerifyFailToPass || runType.VerifyPassToPass))
    {
      result.Summary = FailureReasons.Append(result.Summary, HiddenOffNote(runType.VerifyFailToPass));
    }

    var checks = new VerifyChecks(runType, suite, failToPass, passToPass, hidden.Count, graded is null ? [] : AcceptanceSuites.RestoredFolders(graded, options.Value.Scenarios));
    var verification = await VerifyPatchAsync(source, execution.Patch, checks, FolderName(run.Id), ct);
    if (!RecordVerification(result, verification, execution.Patch, checks))
    {
      await FinishAsync(run.Id, RunStatus.Failed, result, ct);
      return;
    }

    if (fix is null && runType.CriticRounds > 0)
    {
      // REQ-mj26: the run meets its critics before anything is pushed; a round that fails leaves the verified patch.
      var critic = new CriticRun(run, ticket, refinement, factory, runType, source, executor, checks, tracker,
        new BundleRequest(run.Id, ticket, refinement?.Spec ?? "", impactFiles, run.RunType, run.PromptVersion, "", planText, refinement?.VisibleScenarios ?? [], null, graded is null ? null : [.. AcceptanceSuites.GuardedPaths(graded, options.Value.Scenarios, run.TicketKey)]),
        hidden.Select(h => h.Content).ToList(),
        graded is null ? null : AcceptanceSuites.GuardedPaths(graded, options.Value.Scenarios, run.TicketKey),
        impactFiles,
        execution.Trajectory);
      await CriticRoundsAsync(critic, result, ct);
    }

    tracker.Phase(RunProgress.Phases.Publish);
    try
    {
      if (fix is null)
      {
        await PublishAsync(run, ticket, result, runType.Autonomy, graded is null ? null : AcceptanceSuites.PullRequestFiles(graded, options.Value.Scenarios, run.TicketKey), ct);
      }
      else
      {
        await PublishFixAsync(run, fix, result, ct);
      }
    }
    catch (Exception e) when (e is not OperationCanceledException)
    {
      // What was written stays recorded (branch, pull request), so a person can pick it up (REQ-005 AC8).
      log.LogError(e, "Publishing run {RunId} failed", run.Id);
      result.Summary += $" Publishing failed: {e.Message}";
      result.FailureCategory = FailureCategory.Infrastructure;
      await FinishAsync(run.Id, RunStatus.Failed, result, ct);
      return;
    }

    await FinishAsync(run.Id, RunStatus.Succeeded, result, ct);
    if (result.PullRequestId is { } pullRequestId)
    {
      await ReviewAsync(pullRequestId, ct);
    }
  }

  /// <summary>What a review fix run changes (REQ-nj7d): the pull request, its branch and the head the fix starts from.</summary>
  /// <param name="ExpectedHead">The branch's head when the fix was started, checked again when the run starts; the push must still find it (AC5).</param>
  /// <param name="OpenerRunType">The run type of the run that opened the pull request; its protected paths apply too (AC4).</param>
  private sealed record FixTarget(int PullRequestId, string Branch, string ExpectedHead, RunTypeConfig? OpenerRunType, ReviewFixInput Input);

  private async Task<FixTarget> FixTargetAsync(Run run, int openerId, FactoryConfig factory, CancellationToken ct)
  {
    var repo = new RepositoryRef(options.Value.Repository.Owner, options.Value.Repository.Name);
    Run opener;
    List<ReviewFinding> findings;
    await using (var db = await contexts.CreateDbContextAsync(ct))
    {
      opener = await db.Runs.AsNoTracking().Include(r => r.Result).SingleAsync(r => r.Id == openerId, ct);
      var pullRequestId = opener.Result?.PullRequestId ?? throw new InvalidOperationException($"Run {openerId} opened no pull request");
      findings = await db.ReviewFindings.AsNoTracking()
        .Where(f => f.ProjectKey == repo.ProjectKey && f.RepositorySlug == repo.Slug && f.PullRequestId == pullRequestId && f.FixRunId == run.Id)
        .ToListAsync(ct);
    }

    var id = opener.Result!.PullRequestId!.Value;
    var pullRequest = await sourceControl.GetPullRequestAsync(repo, id, ct) ?? throw new InvalidOperationException($"Pull request #{id} does not exist");
    if (pullRequest.State != PullRequestState.Open)
    {
      throw new InvalidOperationException($"Pull request #{id} is {pullRequest.State.ToString().ToLowerInvariant()}: a review fix changes only an open pull request");
    }

    var head = (await sourceControl.ListBranchesAsync(repo, ct)).FirstOrDefault(b => b.Name == pullRequest.FromBranch)
      ?? throw new InvalidOperationException($"Branch {pullRequest.FromBranch} of pull request #{id} does not exist");
    // The fix must land on the head the reviewer judged: a branch that moved since is not fixed blindly (AC5).
    if (run.FixHeadCommit is { } judged && judged != head.LatestCommit)
    {
      throw new InvalidOperationException($"The branch changed: {pullRequest.FromBranch} is at {head.LatestCommit}, not at {judged} where the fix was started");
    }

    var diff = await sourceControl.GetPullRequestDiffAsync(repo, id, ct);
    var openerType = factory.RunTypes.GetValueOrDefault(opener.RunType);
    return new FixTarget(id, pullRequest.FromBranch, head.LatestCommit, openerType, new ReviewFixInput(id, diff, ReviewFix.Markdown(findings)));
  }

  /// <summary>
  /// Adds the verified patch as one commit to the pull request's branch on top of the head the run started from
  /// (REQ-nj7d AC5, ADR-wkm7), names it in Jira and marks the findings the run took as fixed (AC6).
  /// </summary>
  private async Task PublishFixAsync(Run run, FixTarget fix, RunResult result, CancellationToken ct)
  {
    var repo = new RepositoryRef(options.Value.Repository.Owner, options.Value.Repository.Name);
    var message = $"{run.TicketKey}: address accepted review findings of pull request #{fix.PullRequestId} (run {run.Id})";
    var pushed = await outbound.PushCommitAsync(Actor, repo, fix.Branch, fix.ExpectedHead, result.Patch, message, ct);
    result.Branch = fix.Branch;
    result.PullRequestId = fix.PullRequestId;
    await outbound.AddJiraCommentAsync(Actor, run.TicketKey, $"The factory pushed commit {pushed.LatestCommit} to pull request #{fix.PullRequestId} in {repo} ({fix.Branch}): it addresses the accepted review findings (run {run.Id}).", ct);

    await using var db = await contexts.CreateDbContextAsync(ct);
    var taken = await db.ReviewFindings.Where(f => f.ProjectKey == repo.ProjectKey && f.RepositorySlug == repo.Slug && f.PullRequestId == fix.PullRequestId && f.FixRunId == run.Id).ToListAsync(ct);
    foreach (var finding in taken.Where(f => f.Status == FindingStatus.Accepted))
    {
      finding.Status = FindingStatus.Fixed;
    }

    await db.SaveChangesAsync(ct);
  }

  // Only a prompt that asks for the run history gets it (REQ-029): other runs need no extra query.
  private async Task<string> RunHistoryAsync(Run run, RunTypeConfig runType, CancellationToken ct)
  {
    if (!runType.PromptTemplates.TryGetValue(run.PromptVersion, out var template) || !PromptTemplate.Uses(template, "runHistory"))
    {
      return "";
    }

    await using var db = await contexts.CreateDbContextAsync(ct);
    var finished = await db.Runs.AsNoTracking().Include(r => r.Result)
      .Where(r => r.Id != run.Id && r.Result != null && r.RunType != run.RunType)
      .OrderByDescending(r => r.Id)
      .Take(RunHistory.MaxRuns)
      .ToListAsync(ct);
    return RunHistory.Describe(finished);
  }

  /// <summary>
  /// Why a bug fix is not proven (REQ-027): no hidden scenario runs and fails on the base commit (the bug is not
  /// reproduced, a spec problem), or a reproducing scenario still fails with the patch (the fix does not work). Pure.
  /// </summary>
  /// <returns><c>null</c> when the patch turns every reproducing scenario green, or did not apply (reported as usual).</returns>
  /// <summary>
  /// A run with hidden scenarios of which none ran with the patch checked nothing and fails (REQ-qj87 AC11): unbound
  /// steps or a missing test project must not read as a success. Pure.
  /// </summary>
  /// <summary>What a run's summary says when its run type asks for fail-to-pass or pass-to-pass while hidden scenarios are off (ADR-xj9m).</summary>
  internal static string HiddenOffNote(bool failToPass) =>
    $"Hidden scenarios are off: {(failToPass ? "fail-to-pass" : "pass-to-pass")} was not checked, the tests alone graded the run.";

  internal static (string Reason, FailureCategory Category)? NothingRanProblem(int hiddenFeatures, VerificationResult verification)
  {
    if (hiddenFeatures == 0 || !verification.PatchApplied || verification.Scenarios.Any(s => s.Ran))
    {
      return null;
    }

    var why = verification.Scenarios.Select(s => s.Message).Where(m => m.Length > 0).Distinct().Take(3).ToList();
    return ($"No hidden scenario ran with the patch{(why.Count == 0 ? "" : $" ({string.Join("; ", why)})")}: nothing graded the change.", FailureCategory.MissingTests);
  }

  internal static (string Reason, FailureCategory Category)? FailToPassProblem(VerificationResult verification)
  {
    if (!verification.PatchApplied)
    {
      return null;
    }

    if (verification.Reproducing.Count == 0)
    {
      var notRun = verification.NotRunOnBase;
      var why = notRun.Count == 0 ? "" : $" ({notRun.Count} could not run there: {string.Join("; ", notRun.Select(s => s.Message).Distinct())})";
      return ($"No hidden scenario fails on the base commit{why}: the bug is not reproduced, so the fix cannot be verified.", FailureCategory.Spec);
    }

    var still = verification.StillFailing;
    return still.Count == 0
      ? null
      : ($"{still.Count} of {verification.Reproducing.Count} reproducing hidden scenarios still fail with the patch: the bug is not fixed.", FailureCategory.Prompt);
  }

  /// <summary>
  /// Why a refactoring is not proven to keep the behaviour (REQ-022 AC9–AC11, ADR-yg8h), in this order: a hidden
  /// scenario does not pass on the base commit (it does not describe today's behaviour, a spec problem); the
  /// patch's tests fail on the base commit (they do not pin today's behaviour); a scenario that passed on the
  /// base commit does not pass with the patch (the behaviour changed). Pure.
  /// </summary>
  /// <returns><c>null</c> when everything passed before and after, or the patch did not apply (reported as usual).</returns>
  internal static (string Reason, FailureCategory Category)? PassToPassProblem(VerificationResult verification)
  {
    if (!verification.PatchApplied)
    {
      return null;
    }

    var notPassing = verification.NotPassingOnBase;
    if (notPassing.Count > 0)
    {
      var notRun = notPassing.Count(s => !s.Ran);
      var why = notRun == 0 ? "" : $" ({notRun} could not run there: {string.Join("; ", notPassing.Where(s => !s.Ran).Select(s => s.Message).Distinct())})";
      return ($"{notPassing.Count} hidden scenarios do not pass on the base commit{why}: a scenario that does not hold today does not describe today's behaviour, so a refactoring cannot keep it.", FailureCategory.Spec);
    }

    if (verification.BaseTests is { Failed: > 0 } baseTests)
    {
      return ($"The patch's tests fail on the base commit without the code change ({baseTests.Failed} failed): they do not pin today's behaviour, so they cannot show it was kept.", FailureCategory.Prompt);
    }

    var broken = verification.Broken;
    return broken.Count == 0
      ? null
      : ($"{broken.Count} hidden scenarios pass on the base commit and fail with the patch: the refactoring changed the behaviour ({string.Join("; ", broken.Select(s => s.Scenario))}).", FailureCategory.Prompt);
  }

  /// <summary>What verification checks for a run: its run type's checks and the hidden scenarios (REQ-013).</summary>
  /// <param name="RestoredFolders">The step folders verification puts back to the base commit (REQ-qj87 AC22).</param>
  private sealed record VerifyChecks(RunTypeConfig RunType, AcceptanceSuite Suite, bool FailToPass, bool PassToPass, int HiddenFeatures, IReadOnlyCollection<string> RestoredFolders);

  private Task<VerificationResult> VerifyPatchAsync(SourceSnapshot source, string patch, VerifyChecks checks, string folder, CancellationToken ct) =>
    verifier.VerifyAsync(new VerificationRequest(source.Path, source.Commit, patch, checks.RunType.TestCommand, checks.Suite, Fresh("verify", folder), checks.FailToPass, checks.PassToPass, checks.RunType.Mutation), ct);

  /// <summary>
  /// Writes what verification found into <paramref name="result"/> (REQ-013, REQ-027, REQ-022, REQ-bgg8, REQ-qj87 AC11).
  /// A later call for another patch of the run replaces what an earlier one wrote (REQ-mj26 AC5).
  /// </summary>
  /// <returns>Whether the patch passed; when it did not, the result's summary says why.</returns>
  private static bool RecordVerification(RunResult result, VerificationResult verification, string patch, VerifyChecks checks)
  {
    var runType = checks.RunType;
    result.Verified = verification.PatchApplied;
    result.TestsPassed = verification.Tests.Passed;
    result.TestsFailed = verification.Tests.Failed;
    if (verification.PatchApplied)
    {
      result.TestCommand = runType.TestCommand;
      result.TestOutput = RunResult.TailOf(verification.Tests.Output);
    }

    result.ScenariosTotal = verification.Scenarios.Count;
    result.ScenariosPassed = verification.ScenariosPassed;
    result.ScenarioFailures = ScenarioFailures(verification.Scenarios, patch, checks.RestoredFolders);
    result.MutationFlag = null;
    if (runType.Mutation is { } mutation)
    {
      Record(result, verification.Mutation, mutation);
    }

    if (checks.FailToPass)
    {
      result.ScenariosReproducing = verification.Reproducing.Count;
    }

    if (checks.PassToPass)
    {
      result.ScenariosKept = (verification.BaseScenarios ?? []).Count(s => s.Passed);
      result.BaseTestsPassed = verification.BaseTests?.Passed;
    }

    // A fail-to-pass or pass-to-pass reason is the more specific one; nothing ran is the last resort (REQ-qj87 AC11).
    var problem = (checks.FailToPass ? FailToPassProblem(verification)
      : checks.PassToPass ? PassToPassProblem(verification)
      : null) ?? NothingRanProblem(checks.HiddenFeatures, verification);
    if (problem is { } found)
    {
      result.Summary += " " + found.Reason;
      result.FailureCategory = found.Category;
      // When the tests failed on the base commit, their output there is the one that explains the failure.
      if (verification.BaseTests is { Failed: > 0 } baseTests && verification.NotPassingOnBase.Count == 0)
      {
        result.TestOutput = RunResult.TailOf(baseTests.Output);
      }

      return false;
    }

    if (!verification.PatchApplied || verification.Tests.Failed > 0)
    {
      result.Summary = verification.PatchApplied
        ? FailureReasons.Append(result.Summary, FailureReasons.Tests(verification.Tests with { Command = runType.TestCommand }, " on a clean checkout with the patch"))
        : FailureReasons.Append(result.Summary, "The patch did not apply to a clean checkout.");
      return false;
    }

    return true;
  }

  private static async Task<ExecutionResult> ExecuteAsync(IExecutor executor, ContextBundle bundle, WorkspaceInfo workspace, IExecutionProgress tracker, CancellationToken ct)
  {
    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
    timeout.CancelAfter(TimeLimit(bundle.Manifest.Budget, executor));
    try
    {
      return await executor.ExecuteAsync(bundle, workspace, tracker, timeout.Token);
    }
    catch (OperationCanceledException) when (!ct.IsCancellationRequested)
    {
      var tests = new TestResults(bundle.Manifest.TestCommand, 0, 0, 0, "Not run");
      return new ExecutionResult(ExecutionStatus.TimedOut, "", tests, new RunReport($"Stopped after the timeout of {bundle.Manifest.Budget.Timeout}.", [], []), [], [], bundle.Manifest.Budget.Timeout, bundle.Manifest.Model);
    }
  }

  /// <summary>When the orchestrator stops a run: after the executor's own limits, the run's timeout plus its overhead (REQ-004 AC8).</summary>
  public static TimeSpan TimeLimit(RunBudget budget, IExecutor executor) => budget.Timeout + executor.Overhead;

  private static RunResult ResultOf(ExecutionResult execution, string baseCommit) => new()
  {
    Status = execution.Status,
    Patch = execution.Patch,
    TestsPassed = execution.Tests.Passed,
    TestsFailed = execution.Tests.Failed,
    ExecutorTestsPassed = execution.Tests.Passed,
    ExecutorTestsFailed = execution.Tests.Failed,
    TestCommand = execution.Tests.Command,
    TestOutput = RunResult.TailOf(execution.Tests.Output),
    Summary = execution.Report.Summary,
    OpenQuestions = execution.Report.OpenQuestions.ToList(),
    StepsTaken = execution.Report.StepsTaken.ToList(),
    TokenUsage = execution.TokenUsage.ToList(),
    Model = execution.Model,
    Duration = execution.Duration,
    BaseCommit = baseCommit,
  };

  /// <summary>
  /// Branch, pull request, Jira comment and the review request (REQ-005), all audited. The branch
  /// and the pull request are recorded on the result as soon as each exists. At autonomy
  /// <see cref="Autonomy.Branch"/> it stops after the branch and names it in Jira (REQ-024 AC3).
  /// </summary>
  private async Task PublishAsync(Run run, Ticket ticket, RunResult result, Autonomy autonomy, FilesCommit? acceptance, CancellationToken ct)
  {
    var repo = new RepositoryRef(options.Value.Repository.Owner, options.Value.Repository.Name);
    var branch = $"factory/{run.TicketKey}-{run.Id}";
    var title = $"{run.TicketKey}: {ticket.Summary} (run {run.Id})";
    await outbound.PushRepositoryBranchAsync(Actor, repo, branch, options.Value.BaseBranch, result.Patch, title, result.BaseCommit is { Length: > 0 } verified ? verified : null, acceptance, ct);
    result.Branch = branch;
    if (autonomy == Autonomy.Branch)
    {
      await outbound.AddJiraCommentAsync(Actor, run.TicketKey, $"The factory pushed {branch} in {repo} (run {run.Id}, verified); a person decides whether it becomes a pull request.", ct);
      return;
    }

    var pullRequest = await outbound.OpenPullRequestAsync(Actor, repo, new NewPullRequest(title, RunReportOf(run, result, acceptance), branch, options.Value.BaseBranch), ct);
    result.PullRequestId = pullRequest.Id;
    await outbound.AddJiraCommentAsync(Actor, run.TicketKey, $"The factory opened pull request #{pullRequest.Id} in {repo} from {branch}: {title}", ct);
    if (workflow is not null)
    {
      await workflow.MoveAsync(Actor, run.TicketKey, WorkflowStep.PullRequestOpened, ct);
    }

    await audit.RecordAsync(Actor, "review.requested", $"{repo} #{pullRequest.Id}", "awaits the risk-based review (REQ-007)", ct);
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

  /// <summary>
  /// Stores what mutation testing found (REQ-bgg8 AC5) and flags a score below the run type's threshold (AC6). The flag
  /// never changes the run's status: a weak score is for the reviewer to judge (ADR-9x4h).
  /// </summary>
  internal static void Record(RunResult result, MutationResult mutation, MutationSettings settings)
  {
    result.MutationSummary = mutation.Summary;
    if (!mutation.Ran)
    {
      return;
    }

    result.MutantsKilled = mutation.Detected;
    result.MutantsCounted = mutation.Counted;
    if (settings.Threshold is { } threshold && mutation.Score is { } score && score < threshold)
    {
      result.MutationFlag = $"Mutation score {MutationResult.Percent(score)}% is below the run type's threshold of {threshold}%";
    }
  }

  /// <summary>"10 of 12 mutants killed (83%)", or the reason it did not run; <c>null</c> for a run type without mutation testing.</summary>
  public static string? MutationLine(RunResult result) => result.MutantsCounted is { } counted
    ? MutationResult.Describe(result.MutantsKilled ?? 0, counted)
    : result.MutationSummary.Length > 0 ? result.MutationSummary : null;

  /// <summary>The pull request description (REQ-005 AC6).</summary>
  /// <summary>The run report's model line when no model was named: the agent's runtime chose it (REQ-005 AC10).</summary>
  public const string RuntimeDefaultModel = "chosen by the agent's runtime (no model was named)";

  public static string RunReportOf(Run run, RunResult result, FilesCommit? acceptance = null)
  {
    var text = new StringBuilder();
    text.AppendLine(CultureInfo.InvariantCulture, $"## Run {run.Id}: {run.TicketKey}, {run.RunType} {run.PromptVersion} on {run.Executor}").AppendLine();
    text.AppendLine(result.Summary).AppendLine();
    // The pass/fail decision is the test command's exit code; the counts are read from output the agent's code wrote (ADR-0018).
    text.AppendLine(CultureInfo.InvariantCulture, $"- Tests: {(result.TestsFailed == 0 ? "passed" : "failed")} on a clean checkout of {result.BaseCommit} (the test output reports {result.TestsPassed} passed, {result.TestsFailed} failed)");
    text.AppendLine(CultureInfo.InvariantCulture, $"- Hidden scenarios: {result.ScenariosPassed ?? 0} of {result.ScenariosTotal ?? 0} passed");
    if (result.ScenariosReproducing is { } reproducing)
    {
      text.AppendLine(CultureInfo.InvariantCulture, $"- Fail-to-pass: {reproducing} hidden scenarios failed on {result.BaseCommit} and pass with the patch");
    }

    if (result.ScenariosKept is { } kept)
    {
      // The counts come from the test output the agent's code wrote, as above; the exit codes decided (ADR-0018).
      text.AppendLine(result.BaseTestsPassed is { } passed
        ? $"- Pass-to-pass: {kept} hidden scenarios and {passed} tests passed on {result.BaseCommit} and pass with the patch"
        : $"- Pass-to-pass: {kept} hidden scenarios passed on {result.BaseCommit} and pass with the patch; the patch changes no test file");
    }

    if (MutationLine(result) is { } mutationLine)
    {
      text.AppendLine(CultureInfo.InvariantCulture, $"- Mutation testing: {mutationLine}");
    }

    if (result.MutationFlag is { } flag)
    {
      text.AppendLine(CultureInfo.InvariantCulture, $"- Mutation flag: {flag}");
    }

    if (acceptance is { Files.Count: > 0 })
    {
      text.AppendLine(CultureInfo.InvariantCulture, $"- Acceptance scenarios: {AcceptanceSuites.Describe(acceptance)}");
    }

    text.AppendLine(CultureInfo.InvariantCulture, $"- Model: {result.Model ?? RuntimeDefaultModel}");
    text.AppendLine(CultureInfo.InvariantCulture, $"- Tokens: {result.TokenUsage.Sum(t => t.Tokens)}");
    text.AppendLine(CultureInfo.InvariantCulture, $"- Factory configuration: {run.FactoryConfigCommit}");
    foreach (var finding in result.GuardFindings)
    {
      text.AppendLine(CultureInfo.InvariantCulture, $"- Patch guard: {finding}");
    }

    if (result.UnplannedFiles.Count > 0)
    {
      text.AppendLine(CultureInfo.InvariantCulture, $"- Files outside the plan: {result.UnplannedFiles.Count} ({string.Join(", ", result.UnplannedFiles.Select(f => $"`{f}`"))})");
    }

    if (result.ChangeNotes.Count > 0)
    {
      // The agent's own reasons (REQ-4gb8 AC4): untrusted text, kept to the files the patch changes.
      text.AppendLine().AppendLine("### Changes");
      foreach (var note in result.ChangeNotes)
      {
        text.AppendLine(CultureInfo.InvariantCulture, $"- `{note.Path}`: {note.Why.ReplaceLineEndings(" ")}");
      }
    }

    if (result.CriticRounds.Count > 0)
    {
      text.AppendLine().AppendLine("### Critic rounds");
      text.Append(CriticRoundsMarkdown(result));
    }

    text.AppendLine().AppendLine("### Steps");
    foreach (var step in result.StepsTaken)
    {
      text.AppendLine(CultureInfo.InvariantCulture, $"- {step}");
    }

    text.AppendLine().AppendLine("### Open questions");
    text.AppendLine(result.OpenQuestions.Count == 0 ? "- None" : string.Join(Environment.NewLine, result.OpenQuestions.Select(q => $"- {q}")));
    foreach (var failure in result.ScenarioFailures)
    {
      text.AppendLine(CultureInfo.InvariantCulture, $"- Hidden scenario failed: {failure}");
    }

    return text.ToString();
  }

  /// <summary>
  /// The critic rounds and what they left to a person (REQ-mj26 AC9), one bullet each. The findings are the critics'
  /// text and the notes the agent's: untrusted, kept on one line.
  /// </summary>
  public static string CriticRoundsMarkdown(RunResult result)
  {
    var text = new StringBuilder();
    foreach (var round in result.CriticRounds)
    {
      // A round that changed nothing or was discarded was not reviewed again: it has no findings of its own.
      var findings = CriticRules.WasReviewed(round) ? $"; the critics kept {round.Kept} finding{(round.Kept == 1 ? "" : "s")}, {round.SentToFix} sent to fix" : "";
      text.AppendLine(CultureInfo.InvariantCulture, $"- Round {round.Round}: {round.Outcome}{findings}");
      foreach (var note in round.AgentNotes.Split('\n', StringSplitOptions.RemoveEmptyEntries))
      {
        text.AppendLine(CultureInfo.InvariantCulture, $"  - The agent: {note}");
      }
    }

    foreach (var escalation in result.Escalations)
    {
      text.AppendLine(escalation.FilePath.Length == 0
        ? $"- Needs a person: {escalation.Why}"
        : string.Create(CultureInfo.InvariantCulture, $"- Needs a person: `{escalation.FilePath}` line {escalation.Line} ({escalation.Category}): {escalation.Finding.ReplaceLineEndings(" ")} ({escalation.Why})"));
    }

    return text.ToString();
  }

  /// <summary>
  /// The failed hidden scenarios as the run report lists them (REQ-qj87 AC22, AC23): after the patch, a seam that is
  /// still missing is the patch's to provide; when the patch changed the step folder verification puts back, that
  /// failure also names those files, as they may hold the missing code.
  /// </summary>
  internal static List<string> ScenarioFailures(IReadOnlyList<ScenarioOutcome> scenarios, string patch, IReadOnlyCollection<string> restoredFolders)
  {
    var putBack = restoredFolders.Count == 0 || !scenarios.Any(s => s.NeedsSeam)
      ? []
      : UnifiedDiff.Parse(patch).Select(f => f.Path).Where(p => restoredFolders.Any(f => p.StartsWith(f, StringComparison.Ordinal))).Distinct(StringComparer.Ordinal).ToList();
    var note = putBack.Count == 0
      ? ""
      : $" (the patch changed {string.Join(", ", putBack)}, which verification puts back to the base commit)";
    return scenarios.Where(s => !s.Passed).Select(s => $"{s.Feature}: {s.Scenario}: {s.AfterPatch}{(s.NeedsSeam ? note : "")}").ToList();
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
    // Once the run's end is stored, a shutdown no longer stops its audit entry and its evidence bundle (REQ-j3p3 AC1):
    // a cancellation here would reach RunSafelyAsync, and a half-written bundle could not be written again.
    var category = result.FailureCategory is { } c ? $", {FailureCategories.Name(c)}" : "";
    await audit.RecordAsync(Actor, "run.finish", $"run {runId}", $"{status.ToString().ToLowerInvariant()}{category}", CancellationToken.None);
    // After the run's end and its outbound writes are recorded, so the bundle holds them (REQ-j3p3 AC1, ADR-gs3c).
    await evidence.WriteAsync(runId, CancellationToken.None);
  }

  /// <summary>
  /// Ends a run the factory could not finish (shutdown, a failure of its own), unless its end is already stored: a run
  /// that succeeded or was rejected keeps its result and its pull request (REQ-004 business rule, REQ-j3p3 AC1).
  /// </summary>
  private async Task FinishIfRunningAsync(int runId, RunStatus status, RunResult result)
  {
    await using (var db = await contexts.CreateDbContextAsync(CancellationToken.None))
    {
      var current = await db.Runs.AsNoTracking().Where(r => r.Id == runId).Select(r => (RunStatus?)r.Status).SingleOrDefaultAsync(CancellationToken.None);
      if (current is not (RunStatus.Running or RunStatus.Planned))
      {
        log.LogWarning("Run {RunId} had already ended as {Status}; its end is kept", runId, current);
        return;
      }
    }

    await FinishAsync(runId, status, result, CancellationToken.None);
  }

  private async Task UpdateAsync(int runId, Action<Run> change, CancellationToken ct)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    change(await db.Runs.SingleAsync(r => r.Id == runId, ct));
    await db.SaveChangesAsync(ct);
  }

  /// <summary>Removes a run's folder and the files the executor and verifier keep beside it.</summary>
  internal static void DeleteQuietly(string folder)
  {
    foreach (var sibling in new[] { folder + ".gitconfig", folder + ".patch" })
    {
      try
      {
        File.Delete(sibling);
      }
      catch (Exception e) when (e is IOException or UnauthorizedAccessException)
      {
      }
    }

    try
    {
      if (Directory.Exists(folder))
      {
        foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        {
          File.SetAttributes(file, FileAttributes.Normal); // git marks pack files read-only on Windows
        }

        Directory.Delete(folder, recursive: true);
      }
    }
    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
    {
    }
  }

  /// <summary>The folder of a run's workspace and verification, or of one of its critic rounds (REQ-mj26).</summary>
  private static string FolderName(int runId, int? criticRound = null) => BundleStore.NameOf(runId, criticRound);

  private string Fresh(string kind, string name)
  {
    var path = Path.Combine(DataDirectory, kind, name);
    if (Directory.Exists(path))
    {
      Directory.Delete(path, recursive: true);
    }

    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    return path;
  }
}

/// <summary>Ticks the <see cref="NightRunner"/> every 30 seconds (REQ-004 business rule).</summary>
public sealed class NightScheduler(NightRunner runner, RunDataRetention retention, IOptions<FactoryOptions> options, TimeProvider time, ILogger<NightScheduler> log) : BackgroundService
{
  public static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

  /// <summary>How often the files of old runs are removed (REQ-h8t7 AC2); also once at start.</summary>
  public static readonly TimeSpan RetentionInterval = TimeSpan.FromHours(1);

  private DateTimeOffset? _swept;

  // Old runs' files go at start and then every hour, also with the scheduler off (REQ-h8t7 AC2).
  private async Task SweepWhenDueAsync(CancellationToken ct)
  {
    var now = time.GetUtcNow();
    if (_swept is { } last && now - last < RetentionInterval)
    {
      return;
    }

    _swept = now;
    try
    {
      await retention.SweepAsync(ct);
    }
    catch (Exception e) when (e is not OperationCanceledException)
    {
      log.LogError(e, "Removing the files of old runs failed");
    }
  }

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

    await SweepWhenDueAsync(stoppingToken);
    if (!options.Value.SchedulerEnabled)
    {
      return;
    }

    using var timer = new PeriodicTimer(Interval, time);
    while (await timer.WaitForNextTickAsync(stoppingToken))
    {
      await SweepWhenDueAsync(stoppingToken);
      try
      {
        // Not waiting for the runs: the next tick fills a slot as soon as one is free.
        await runner.TickAsync(waitForRuns: false, stoppingToken);
      }
      catch (Exception e) when (e is not OperationCanceledException)
      {
        log.LogError(e, "The scheduler tick failed");
      }
    }
  }

  /// <summary>Lets the runs that are going record that the factory stopped them before the host goes (REQ-004 business rule).</summary>
  public override async Task StopAsync(CancellationToken cancellationToken)
  {
    await base.StopAsync(cancellationToken);
    try
    {
      await runner.WhenIdleAsync().WaitAsync(cancellationToken);
    }
    catch (Exception e) when (e is not OperationCanceledException)
    {
      log.LogError(e, "A run failed while the factory stopped");
    }
  }
}
