using Factory.Core;
using Factory.Core.Audit;
using Factory.Core.Configuration;
using Factory.Core.Domain;
using Factory.Core.Execution;
using Factory.Core.Outbound;
using Factory.Core.Planning;
using Factory.Core.Refinement;
using Factory.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Factory.Web.Hosting;

/// <summary>A plan action was refused; the message says why and what to do.</summary>
public sealed class PlanRefusedException(string message) : Exception(message);

/// <summary>The changes a person makes to a draft plan (REQ-034 AC5).</summary>
public sealed record PlanEdit(
  IReadOnlyList<PlanTask> Tasks,
  string Risks,
  string Rollback,
  string OutOfScope,
  IReadOnlyList<string> OpenQuestions);

/// <summary>A ticket's latest approved refinement and its plan, if one was written.</summary>
public sealed record PlanView(Refinement Refinement, ImplementationPlan? Plan)
{
  /// <summary>The names of the spec's rules; rule 1 is the first.</summary>
  public IReadOnlyList<string> Rules => Refinement.Answers.Rules.Select(r => r.Name).ToList();

  /// <summary>The EARS sentence of each rule (REQ-038), empty in older refinements; rule 1 is the first.</summary>
  public IReadOnlyList<string> Requirements => Refinement.Answers.Rules.Select(r => r.Requirement).ToList();
}

