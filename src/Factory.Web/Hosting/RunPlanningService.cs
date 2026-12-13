using System.Globalization;
using Factory.Core;
using Factory.Core.Audit;
using Factory.Core.Configuration;
using Factory.Core.Domain;
using Factory.Core.Execution;
using Factory.Core.Ports;
using Factory.Core.Runs;
using Factory.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Factory.Web.Hosting;

/// <summary>Starts runs for approved plans (REQ-003, REQ-034) and reports a night's budget.</summary>
public sealed class RunPlanningService(
  IDbContextFactory<FactoryDbContext> contexts,
  FactoryConfigSource config,
  ISourceControl sourceControl,
  IOptions<FactoryOptions> options,
  IEnumerable<IExecutor> executors,
  IAuditLog audit,
  TimeProvider time)
{
  /// <summary>The night "tonight" means right now.</summary>
  public async Task<DateOnly> TonightAsync(CancellationToken ct = default) =>
    NightClock.NightOf(time.GetLocalNow(), (await config.LoadAsync(ct)).RequireValid().Budgets.Night);

  // One plan at a time: the count of a night's runs and their insert must not interleave, or two
  // people planning at once could pass maxRunsPerNight together (REQ-003 AC6).
  private readonly SemaphoreSlim _planning = new(1, 1);

  public async Task<PlanOutcome> PlanAsync(PlanRequest request, CancellationToken ct = default)
  {
    await _planning.WaitAsync(ct);
    try
    {
      return await PlanOnceAsync(request, ct);
    }
    finally
    {
      _planning.Release();
    }
  }

  private async Task<PlanOutcome> PlanOnceAsync(PlanRequest request, CancellationToken ct)
  {
    var factory = (await config.LoadAsync(ct)).RequireValid();
    await using var db = await contexts.CreateDbContextAsync(ct);
    var approved = await ApprovedPlansAsync(db, ct);
    var planned = await db.Runs.CountAsync(r => r.Night == request.Night, ct);
    var outcome = RunPlanner.Plan(request, approved, factory, executors.Select(e => e.Name).ToList(), planned);
    if (!outcome.Accepted)
    {
      return outcome;
    }

    // Runs of the same tickets, run type and night not in a group yet: a new version joins them (REQ-003 business rule).
    var earlier = await db.Runs.Where(r => r.Night == request.Night && r.RunType == request.RunType && r.ExperimentGroup == null && request.TicketKeys.Contains(r.TicketKey)).ToListAsync(ct);
    db.Runs.AddRange(outcome.Runs);
    await db.SaveChangesAsync(ct);
    RunPlanner.GroupExperiments(outcome.Runs, earlier);
    await db.SaveChangesAsync(ct);
    foreach (var run in outcome.Runs)
    {
      await audit.RecordAsync(request.PlannedBy, "run.plan", $"run {run.Id}", $"{run.TicketKey} {run.RunType} {run.PromptVersion} on {run.Executor}, plan {run.PlanId?.ToString(CultureInfo.InvariantCulture) ?? "none"}, night of {run.Night:yyyy-MM-dd}", ct);
    }

    return outcome;
  }

  /// <summary>
  /// The approved plan of each ticket (REQ-034 AC8): the one written from the ticket's latest
  /// approved refinement. A plan of an older refinement no longer counts.
  /// </summary>
  public static async Task<IReadOnlyDictionary<string, ApprovedPlan>> ApprovedPlansAsync(FactoryDbContext db, CancellationToken ct)
  {
    var latestApproved = (await db.Refinements.AsNoTracking().Where(r => r.State == RefinementState.Approved).Select(r => new { r.TicketKey, r.Id }).ToListAsync(ct))
      .GroupBy(r => r.TicketKey)
      .ToDictionary(g => g.Key, g => g.Max(r => r.Id));
    var plans = await db.Plans.AsNoTracking().Where(p => p.State == PlanState.Approved).Select(p => new { p.TicketKey, p.RefinementId, p.Id }).ToListAsync(ct);
    return plans
      .Where(p => latestApproved.TryGetValue(p.TicketKey, out var refinement) && refinement == p.RefinementId)
      .GroupBy(p => p.TicketKey)
      .ToDictionary(g => g.Key, g => new ApprovedPlan(g.First().RefinementId, g.Max(p => p.Id)));
  }

  /// <summary>
  /// Starts the one run of an approved plan (REQ-003 AC1, ADR-0051): the plan's run type (or the one its
  /// ticket's issue type picks), that run type's default prompt version, the first configured executor.
  /// Refusals (the night's limit, no executor) leave the plan approved; the person starts it again later.
  /// </summary>
  public async Task<PlanOutcome> StartPlanAsync(ImplementationPlan plan, string user, CancellationToken ct = default)
  {
    var factory = (await config.LoadAsync(ct)).RequireValid();
    string? runTypeName = plan.RunType;
    if (string.IsNullOrEmpty(runTypeName))
    {
      await using var db = await contexts.CreateDbContextAsync(ct);
      var issueType = await db.Tickets.AsNoTracking().Where(t => t.Key == plan.TicketKey).Select(t => t.IssueType).FirstOrDefaultAsync(ct);
      runTypeName = RunTypeChooser.For(issueType, factory);
    }

    if (runTypeName is null || !factory.RunTypes.TryGetValue(runTypeName, out var runType))
    {
      return new PlanOutcome([], [$"No run type in run-types.yaml starts from a plan (looked for '{runTypeName}')"]);
    }

    var executor = executors.Select(e => e.Name).FirstOrDefault();
    if (executor is null)
    {
      return new PlanOutcome([], ["No executor is configured"]);
    }

    return await PlanAsync(new PlanRequest([plan.TicketKey], runType.Name, [runType.DefaultPromptVersion], executor, await TonightAsync(ct), user, time.GetUtcNow()), ct);
  }

  /// <summary>
  /// Marks the report of a failed, rejected, cancelled or blocked run as read, so it no longer waits on the
  /// overview (REQ-016 AC7). Marking a read report again changes nothing.
  /// </summary>
  /// <exception cref="KeyNotFoundException">No run has <paramref name="runId"/>.</exception>
  /// <exception cref="InvalidOperationException">The run has no report that needs reading.</exception>
  public async Task MarkReportReadAsync(int runId, string user, CancellationToken ct = default)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    var run = await db.Runs.Include(r => r.Result).SingleOrDefaultAsync(r => r.Id == runId, ct)
      ?? throw new KeyNotFoundException($"Run {runId} does not exist");
    if (run.ReportReadAt is not null)
    {
      return;
    }

    if (!Attention.ReportUnread(run))
    {
      throw new InvalidOperationException($"Run {runId} is {run.Status}: its report does not wait for a person");
    }

    run.ReportReadAt = time.GetUtcNow();
    run.ReportReadBy = user;
    await db.SaveChangesAsync(ct);
    await audit.RecordAsync(user, "run.read", $"run {run.Id}", $"marked the report of {run.TicketKey} as read", ct);
  }

  /// <summary>
  /// Runs a failed or cancelled run again (REQ-003 AC11): a new run of the same ticket, run type, prompt version and
  /// executor, started like any other (the approved plan as it is now, the night's limit, a new bundle).
  /// Refused when the run did not fail and was not cancelled, or while a run of its ticket and run type is planned or running.
  /// </summary>
  /// <exception cref="KeyNotFoundException">No run has <paramref name="runId"/>.</exception>
  public async Task<PlanOutcome> RunAgainAsync(int runId, string user, CancellationToken ct = default)
  {
    var night = await TonightAsync(ct);
    var now = time.GetUtcNow();

    // Under the planning lock: two presses at once must not both pass the check for a waiting run.
    await _planning.WaitAsync(ct);
    try
    {
      return await RunAgainOnceAsync(runId, user, night, now, ct);
    }
    finally
    {
      _planning.Release();
    }
  }

  private async Task<PlanOutcome> RunAgainOnceAsync(int runId, string user, DateOnly night, DateTimeOffset now, CancellationToken ct)
  {
    Run earlier;
    await using (var db = await contexts.CreateDbContextAsync(ct))
    {
      earlier = await db.Runs.AsNoTracking().SingleOrDefaultAsync(r => r.Id == runId, ct)
        ?? throw new KeyNotFoundException($"Run {runId} does not exist");
      if (earlier.Status is not (RunStatus.Failed or RunStatus.Cancelled))
      {
        return new PlanOutcome([], [$"Run {runId} did not fail and was not cancelled: it is {earlier.Status}"]);
      }

      var waiting = await db.Runs.AsNoTracking()
        .Where(r => r.TicketKey == earlier.TicketKey && r.RunType == earlier.RunType && (r.Status == RunStatus.Planned || r.Status == RunStatus.Running))
        .Select(r => (int?)r.Id)
        .FirstOrDefaultAsync(ct);
      if (waiting is not null)
      {
        return new PlanOutcome([], [$"Run {waiting} of {earlier.TicketKey} ({earlier.RunType}) is still planned or running"]);
      }
    }

    var outcome = await PlanOnceAsync(new PlanRequest([earlier.TicketKey], earlier.RunType, [earlier.PromptVersion], earlier.Executor, night, user, now), ct);
    foreach (var run in outcome.Runs)
    {
      await audit.RecordAsync(user, "run.again", $"run {run.Id}", $"runs {earlier.Status.ToString().ToLowerInvariant()} run {earlier.Id} again", ct);
    }

    return outcome;
  }

  /// <summary>
  /// Starts a review fix run for a pull request on the review board (REQ-nj7d AC2): the review fix run type's
  /// default prompt version on the first configured executor, the refinement and plan of the run that opened the
  /// pull request. It takes the findings left to fix. Refused as <see cref="BoardEntry.FixRefusal"/> says, and
  /// when the night's limit is reached.
  /// </summary>
  public async Task<PlanOutcome> StartReviewFixAsync(BoardEntry entry, string user, CancellationToken ct = default)
  {
    var night = await TonightAsync(ct);
    // Under the planning lock: two presses at once must not both start a fix, nor pass the night's limit together.
    await _planning.WaitAsync(ct);
    try
    {
      return await StartReviewFixOnceAsync(entry, user, night, ct);
    }
    finally
    {
      _planning.Release();
    }
  }

  private async Task<PlanOutcome> StartReviewFixOnceAsync(BoardEntry entry, string user, DateOnly night, CancellationToken ct)
  {
    var factory = (await config.LoadAsync(ct)).RequireValid();
    if (entry.FixRefusal is { } refusal)
    {
      return new PlanOutcome([], [refusal]);
    }

    var opener = entry.Run!;
    var runType = factory.RunType(factory.ReviewFixRunType!);
    var executor = executors.Select(e => e.Name).FirstOrDefault();
    if (executor is null)
    {
      return new PlanOutcome([], ["No executor is configured"]);
    }

    await using var db = await contexts.CreateDbContextAsync(ct);
    // Checked again here: the board was read before the lock.
    if (await db.Runs.AsNoTracking().Where(r => r.FixOfRunId == opener.Id && (r.Status == RunStatus.Planned || r.Status == RunStatus.Running)).Select(r => (int?)r.Id).FirstOrDefaultAsync(ct) is { } waiting)
    {
      return new PlanOutcome([], [$"Review fix run {waiting} of pull request #{entry.PullRequest.Id} is still planned or running"]);
    }

    var planned = await db.Runs.CountAsync(r => r.Night == night, ct);
    var max = factory.Budgets.Night.MaxRunsPerNight;
    if (planned + 1 > max)
    {
      return new PlanOutcome([], [$"The night of {night:yyyy-MM-dd} would have {planned + 1} runs; the limit is {max}"]);
    }

    // The head the reviewer judged: the fix must land on it (REQ-nj7d AC5).
    var repo = new RepositoryRef(options.Value.Repository.Owner, options.Value.Repository.Name);
    if ((await sourceControl.ListBranchesAsync(repo, ct)).FirstOrDefault(b => b.Name == entry.PullRequest.FromBranch) is not { } head)
    {
      return new PlanOutcome([], [$"Branch {entry.PullRequest.FromBranch} of pull request #{entry.PullRequest.Id} does not exist"]);
    }

    var run = new Run
    {
      TicketKey = opener.TicketKey,
      RefinementId = opener.RefinementId,
      PlanId = opener.PlanId,
      RunType = runType.Name,
      PromptVersion = runType.DefaultPromptVersion,
      Executor = executor,
      Status = RunStatus.Planned,
      Night = night,
      FixOfRunId = opener.Id,
      FixHeadCommit = head.LatestCommit,
      FactoryConfigCommit = factory.Version,
      PlannedBy = user,
      CreatedAt = time.GetUtcNow(),
    };
    db.Runs.Add(run);
    await db.SaveChangesAsync(ct);

    var ids = entry.LeftToFix.Select(f => f.Id).ToList();
    var findings = await db.ReviewFindings.Where(f => ids.Contains(f.Id)).ToListAsync(ct);
    foreach (var finding in findings)
    {
      finding.FixRunId = run.Id;
    }

    await db.SaveChangesAsync(ct);
    await audit.RecordAsync(user, "review.fix", $"#{entry.PullRequest.Id}", $"run {run.Id} takes {findings.Count} findings: {string.Join("; ", findings.Select(f => $"{f.FilePath}:{f.Line}"))}", ct);
    await audit.RecordAsync(user, "run.plan", $"run {run.Id}", $"{run.TicketKey} {run.RunType} {run.PromptVersion} on {run.Executor}, fixes pull request #{entry.PullRequest.Id} of run {opener.Id}, night of {run.Night:yyyy-MM-dd}", ct);
    return new PlanOutcome([run], []);
  }

  /// <summary>
  /// Starts a report run (REQ-024, REQ-025, REQ-028, REQ-029) with one button: the run type's default prompt
  /// version on the first configured executor. Refused for a run type that needs a plan.
  /// </summary>
  public async Task<PlanOutcome> StartReportAsync(string runTypeName, string ticketKey, string user, CancellationToken ct = default)
  {
    var factory = (await config.LoadAsync(ct)).RequireValid();
    if (!factory.RunTypes.TryGetValue(runTypeName, out var runType))
    {
      return new PlanOutcome([], [$"Run type {runTypeName} is not in run-types.yaml"]);
    }

    if (runType.Autonomy != Autonomy.Report)
    {
      return new PlanOutcome([], [$"{runTypeName} starts when its plan is approved, not with a button"]);
    }

    await using (var db = await contexts.CreateDbContextAsync(ct))
    {
      if (!await db.Tickets.AnyAsync(t => t.Key == ticketKey, ct))
      {
        return new PlanOutcome([], [$"Ticket {ticketKey} is not synced from Jira"]);
      }
    }

    var executor = executors.Select(e => e.Name).FirstOrDefault();
    if (executor is null)
    {
      return new PlanOutcome([], ["No executor is configured"]);
    }

    return await PlanAsync(new PlanRequest([ticketKey], runType.Name, [runType.DefaultPromptVersion], executor, await TonightAsync(ct), user, time.GetUtcNow()), ct);
  }

  public async Task<NightBudget> BudgetAsync(DateOnly night, CancellationToken ct = default)
  {
    var factory = (await config.LoadAsync(ct)).RequireValid();
    await using var db = await contexts.CreateDbContextAsync(ct);
    return RunPlanner.Budget(night, await db.Runs.AsNoTracking().Where(r => r.Night == night).ToListAsync(ct), factory);
  }
}
