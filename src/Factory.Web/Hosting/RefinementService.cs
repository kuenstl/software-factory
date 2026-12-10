using Factory.Core.Audit;
using Factory.Core.Domain;
using Factory.Core.Outbound;
using Factory.Core.Refinement;
using Factory.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Factory.Web.Hosting;

/// <summary>A refinement was refused; the message says why and what to do.</summary>
public sealed class RefinementRefusedException(string message) : Exception(message);

/// <summary>
/// Runs refinement conversations (REQ-002): asks the agent, records answers,
/// builds the draft, and on approval writes sub-tasks and the spec comment to
/// Jira through the one outbound write path. Hidden scenarios stay in the database.
/// </summary>
public sealed class RefinementService(
  IDbContextFactory<FactoryDbContext> contexts,
  IRefinementAgent agent,
  OutboundWriter outbound,
  IAuditLog audit,
  FactoryConfigSource config,
  TimeProvider time)
{
  /// <summary>The latest refinement of a ticket, or <c>null</c>.</summary>
  public async Task<Refinement?> FindAsync(string ticketKey, CancellationToken ct = default)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    return await Latest(db, ticketKey).AsNoTracking().FirstOrDefaultAsync(ct);
  }

  /// <summary>Starts a refinement, or returns the one already running (REQ-002 business rule).</summary>
  public async Task<Refinement> StartAsync(string ticketKey, string user, CancellationToken ct = default)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    var existing = await Latest(db, ticketKey).FirstOrDefaultAsync(ct);
    if (existing is not null && existing.State != RefinementState.Approved)
    {
      return existing;
    }

    var ticket = await RequireTicketAsync(db, ticketKey, ct);
    var refinement = new Refinement
    {
      TicketKey = ticketKey,
      State = RefinementState.Grilling,
      Step = RefinementStep.Idea,
      CreatedBy = user,
      CreatedAt = time.GetUtcNow(),
    };
    RefinementConversation.Ask(refinement, await AskAsync(refinement, ticket, ct), time.GetUtcNow());
    db.Refinements.Add(refinement);
    await db.SaveChangesAsync(ct);
    await audit.RecordAsync(user, "refinement.start", ticketKey, $"refinement {refinement.Id}", ct);
    return refinement;
  }

  /// <summary>Records an answer; asks the next question or builds the draft.</summary>
  public async Task<(Refinement Refinement, ReplyOutcome Outcome)> ReplyAsync(int id, string answer, CancellationToken ct = default)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    var refinement = await RequireAsync(db, id, ct);
    var ticket = await RequireTicketAsync(db, refinement.TicketKey, ct);
    var outcome = RefinementConversation.Answer(refinement, answer, time.GetUtcNow());
    await ContinueAsync(refinement, ticket, outcome, ct);
    await db.SaveChangesAsync(ct);
    return (refinement, outcome);
  }

  /// <summary>Ends the grilling of the current step; the open round becomes open questions (REQ-002 AC19).</summary>
  public async Task<(Refinement Refinement, ReplyOutcome Outcome)> MoveOnAsync(int id, CancellationToken ct = default)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    var refinement = await RequireAsync(db, id, ct);
    var ticket = await RequireTicketAsync(db, refinement.TicketKey, ct);
    var outcome = RefinementConversation.MoveOn(refinement, time.GetUtcNow());
    await ContinueAsync(refinement, ticket, outcome, ct);
    await db.SaveChangesAsync(ct);
    return (refinement, outcome);
  }

  /// <summary>Answers an open question in the draft; the spec's decision sections follow (REQ-002 AC20).</summary>
  public async Task<Refinement> ResolveOpenQuestionAsync(int id, int index, string answer, CancellationToken ct = default)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    var refinement = await RequireAsync(db, id, ct);
    if (refinement.State != RefinementState.Drafted)
    {
      throw new RefinementRefusedException("Only a draft's open questions can be answered.");
    }

    if (refinement.SpecCommentId is not null || refinement.SubTasks.Any(t => t.JiraKey is not null))
    {
      throw new RefinementRefusedException("An approval already wrote to Jira; approve again to finish it.");
    }

    if (index < 0 || index >= refinement.Answers.Clarifications.Count || !refinement.Answers.Clarifications[index].IsOpen || answer.Trim().Length == 0)
    {
      throw new RefinementRefusedException("Write an answer to an open question, or accept its recommendation.");
    }

    RefinementDraft.ResolveOpenQuestion(refinement, index, answer);
    await db.SaveChangesAsync(ct);
    return refinement;
  }

  // After an accepted answer: the next round or question, or the draft once every step is answered.
  private async Task ContinueAsync(Refinement refinement, Ticket ticket, ReplyOutcome outcome, CancellationToken ct)
  {
    if (outcome.Accepted)
    {
      if (refinement.Step == RefinementStep.Done)
      {
        RefinementDraft.Build(refinement, ticket);
        refinement.Suggestion = "";
        refinement.Messages.Add(new ChatMessage { From = ChatAuthor.Agent, Text = "The draft is ready below. Edit it if needed, then approve.", At = time.GetUtcNow() });
      }
      else
      {
        RefinementConversation.Ask(refinement, await AskAsync(refinement, ticket, ct), time.GetUtcNow());
      }
    }
  }

  public async Task<Refinement> RestartAsync(int id, string user, CancellationToken ct = default)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    var refinement = await RequireAsync(db, id, ct);
    var ticket = await RequireTicketAsync(db, refinement.TicketKey, ct);
    RefinementConversation.Restart(refinement);
    RefinementConversation.Ask(refinement, await AskAsync(refinement, ticket, ct), time.GetUtcNow());
    await db.SaveChangesAsync(ct);
    await audit.RecordAsync(user, "refinement.restart", refinement.TicketKey, $"refinement {refinement.Id}", ct);
    return refinement;
  }

  /// <summary>Saves the user's edits to the draft (REQ-002 AC9).</summary>
  public async Task<Refinement> UpdateDraftAsync(int id, string spec, IReadOnlyList<string> impactFiles, IReadOnlyList<SubTask> subTasks, CancellationToken ct = default)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    var refinement = await RequireAsync(db, id, ct);
    if (refinement.State != RefinementState.Drafted)
    {
      throw new RefinementRefusedException("Only a draft can be edited.");
    }

    if (refinement.SpecCommentId is not null || refinement.SubTasks.Any(t => t.JiraKey is not null))
    {
      throw new RefinementRefusedException("An approval already wrote to Jira; approve again to finish it.");
    }

    if (subTasks.Count != refinement.Answers.Rules.Count)
    {
      throw new RefinementRefusedException("There is one sub-task per rule; change the rules by restarting the refinement.");
    }

    refinement.Spec = spec;
    refinement.ImpactFiles = impactFiles.Select(f => f.Trim()).Where(f => f.Length > 0).ToList();
    refinement.SubTasks = subTasks.Select(t => new SubTask { Summary = t.Summary.Trim(), Description = t.Description }).ToList();
    await db.SaveChangesAsync(ct);
    return refinement;
  }

  /// <summary>
  /// Approves the draft (REQ-002 AC5, AC6, AC10, AC11): checks the Definition of Ready,
  /// creates one Jira sub-task per rule, comments the spec, and marks it approved.
  /// </summary>
  public async Task<Refinement> ApproveAsync(int id, string user, CancellationToken ct = default)
  {
    // One approval at a time: a double click waits, then finds the refinement approved.
    await _approving.WaitAsync(ct);
    try
    {
      return await ApproveOnceAsync(id, user, ct);
    }
    finally
    {
      _approving.Release();
    }
  }

  private readonly SemaphoreSlim _approving = new(1, 1);

  // Every Jira write is saved at once, so a retry after a failure continues where it stopped.
  private async Task<Refinement> ApproveOnceAsync(int id, string user, CancellationToken ct)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    var refinement = await RequireAsync(db, id, ct);
    if (refinement.State != RefinementState.Drafted)
    {
      throw new RefinementRefusedException("Only a draft can be approved.");
    }

    var missing = RefinementDraft.DefinitionOfReady(refinement).Where(c => !c.Met).Select(c => c.Label).ToList();
    if (missing.Count > 0)
    {
      throw new RefinementRefusedException("The Definition of Ready is not met: " + string.Join(", ", missing) + ".");
    }

    foreach (var subTask in refinement.SubTasks.Where(s => s.JiraKey is null))
    {
      var created = await outbound.CreateJiraSubTaskAsync(user, refinement.TicketKey, subTask.Summary, subTask.Description, ct);
      subTask.JiraKey = created.Key;
      // A new list, so EF Core sees the JSON column change.
      refinement.SubTasks = refinement.SubTasks.ToList();
      await db.SaveChangesAsync(CancellationToken.None);
    }

    var keys = refinement.SubTasks.Select(s => s.JiraKey!).ToList();
    if (refinement.SpecCommentId is null)
    {
      var comment = await outbound.AddJiraCommentAsync(user, refinement.TicketKey, RefinementDraft.JiraComment(refinement, keys, user), ct);
      refinement.SpecCommentId = comment.Id;
      await db.SaveChangesAsync(CancellationToken.None);
    }

    refinement.State = RefinementState.Approved;
    refinement.ApprovedBy = user;
    refinement.ApprovedAt = time.GetUtcNow();
    await db.SaveChangesAsync(ct);
    await audit.RecordAsync(user, "refinement.approve", refinement.TicketKey, $"refinement {refinement.Id}, sub-tasks {string.Join(", ", keys)}", ct);
    return refinement;
  }

  private async Task<AgentTurn> AskAsync(Refinement refinement, Ticket ticket, CancellationToken ct)
  {
    var instructions = await ReadInstructionsAsync(ct);
    var prompt = new RefinementPrompt(
      ticket, refinement.Step, refinement.Answers, RefinementConversation.CurrentRule(refinement), instructions,
      RefinementConversation.MayGrill(refinement));
    return await agent.NextAsync(prompt, ct);
  }

  private async Task<string> ReadInstructionsAsync(CancellationToken ct)
  {
    var path = Path.Combine(config.Directory, "refinement", "system.md");
    return File.Exists(path) ? await File.ReadAllTextAsync(path, ct) : "";
  }

  private static IQueryable<Refinement> Latest(FactoryDbContext db, string ticketKey) =>
    db.Refinements.Where(r => r.TicketKey == ticketKey).OrderByDescending(r => r.Id);

  private static async Task<Refinement> RequireAsync(FactoryDbContext db, int id, CancellationToken ct) =>
    await db.Refinements.FirstOrDefaultAsync(r => r.Id == id, ct) ?? throw new KeyNotFoundException($"Refinement {id} does not exist");

  private static async Task<Ticket> RequireTicketAsync(FactoryDbContext db, string key, CancellationToken ct) =>
    await db.Tickets.AsNoTracking().FirstOrDefaultAsync(t => t.Key == key, ct) ?? throw new KeyNotFoundException($"Ticket {key} is not synced from Jira");
}