/// <summary>
/// Station 2 (REQ-034, ADR-0040): writes a plan from an approved refinement with two agent
/// sessions (research, then plan), saves a person's edits, splits a task, and approves a plan
/// once the five checks pass, writing its sub-issues to the tracker first (AC16, ADR-d6mj). The agent never gets the refinement itself, so no hidden scenario.
/// Approving, writing and withdrawing check the state they depend on in the transaction that saves them (ADR-p72h).
/// </summary>
/// <param name="sourceRepository">The local source repository, so a person's absolute path inside it becomes a repository path (REQ-034 AC4.2).</param>
public sealed class PlanningService(
  IDbContextFactory<FactoryDbContext> contexts,
  IPlanningAgent agent,
  IAuditLog audit,
  FactoryConfigSource config,
  PlanWritings writings,
  OutboundWriter outbound,
  TimeProvider time,
  IOptions<FactoryOptions> options,
  string? sourceRepository = null)
{
  // One change at a time: a double click on "Write plan" or "Approve" waits, then finds it done.
  private readonly SemaphoreSlim _writing = new(1, 1);

  /// <summary>The ticket's latest approved refinement and the plan written from it, or <c>null</c> without an approved refinement.</summary>
  public async Task<PlanView?> FindAsync(string ticketKey, CancellationToken ct = default)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    var refinement = await LatestApprovedAsync(db, ticketKey, ct);
    return refinement is null ? null : new PlanView(refinement, await PlanOfAsync(db, refinement, ct));
  }

  /// <summary>The names of the rules of the refinement a plan was written from; rule 1 is the first.</summary>
  public async Task<IReadOnlyList<string>> RulesOfAsync(ImplementationPlan plan, CancellationToken ct = default)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    var refinement = await db.Refinements.AsNoTracking().SingleAsync(r => r.Id == plan.RefinementId, ct);
    return refinement.Answers.Rules.Select(r => r.Name).ToList();
  }

  /// <summary>Every ticket with an approved refinement and the plan written from it, in ticket order.</summary>
  public async Task<IReadOnlyList<PlanView>> ListAsync(CancellationToken ct = default)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    var approved = (await db.Refinements.AsNoTracking().Where(r => r.State == RefinementState.Approved).ToListAsync(ct))
      .GroupBy(r => r.TicketKey)
      .Select(g => g.MaxBy(r => r.Id)!)
      .ToList();
    var ids = approved.Select(r => r.Id).ToList();
    var plans = (await db.Plans.AsNoTracking().Where(p => ids.Contains(p.RefinementId)).ToListAsync(ct))
      .GroupBy(p => p.RefinementId)
      .ToDictionary(g => g.Key, g => g.MaxBy(p => p.Id)!);
    return approved
      .OrderBy(r => r.ApprovedAt)
      .ThenBy(r => r.Id)
      .Select(r => new PlanView(r, plans.GetValueOrDefault(r.Id)))
      .ToList();
  }

  /// <summary>
  /// Writes the plan: research, then plan, each a fresh agent session (REQ-034 AC1). Returns the
  /// draft already written unless <paramref name="again"/>, which replaces it (AC8). Each step is
  /// reported to <see cref="PlanWritings"/>, which can cancel the write (AC12); a cancelled write
  /// changes nothing and is refused.
  /// </summary>
  public async Task<ImplementationPlan> WriteAsync(string ticketKey, string user, bool again = false, CancellationToken ct = default)
  {
    using var writing = writings.Begin(ticketKey, user, again, ct);
    try
    {
      return await WriteStepsAsync(ticketKey, user, again, writing);
    }
    catch (OperationCanceledException) when (!ct.IsCancellationRequested)
    {
      await audit.RecordAsync(user, "plan.cancel", ticketKey, again ? "rewrite cancelled; the draft is unchanged" : "write cancelled; no plan written", CancellationToken.None);
      throw new PlanRefusedException(again ? "Writing the plan again was cancelled; the draft is unchanged." : "Writing the plan was cancelled; no plan was written.");
    }
    catch (PlanRefusedException e)
    {
      writing.Fail(e.Message);
      throw;
    }
    catch (Exception e) when (e is not OperationCanceledException)
    {
      writing.Fail("The planning agent stopped with an error; the backend log has the details. Write the plan again to retry.");
      throw;
    }
  }

  private async Task<ImplementationPlan> WriteStepsAsync(string ticketKey, string user, bool again, PlanWritings.Writing writing)
  {
    var ct = writing.Token;
    await _writing.WaitAsync(ct);
    try
    {
      await using var db = await contexts.CreateDbContextAsync(ct);
      var refinement = await LatestApprovedAsync(db, ticketKey, ct)
        ?? throw new PlanRefusedException($"{ticketKey} has no approved refinement; approve its spec first.");
      var plan = await db.Plans.Where(p => p.RefinementId == refinement.Id).OrderByDescending(p => p.Id).FirstOrDefaultAsync(ct);
      if (plan?.State == PlanState.Approved)
      {
        throw new PlanRefusedException("The plan is approved; refine the ticket again for a new plan.");
      }

      if (plan is not null && !again)
      {
        return plan;
      }

      if (plan?.ApprovalUnfinished == true)
      {
        throw new PlanRefusedException(ApprovalWrote);
      }

      var ticket = await RequireTicketAsync(db, ticketKey, ct);
      writing.Step(PlanWritingStep.Research);
      // REQ-034 AC7: a rewrite plans with the answers a person gave on the draft, and keeps them.
      var decisions = plan?.Decisions ?? [];
      var research = await agent.ResearchAsync(await PromptAsync(ticket, refinement, "research.md", ct, decisions), ct);
      writing.Step(PlanWritingStep.Plan);
      var proposal = await agent.PlanAsync(await PromptAsync(ticket, refinement, "plan.md", ct, decisions), research, ct);
      ct.ThrowIfCancellationRequested();
      if (plan is null)
      {
        plan = new ImplementationPlan { TicketKey = ticketKey, RefinementId = refinement.Id, State = PlanState.Drafted };
        db.Plans.Add(plan);
      }

      // The ticket's issue type picks the run type (ADR-0051); a person's choice on the draft stays.
      if (string.IsNullOrEmpty(plan.RunType))
      {
        plan.RunType = RunTypeChooser.For(ticket.IssueType, (await config.LoadAsync(ct)).RequireValid()) ?? "";
      }

      plan.Research = research;
      plan.Tasks = proposal.Tasks.Select(Tidy).ToList();
      plan.Risks = proposal.Risks.Trim();
      plan.Rollback = proposal.Rollback.Trim();
      plan.OutOfScope = proposal.OutOfScope.Trim();
      plan.OpenQuestions = Questions(proposal.OpenQuestions)
        .Where(q => !decisions.Any(d => string.Equals(d.Question.Trim(), q, StringComparison.OrdinalIgnoreCase)))
        .ToList();
      plan.CreatedBy = user;
      plan.CreatedAt = time.GetUtcNow();
      // Saved and audited to the end: a cancel after the agent answered no longer stops it.
      // ADR-p72h: the spec may have been withdrawn while the agent worked; checked under the write lock.
      await using var transaction = await db.Database.BeginTransactionAsync(CancellationToken.None);
      if (!await IsApprovedAsync(db, refinement.Id, CancellationToken.None))
      {
        throw new PlanRefusedException("The spec's approval was withdrawn while the plan was written; no plan was saved.");
      }

      await db.SaveChangesAsync(CancellationToken.None);
      await transaction.CommitAsync(CancellationToken.None);
      await audit.RecordAsync(user, again ? "plan.rewrite" : "plan.write", ticketKey, $"plan {plan.Id} of refinement {refinement.Id}, {plan.Tasks.Count} tasks", CancellationToken.None);
      return plan;
    }
    finally
    {
      _writing.Release();
    }
  }

  /// <summary>Saves a person's edits to a draft (REQ-034 AC5).</summary>
  public async Task<ImplementationPlan> UpdateAsync(int id, PlanEdit edit, string user, CancellationToken ct = default)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    var plan = await RequireEditableAsync(db, id, ct);
    plan.Tasks = edit.Tasks.Select(Tidy).ToList();
    plan.Risks = edit.Risks.Trim();
    plan.Rollback = edit.Rollback.Trim();
    plan.OutOfScope = edit.OutOfScope.Trim();
    plan.OpenQuestions = Questions(edit.OpenQuestions);
    await db.SaveChangesAsync(ct);
    await audit.RecordAsync(user, "plan.edit", plan.TicketKey, $"plan {plan.Id}, {plan.Tasks.Count} tasks", ct);
    return plan;
  }

  /// <summary>
  /// Answers open question <paramref name="index"/> (0-based) of a draft (REQ-034 AC7). The refinement is approved and
  /// takes no more answers, so the question and its answer become a decision of the plan, which its runs work from.
  /// </summary>
  public async Task<ImplementationPlan> AnswerAsync(int id, int index, string answer, string user, CancellationToken ct = default)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    var plan = await RequireEditableAsync(db, id, ct);
    if (index < 0 || index >= plan.OpenQuestions.Count)
    {
      throw new KeyNotFoundException($"Plan {id} has no open question {index + 1}");
    }

    if (answer.Trim().Length == 0)
    {
      throw new PlanRefusedException("Write an answer to the question first.");
    }

    var question = plan.OpenQuestions[index];
    // New lists, so EF Core sees both columns change.
    plan.OpenQuestions = plan.OpenQuestions.Where((_, i) => i != index).ToList();
    plan.Decisions = [.. plan.Decisions, new PlanDecision { Question = question, Answer = answer.Trim(), AnsweredBy = user }];
    await db.SaveChangesAsync(ct);
    await audit.RecordAsync(user, "plan.answer", plan.TicketKey, $"plan {plan.Id}, open question {index + 1}", ct);
    return plan;
  }

  /// <summary>
  /// Asks the agent to split task <paramref name="index"/> (0-based) into smaller tasks (REQ-034 AC6).
  /// The parts replace it, in its place. Refused when they lose one of its rules.
  /// </summary>
  public async Task<ImplementationPlan> SplitAsync(int id, int index, string user, CancellationToken ct = default)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    var plan = await RequireEditableAsync(db, id, ct);
    if (index < 0 || index >= plan.Tasks.Count)
    {
      throw new KeyNotFoundException($"Plan {id} has no task {index + 1}");
    }

    var refinement = await db.Refinements.AsNoTracking().SingleAsync(r => r.Id == plan.RefinementId, ct);
    var ticket = await RequireTicketAsync(db, plan.TicketKey, ct);
    var task = plan.Tasks[index];
    var parts = (await agent.SplitAsync(await PromptAsync(ticket, refinement, "split.md", ct, plan.Decisions), task, ct))
      .Select(p => Tidy(new PlanTask
      {
        Title = p.Title,
        Files = p.Files,
        Rules = p.Rules,
        Check = p.Check.Trim().Length > 0 ? p.Check : task.Check,
        Size = p.Size,
      }))
      .ToList();
    var lost = task.Rules.Where(r => !parts.Any(p => p.Rules.Contains(r))).ToList();
    if (parts.Count == 0 || lost.Count > 0)
    {
      throw new PlanRefusedException(parts.Count == 0
        ? "The agent did not split the task; edit it by hand."
        : $"The agent's split loses rule {string.Join(", ", lost)}; edit the task by hand.");
    }

    plan.Tasks = [.. plan.Tasks.Take(index), .. parts, .. plan.Tasks.Skip(index + 1)];
    await db.SaveChangesAsync(ct);
    await audit.RecordAsync(user, "plan.split", plan.TicketKey, $"plan {plan.Id}, task {index + 1} into {parts.Count}", ct);
    return plan;
  }

  /// <summary>Changes the run type a draft starts when it is approved (REQ-034 AC11); only one that starts from a plan.</summary>
  public async Task<ImplementationPlan> SetRunTypeAsync(int id, string runType, string user, CancellationToken ct = default)
  {
    var factory = (await config.LoadAsync(ct)).RequireValid();
    if (!RunTypeChooser.Planned(factory).Any(t => t.Name == runType))
    {
      throw new PlanRefusedException($"{runType} is not a run type a plan can start; choose one of {string.Join(", ", RunTypeChooser.Planned(factory).Select(t => t.Name))}.");
    }

    await using var db = await contexts.CreateDbContextAsync(ct);
    var plan = await RequireEditableAsync(db, id, ct);
    plan.RunType = runType;
    await db.SaveChangesAsync(ct);
    await audit.RecordAsync(user, "plan.runtype", plan.TicketKey, $"plan {plan.Id}, run type {runType}", ct);
    return plan;
  }

  /// <summary>The run type the plan's ticket's issue type picks; for a plan written before plans had one.</summary>
  public async Task<string> ChosenRunTypeAsync(ImplementationPlan plan, FactoryConfig factory, CancellationToken ct = default)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    var issueType = await db.Tickets.AsNoTracking().Where(t => t.Key == plan.TicketKey).Select(t => t.IssueType).FirstOrDefaultAsync(ct);
    return RunTypeChooser.For(issueType, factory) ?? "";
  }

  /// <summary>An approved plan; a draft is refused, because only an approved plan starts a run (REQ-003 AC4).</summary>
  public async Task<ImplementationPlan> RequireApprovedAsync(int id, CancellationToken ct = default)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    var plan = await db.Plans.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct) ?? throw new KeyNotFoundException($"Plan {id} does not exist");
    return plan.State == PlanState.Approved ? plan : throw new PlanRefusedException("Approve the plan first; approving starts its run.");
  }

  /// <summary>The latest run started from a plan, or <c>null</c> before its first run.</summary>
  public async Task<Run?> LatestRunOfAsync(int planId, CancellationToken ct = default)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    return await db.Runs.AsNoTracking().Where(r => r.PlanId == planId).OrderByDescending(r => r.Id).FirstOrDefaultAsync(ct);
  }

  /// <summary>Approves the plan when all five checks pass (REQ-034 AC5); a person's decision.</summary>
  public async Task<ImplementationPlan> ApproveAsync(int id, string user, CancellationToken ct = default)
  {
    await _writing.WaitAsync(ct);
    try
    {
      await using var db = await contexts.CreateDbContextAsync(ct);
      var plan = await RequireDraftAsync(db, id, ct);
      var refinement = await db.Refinements.AsNoTracking().SingleAsync(r => r.Id == plan.RefinementId, ct);
      if (refinement.State != RefinementState.Approved)
      {
        throw new PlanRefusedException(SpecNotApproved);
      }

      var failing = PlanReview.Checks(plan, refinement.Answers.Rules.Select(r => r.Name).ToList()).Where(c => !c.Met).ToList();
      if (failing.Count > 0)
      {
        throw new PlanRefusedException("The plan review is not passed: " + string.Join("; ", failing.Select(c => $"{c.Number}. {c.Label}")) + ".");
      }

      await WriteSubIssuesAsync(db, plan, refinement, user, ct);
      // ADR-p72h: a spec withdrawal checks for an approved plan under the same write lock, so one of the two refuses.
      await using var transaction = await db.Database.BeginTransactionAsync(ct);
      if (!await IsApprovedAsync(db, refinement.Id, ct))
      {
        throw new PlanRefusedException(SpecNotApproved);
      }

      plan.State = PlanState.Approved;
      plan.ApprovedBy = user;
      plan.ApprovedAt = time.GetUtcNow();
      await db.SaveChangesAsync(ct);
      await transaction.CommitAsync(ct);
      var keys = plan.SubIssues.Where(s => !s.NoLongerInPlan).Select(s => s.Key).ToList();
      var old = plan.SubIssues.Where(s => s.NoLongerInPlan).Select(s => s.Key).ToList();
      await audit.RecordAsync(
        user,
        "plan.approve",
        plan.TicketKey,
        $"plan {plan.Id}, {plan.Tasks.Count} tasks"
          + (keys.Count > 0 ? $", sub-issues {string.Join(", ", keys)}" : "")
          + (old.Count > 0 ? $"; no longer in the plan, left in the tracker: {string.Join(", ", old)}" : ""),
        ct);
      return plan;
    }
    finally
    {
      _writing.Release();
    }
  }

  /// <summary>
  /// Withdraws a plan's approval, so it is a draft again (REQ-034 AC18, ADR-ky3x): e.g. to add and answer an open question
  /// noticed after approval. Refused while a run of the plan is running; a run of the plan that waits to start is cancelled
  /// and its report marked read. Sub-issues already written stay in the tracker and on the plan, so approving again writes
  /// none twice (ADR-v4w9). The checks and the cancelling are one transaction, so the night runner's start of the waiting
  /// run either comes first and refuses the withdrawal, or finds the run cancelled (ADR-p72h).
  /// </summary>
  public async Task<ImplementationPlan> UnapproveAsync(int id, string user, CancellationToken ct = default)
  {
    await _writing.WaitAsync(ct);
    try
    {
      await using var db = await contexts.CreateDbContextAsync(ct);
      // BEGIN IMMEDIATE: no other write commits between the checks below and this save (ADR-p72h).
      await using var transaction = await db.Database.BeginTransactionAsync(ct);
      var plan = await db.Plans.FirstOrDefaultAsync(p => p.Id == id, ct) ?? throw new KeyNotFoundException($"Plan {id} does not exist");
      if (plan.State != PlanState.Approved)
      {
        throw new PlanRefusedException("The plan is not approved; there is no approval to withdraw.");
      }

      var runs = await db.Runs.Include(r => r.Result).Where(r => r.PlanId == id && (r.Status == RunStatus.Planned || r.Status == RunStatus.Running)).ToListAsync(ct);
      if (runs.FirstOrDefault(r => r.Status == RunStatus.Running) is { } running)
      {
        throw new PlanRefusedException($"Run {running.Id} of the plan is running; withdraw the approval once it has ended.");
      }

      var now = time.GetUtcNow();
      foreach (var run in runs)
      {
        run.Status = RunStatus.Cancelled;
        run.FinishedAt = now;
        run.Result = new RunResult { Status = ExecutionStatus.Failed, Summary = $"Not started: {user} withdrew the approval of the plan." };
        // The person cancelled it themselves, so its report does not wait on the overview (REQ-016 AC7).
        run.ReportReadAt = now;
        run.ReportReadBy = user;
      }

      plan.State = PlanState.Drafted;
      plan.ApprovedBy = null;
      plan.ApprovedAt = null;
      await db.SaveChangesAsync(ct);
      await transaction.CommitAsync(ct);
      var cancelled = runs.Count > 0 ? $", cancelled run {string.Join(", ", runs.Select(r => r.Id))}" : "";
      await audit.RecordAsync(user, "plan.unapprove", plan.TicketKey, $"plan {plan.Id}{cancelled}", ct);
      return plan;
    }
    finally
    {
      _writing.Release();
    }
  }

  /// <summary>What approving the plan writes to the tracker, or why nothing (REQ-034 AC16); for the plan page.</summary>
  public async Task<SubIssuePlan> SubIssuesOfAsync(ImplementationPlan plan, CancellationToken ct = default)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    var refinement = await db.Refinements.AsNoTracking().SingleAsync(r => r.Id == plan.RefinementId, ct);
    var rules = (await config.LoadAsync(ct)).RequireValid().SubIssueRules;
    if (plan.SubIssues.Count == 0)
    {
      return PlanSubIssues.For(plan, refinement, rules);
    }

    // A draft whose approval wrote them all and was withdrawn: what approving again writes (ADR-v4w9).
    return plan.State == PlanState.Drafted && !plan.ApprovalUnfinished
      ? PlanSubIssues.Again(plan.SubIssues, PlanSubIssues.For(plan, refinement, rules))
      : new SubIssuePlan(plan.SubIssues, rules.From, null);
  }

  // REQ-034 AC16: the list is fixed on the plan before the first write; each key is saved as it is written,
  // so an approval that failed half-way is finished by approving again without writing twice. After a withdrawn
  // approval (AC18, ADR-v4w9) the list is matched again to the current tasks: new tasks get new sub-issues.
  private async Task WriteSubIssuesAsync(FactoryDbContext db, ImplementationPlan plan, Refinement refinement, string user, CancellationToken ct)
  {
    if (!plan.ApprovalUnfinished)
    {
      var rules = (await config.LoadAsync(ct)).RequireValid().SubIssueRules;
      var current = PlanSubIssues.For(plan, refinement, rules);
      plan.SubIssues = (plan.SubIssues.Count == 0 ? current : PlanSubIssues.Again(plan.SubIssues, current)).SubIssues.ToList();
      await db.SaveChangesAsync(ct);
    }

    foreach (var index in Enumerable.Range(0, plan.SubIssues.Count).Where(i => plan.SubIssues[i].Key is null))
    {
      var issue = plan.SubIssues[index];
      var created = await outbound.CreateJiraSubTaskAsync(user, plan.TicketKey, issue.Summary, issue.Description, ct);
      // A new list, so EF Core sees the JSON column change.
      plan.SubIssues = plan.SubIssues.Select((s, i) => i == index ? new PlanSubIssue { Summary = s.Summary, Description = s.Description, Key = created.Key, NoLongerInPlan = s.NoLongerInPlan } : s).ToList();
      await db.SaveChangesAsync(CancellationToken.None);
    }
  }

  private const string ApprovalWrote = "An approval already wrote to the tracker; approve again to finish it.";

  private const string SpecNotApproved = "The plan's spec is not approved; approve the spec again first.";

  private PlanTask Tidy(PlanTask task) => PlanReview.Tidy(task, sourceRepository);

  private static Task<bool> IsApprovedAsync(FactoryDbContext db, int refinementId, CancellationToken ct) =>
    db.Refinements.AnyAsync(r => r.Id == refinementId && r.State == RefinementState.Approved, ct);

  private async Task<PlanningPrompt> PromptAsync(Ticket ticket, Refinement refinement, string step, CancellationToken ct, IReadOnlyList<PlanDecision> decisions)
  {
    var path = Path.Combine(config.Directory, "planning", step);
    var instructions = File.Exists(path) ? await File.ReadAllTextAsync(path, ct) : "";
    var features = string.Join("\n", refinement.VisibleScenarios.Select(f => $"features/{f.FileName}:\n{f.Content}"));
    // REQ-qj87 AC24: the paths the patch guard will protect, as NightRunner computes them; none with hidden scenarios off (ADR-xj9m).
    var scenarios = options.Value.Scenarios;
    var acceptance = scenarios.Hidden ? AcceptanceSuites.GuardedPaths(refinement, scenarios, ticket.Key).ToList() : [];
    // REQ-034 AC17: the team's planning-tools.yaml, read again for every step like the prompts.
    var tools = (await config.LoadAsync(ct)).RequireValid().PlanningTools;
    return new PlanningPrompt(ticket, refinement.Spec, refinement.Answers.Rules.Select(r => r.Display).ToList(), instructions, features, acceptance, tools, decisions);
  }

  private static List<string> Questions(IEnumerable<string> questions) =>
    questions.Select(q => q.Trim()).Where(q => q.Length > 0).ToList();

  private static async Task<Refinement?> LatestApprovedAsync(FactoryDbContext db, string ticketKey, CancellationToken ct) =>
    await db.Refinements.AsNoTracking()
      .Where(r => r.TicketKey == ticketKey && r.State == RefinementState.Approved)
      .OrderByDescending(r => r.Id)
      .FirstOrDefaultAsync(ct);

  private static async Task<ImplementationPlan?> PlanOfAsync(FactoryDbContext db, Refinement refinement, CancellationToken ct) =>
    await db.Plans.AsNoTracking().Where(p => p.RefinementId == refinement.Id).OrderByDescending(p => p.Id).FirstOrDefaultAsync(ct);

  private static async Task<ImplementationPlan> RequireDraftAsync(FactoryDbContext db, int id, CancellationToken ct)
  {
    var plan = await db.Plans.FirstOrDefaultAsync(p => p.Id == id, ct) ?? throw new KeyNotFoundException($"Plan {id} does not exist");
    return plan.State == PlanState.Drafted ? plan : throw new PlanRefusedException("The plan is approved; it is not changed again.");
  }

  // An edit after a sub-issue was written would leave the tracker out of step (REQ-034 AC16).
  private static async Task<ImplementationPlan> RequireEditableAsync(FactoryDbContext db, int id, CancellationToken ct)
  {
    var plan = await RequireDraftAsync(db, id, ct);
    return plan.ApprovalUnfinished ? throw new PlanRefusedException(ApprovalWrote) : plan;
  }

  private static async Task<Ticket> RequireTicketAsync(FactoryDbContext db, string key, CancellationToken ct) =>
    await db.Tickets.AsNoTracking().FirstOrDefaultAsync(t => t.Key == key, ct) ?? throw new KeyNotFoundException($"Ticket {key} is not synced from Jira");
}
