using System.Text.RegularExpressions;
using Factory.Connectors.Documents;
using Factory.Core;
using Factory.Core.Audit;
using Factory.Core.Domain;
using Factory.Core.Outbound;
using Factory.Core.Ports;
using Factory.Core.Refinement;
using Factory.Core.Verification;
using Factory.Executors.Verification;
using Factory.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Factory.Web.Hosting;

/// <summary>A refinement was refused; the message says why and what to do.</summary>
public sealed class RefinementRefusedException(string message) : Exception(message);

/// <summary>
/// A file attached to an answer (REQ-037 AC1, ADR-0074): a text file's <paramref name="Content"/>, or
/// the bytes of a PDF or Word file as <paramref name="Data"/>.
/// </summary>
public sealed record AttachedFile(string Name, string? Content, byte[]? Data);

/// <summary>
/// Runs refinement conversations (REQ-002): asks the agent, records answers,
/// builds the draft, and on approval writes the spec comment to
/// Jira through the one outbound write path. Hidden scenarios stay in the database. Takes extra
/// context and refines new features that get their Jira issue on approval (REQ-037).
/// </summary>
/// <param name="jira">Read only, for context; writes go through <paramref name="outbound"/>.</param>
/// <param name="github">GitHub issues for context; <c>null</c> when GitHub is not configured.</param>
/// <param name="activities">Where each agent step is reported for the chat to show (REQ-002 AC29); <c>null</c> reports nothing.</param>
public sealed partial class RefinementService(
  IDbContextFactory<FactoryDbContext> contexts,
  IRefinementAgent agent,
  OutboundWriter outbound,
  IAuditLog audit,
  FactoryConfigSource config,
  TimeProvider time,
  IIssueTracker jira,
  IOptions<FactoryOptions> options,
  ISourceMirror mirror,
  IScenarioBaseline baseline,
  IStepWriter stepWriter,
  IHostEnvironment environment,
  ILogger<RefinementService> logger,
  IGitHubIssues? github = null,
  AgentActivities? activities = null,
  WorkflowTransitions? workflow = null,
  ScenarioCheckRuns? checks = null)
{
  /// <summary>Whether drafts keep hidden scenarios (<c>Factory:Scenarios:Hidden</c>, REQ-038 AC10).</summary>
  private bool HiddenOn => options.Value.Scenarios.Hidden;

  /// <summary>The checks against today's code in progress (REQ-002 AC35).</summary>
  private readonly ScenarioCheckRuns _checks = checks ?? new ScenarioCheckRuns(new ChangeFeed(), time);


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
    await ResearchAsync(refinement, ticket, ct);
    RefinementConversation.Ask(refinement, await AskAsync(refinement, ticket, ct), time.GetUtcNow());
    db.Refinements.Add(refinement);
    await db.SaveChangesAsync(ct);
    await audit.RecordAsync(user, "refinement.start", ticketKey, $"refinement {refinement.Id}", ct);
    return refinement;
  }

  /// <summary>A refinement by id, or <c>null</c>.</summary>
  public async Task<Refinement?> FindByIdAsync(int id, CancellationToken ct = default)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    return await db.Refinements.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct);
  }

  /// <summary>New features that are not approved yet, oldest first (REQ-037 AC7).</summary>
  public async Task<IReadOnlyList<Refinement>> ListNewFeaturesAsync(CancellationToken ct = default)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    return await db.Refinements.AsNoTracking()
      // A withdrawn approval left the feature an issue: it is refined as that ticket (ADR-r836).
      .Where(r => r.NewFeature && r.State != RefinementState.Approved && r.WithdrawnAt == null)
      .OrderBy(r => r.Id)
      .ToListAsync(ct);
  }

  /// <summary>The longest first message of a new feature (REQ-037 AC7).</summary>
  public const int MaxOpeningLength = 10_000;

  /// <summary>
  /// Starts refining a new feature without a Jira ticket from the developer's first message in the chat
  /// (REQ-037 AC7, ADR-0058). It has no name until the idea is accepted (AC14).
  /// </summary>
  public async Task<Refinement> StartNewFeatureAsync(string opening, string user, CancellationToken ct = default)
  {
    var text = opening.Trim();
    if (text.Length == 0 || text.Length > MaxOpeningLength)
    {
      throw new RefinementRefusedException($"Say in a sentence or two what the feature should do (at most {MaxOpeningLength:N0} characters).");
    }

    await using var db = await contexts.CreateDbContextAsync(ct);
    var refinement = new Refinement
    {
      NewFeature = true,
      FeatureSummary = "",
      FeatureDescription = text,
      State = RefinementState.Grilling,
      Step = RefinementStep.Idea,
      CreatedBy = user,
      CreatedAt = time.GetUtcNow(),
    };
    refinement.Messages.Add(new ChatMessage { From = ChatAuthor.User, Text = text, At = time.GetUtcNow() });
    var added = await AddMentionsAsync(refinement, text, user, ct);
    await ResearchAsync(refinement, TicketOf(refinement), ct);
    RefinementConversation.Ask(refinement, await AskAsync(refinement, TicketOf(refinement), ct), time.GetUtcNow(), Added(added));
    db.Refinements.Add(refinement);
    await db.SaveChangesAsync(ct);
    await audit.RecordAsync(user, "refinement.start", "new feature", $"refinement {refinement.Id}: {refinement.FeatureLabel}", ct);
    await AuditMentionsAsync(refinement, added, user, ct);
    return refinement;
  }

  /// <summary>
  /// Adds the issues <paramref name="text"/> names, while the refinement is not approved (REQ-037 AC12):
  /// the way to name an issue when no answer is asked for, as in a draft. Names that are no issue are passed over.
  /// </summary>
  public async Task<Refinement> AddMentionedContextAsync(int id, string text, string user, CancellationToken ct = default)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    var refinement = await RequireAsync(db, id, ct);
    if (refinement.State == RefinementState.Approved)
    {
      throw new RefinementRefusedException("An approved refinement is read-only.");
    }

    var added = await AddMentionsAsync(refinement, text, user, ct);
    if (added.Count == 0)
    {
      throw new RefinementRefusedException(RefinementContext.Mentions(text).Count == 0
        ? "Name a Jira issue such as ACME-103, a GitHub issue such as owner/repo#12, or paste an issue's address."
        : "None of these issues could be read, or they are in the context already.");
    }

    if (refinement.State == RefinementState.Grilling)
    {
      RefinementConversation.Ask(refinement, await AskAsync(refinement, await TicketOfAsync(db, refinement, ct), ct), time.GetUtcNow(), Added(added));
    }

    await db.SaveChangesAsync(ct);
    await AuditMentionsAsync(refinement, added, user, ct);
    return refinement;
  }

  /// <summary>Adds a Jira issue as context (REQ-037 AC1).</summary>
  public async Task<Refinement> AddJiraContextAsync(int id, string key, string user, CancellationToken ct = default)
  {
    var issueKey = key.Trim().ToUpperInvariant();
    if (!RefinementContext.IsJiraKey(issueKey))
    {
      throw new RefinementRefusedException($"\"{key.Trim()}\" is not a Jira key; use one like ACME-103.");
    }

    var issue = await jira.GetIssueAsync(issueKey, ct) ?? throw new RefinementRefusedException($"{issueKey} does not exist in Jira.");
    return await AddContextAsync(id, RefinementContext.Jira(issue, user, time.GetUtcNow()), user, ct);
  }

  /// <summary>Adds a GitHub issue as context: <c>owner/repo#123</c>, <c>#123</c> or its address (REQ-037 AC1).</summary>
  public async Task<Refinement> AddGitHubContextAsync(int id, string reference, string user, CancellationToken ct = default)
  {
    if (github is null)
    {
      throw new RefinementRefusedException("GitHub is not configured: GitHub issues can be added when GitHub is the source control or the build server.");
    }

    var repository = new RepositoryRef(options.Value.Repository.Owner, options.Value.Repository.Name);
    if (!RefinementContext.TryParseGitHub(reference, repository, out var repo, out var number))
    {
      throw new RefinementRefusedException($"\"{reference.Trim()}\" is not a GitHub issue; use owner/repo#123, #123 or the issue's address.");
    }

    var issue = await github.GetIssueAsync(repo, number, ct)
      ?? throw new RefinementRefusedException($"{RefinementContext.GitHubReference(repo, number)} does not exist on GitHub, or the factory's token cannot read it.");
    return await AddContextAsync(id, RefinementContext.GitHub(issue, user, time.GetUtcNow()), user, ct);
  }

  /// <summary>Adds a text file from the user's computer as context (REQ-037 AC1, AC5).</summary>
  public async Task<Refinement> AddFileContextAsync(int id, string name, string content, string user, CancellationToken ct = default)
  {
    var (item, problem) = RefinementContext.File(name, content, user, time.GetUtcNow());
    return item is null ? throw new RefinementRefusedException(problem!) : await AddContextAsync(id, item, user, ct);
  }

  /// <summary>Adds the text of a PDF or Word file as context (REQ-037 AC11, ADR-0046); the file itself is not kept.</summary>
  public async Task<Refinement> AddDocumentContextAsync(int id, string name, byte[] data, string user, CancellationToken ct = default)
  {
    var read = DocumentText.Read(Path.GetFileName(name.Replace('\\', '/')), data, RefinementContext.MaxCharacters);
    if (read.Text is null)
    {
      throw new RefinementRefusedException(read.Problem!);
    }

    var (item, problem) = RefinementContext.Document(name, read.Text, user, time.GetUtcNow());
    return item is null ? throw new RefinementRefusedException(problem!) : await AddContextAsync(id, item, user, ct);
  }

  /// <summary>Removes an item of context (REQ-037 AC2).</summary>
  public async Task<Refinement> RemoveContextAsync(int id, ContextKind kind, string reference, string user, CancellationToken ct = default)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    var refinement = await RequireAsync(db, id, ct);
    if (refinement.State == RefinementState.Approved)
    {
      throw new RefinementRefusedException("An approved refinement is read-only.");
    }

    var label = $"{RefinementContext.KindName(kind)} {reference}";
    if (!RefinementContext.Remove(refinement, kind, reference))
    {
      throw new KeyNotFoundException($"{label} is not in the context");
    }

    await db.SaveChangesAsync(ct);
    await audit.RecordAsync(user, "refinement.context.remove", Subject(refinement), $"refinement {refinement.Id}: {label}", ct);
    return refinement;
  }

  // While the agent asks, it asks the current step again with the new context (REQ-037 AC4).
  private async Task<Refinement> AddContextAsync(int id, ContextItem item, string user, CancellationToken ct)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    var refinement = await RequireAsync(db, id, ct);
    var outcome = RefinementContext.Add(refinement, item);
    if (!outcome.Accepted)
    {
      throw new RefinementRefusedException(outcome.Problem!);
    }

    if (refinement.State == RefinementState.Grilling)
    {
      var turn = await AskAsync(refinement, await TicketOfAsync(db, refinement, ct), ct);
      RefinementConversation.Ask(refinement, turn, time.GetUtcNow(), $"I added {RefinementContext.Label(item)} to the context.");
    }

    await db.SaveChangesAsync(ct);
    await audit.RecordAsync(user, "refinement.context.add", Subject(refinement), $"refinement {refinement.Id}: {RefinementContext.Label(item)}", ct);
    return refinement;
  }

  /// <summary>Records an answer; asks the next question or builds the draft.</summary>
  public Task<(Refinement Refinement, ReplyOutcome Outcome)> ReplyAsync(int id, string answer, CancellationToken ct = default) =>
    ReplyAsync(id, answer, null, ct);

  /// <summary>
  /// Records an answer of <paramref name="user"/> (the refinement's author when <c>null</c>). When it is
  /// taken, the issues it names join the context (REQ-037 AC12) before the agent asks the next question or
  /// the draft is built; a refused answer adds nothing, so the developer can send it again.
  /// </summary>
  public Task<(Refinement Refinement, ReplyOutcome Outcome)> ReplyAsync(int id, string answer, string? user, CancellationToken ct = default) =>
    ReplyAsync(id, answer, user, [], ct);

  /// <summary>
  /// Records an answer with the files attached to it (REQ-037 AC1, ADR-0074). The files are read
  /// first: one that cannot be read refuses the whole answer, and nothing is saved. When the answer
  /// is taken, the files join the context before the issues it names, and the agent's next turn
  /// says which were added; a refused answer adds neither.
  /// </summary>
  public async Task<(Refinement Refinement, ReplyOutcome Outcome)> ReplyAsync(int id, string answer, string? user, IReadOnlyList<AttachedFile> files, CancellationToken ct = default)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    var refinement = await RequireAsync(db, id, ct);
    var by = user ?? refinement.CreatedBy;
    var attached = files.Select(f => ReadAttachment(f, by)).ToList();
    var ticket = await TicketOfAsync(db, refinement, ct);
    var before = refinement.Step;
    var outcome = RefinementConversation.Answer(refinement, answer, time.GetUtcNow());
    var withFiles = outcome.Accepted ? AddAttachments(refinement, attached) : [];
    var added = outcome.Accepted ? await AddMentionsAsync(refinement, answer, by, ct) : [];
    await ContinueAsync(refinement, ticket, outcome, before, ct, Added([.. withFiles, .. added]));
    await db.SaveChangesAsync(ct);
    foreach (var item in withFiles)
    {
      await audit.RecordAsync(by, "refinement.context.add", Subject(refinement), $"refinement {refinement.Id}: {RefinementContext.Label(item)} (sent with an answer)", ct);
    }

    await AuditMentionsAsync(refinement, added, by, ct);
    return (refinement, outcome);
  }

  // A file attached to an answer is read like one added by hand (REQ-037 AC1, AC5, AC11).
  private ContextItem ReadAttachment(AttachedFile file, string user)
  {
    var now = time.GetUtcNow();
    ContextItem? item;
    string? problem;
    if (file.Data is null)
    {
      (item, problem) = RefinementContext.File(file.Name, file.Content ?? "", user, now);
    }
    else
    {
      var read = DocumentText.Read(Path.GetFileName(file.Name.Replace('\\', '/')), file.Data, RefinementContext.MaxCharacters);
      (item, problem) = read.Text is null ? (null, read.Problem) : RefinementContext.Document(file.Name, read.Text, user, now);
    }

    return item ?? throw new RefinementRefusedException($"Not sent: {problem}");
  }

  // The answer was taken; a file the context cannot take (a duplicate, the limit) refuses it all.
  private static List<ContextItem> AddAttachments(Refinement refinement, IEnumerable<ContextItem> items)
  {
    var added = new List<ContextItem>();
    foreach (var item in items)
    {
      var outcome = RefinementContext.Add(refinement, item);
      if (!outcome.Accepted)
      {
        throw new RefinementRefusedException($"Not sent: {outcome.Problem}");
      }

      added.Add(item);
    }

    return added;
  }

  // The issues a text names join the context, as if added by hand (REQ-037 AC12). A name that is no
  // issue (a version such as UTF-8, an issue that does not exist) is passed over without a word.
  private async Task<List<ContextItem>> AddMentionsAsync(Refinement refinement, string text, string user, CancellationToken ct)
  {
    var added = new List<ContextItem>();
    var repository = new RepositoryRef(options.Value.Repository.Owner, options.Value.Repository.Name);
    foreach (var (kind, reference) in RefinementContext.Mentions(text))
    {
      if (refinement.Context.Count >= RefinementContext.MaxItems)
      {
        break;
      }

      if (refinement.Context.Any(c => c.Kind == kind && string.Equals(c.Reference, reference, StringComparison.OrdinalIgnoreCase))
          || (kind == ContextKind.JiraIssue && reference == refinement.TicketKey))
      {
        continue;
      }

      var item = await ReadMentionAsync(kind, reference, repository, user, ct);
      if (item is not null && RefinementContext.Add(refinement, item).Accepted)
      {
        added.Add(item);
      }
    }

    return added;
  }

  private async Task<ContextItem?> ReadMentionAsync(ContextKind kind, string reference, RepositoryRef repository, string user, CancellationToken ct)
  {
    try
    {
      if (kind == ContextKind.JiraIssue)
      {
        var issue = await jira.GetIssueAsync(reference, ct);
        return issue is null ? null : RefinementContext.Jira(issue, user, time.GetUtcNow());
      }

      if (github is null || !RefinementContext.TryParseGitHub(reference, repository, out var repo, out var number))
      {
        return null;
      }

      var found = await github.GetIssueAsync(repo, number, ct);
      return found is null ? null : RefinementContext.GitHub(found, user, time.GetUtcNow());
    }
    catch (Exception e) when (e is HttpRequestException or ConnectorException or KeyNotFoundException or TaskCanceledException && !ct.IsCancellationRequested)
    {
      // An issue the tracker cannot read (no permission, gone, down) is passed over; the answer still counts.
      return null;
    }
  }

  private async Task AuditMentionsAsync(Refinement refinement, IEnumerable<ContextItem> added, string user, CancellationToken ct)
  {
    foreach (var item in added)
    {
      await audit.RecordAsync(user, "refinement.context.add", Subject(refinement), $"refinement {refinement.Id}: {RefinementContext.Label(item)} (named in the chat)", ct);
    }
  }

  // The agent's next turn says which issues joined the context (REQ-037 AC4, AC12).
  private static string Added(IReadOnlyList<ContextItem> added) =>
    added.Count == 0 ? "" : $"I added {string.Join(", ", added.Select(RefinementContext.Label))} to the context.";

  /// <summary>Ends the grilling of the current step; the open round becomes open questions (REQ-002 AC19).</summary>
  public async Task<(Refinement Refinement, ReplyOutcome Outcome)> MoveOnAsync(int id, CancellationToken ct = default)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    var refinement = await RequireAsync(db, id, ct);
    var ticket = await TicketOfAsync(db, refinement, ct);
    var before = refinement.Step;
    var outcome = RefinementConversation.MoveOn(refinement, time.GetUtcNow());
    await ContinueAsync(refinement, ticket, outcome, before, ct);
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

    if (ApprovalUnfinished(refinement))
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
  private async Task ContinueAsync(Refinement refinement, Ticket ticket, ReplyOutcome outcome, RefinementStep before, CancellationToken ct, string note = "")
  {
    if (outcome.Accepted)
    {
      if (refinement.Step == RefinementStep.Done)
      {
        RefinementDraft.Build(refinement, ticket, HiddenOn);
        refinement.Suggestion = "";
        refinement.Messages.Add(new ChatMessage { From = ChatAuthor.Agent, Text = "The draft is ready below. Edit it if needed, then approve.", At = time.GetUtcNow() });
      }
      else
      {
        // ADR-0073: the second read, once the idea, the why and their decisions are known.
        if (before != RefinementStep.Rules && refinement.Step == RefinementStep.Rules)
        {
          await ResearchAsync(refinement, TicketOf(refinement, ticket), ct);
        }

        RefinementConversation.Ask(refinement, await AskAsync(refinement, ticket, ct), time.GetUtcNow(), note);
      }
    }
  }

  /// <summary>Sends the draft back to the rules step with a reason the agent gets (REQ-002 AC21, ADR-0049).</summary>
  public async Task<Refinement> SendBackAsync(int id, string reason, string user, CancellationToken ct = default)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    var refinement = await RequireAsync(db, id, ct);
    if (refinement.State != RefinementState.Drafted)
    {
      throw new RefinementRefusedException("Only a draft can be sent back.");
    }

    if (ApprovalUnfinished(refinement))
    {
      throw new RefinementRefusedException("An approval already wrote to Jira; approve again to finish it.");
    }

    if (reason.Trim().Length == 0)
    {
      throw new RefinementRefusedException(SendBackNeedsAReason);
    }

    var ticket = await TicketOfAsync(db, refinement, ct);
    RefinementConversation.SendBack(refinement, reason, time.GetUtcNow());
    // ADR-0073: back at the rules, the code is read again with the reason.
    await ResearchAsync(refinement, ticket, ct);
    RefinementConversation.Ask(refinement, await AskAsync(refinement, ticket, ct), time.GetUtcNow());
    await db.SaveChangesAsync(ct);
    // AC35: a check of the draft that was sent back would store nothing.
    _checks.Cancel(refinement.Id);
    await audit.RecordAsync(user, "refinement.send-back", Subject(refinement), $"refinement {refinement.Id}: {reason.Trim()}", ct);
    return refinement;
  }

  /// <summary>
  /// Runs the draft's hidden scenarios on a clean checkout of the mirror's head and stores the outcomes
  /// (REQ-002 AC22, ADR-0050). Takes as long as a <c>dotnet test</c> of the repository. First the step writer writes
  /// the step definitions they still need, unless some were written for the current hidden scenarios, or always with
  /// <paramref name="writeStepsAgain"/> (REQ-qj87 AC1, ADR-phw6). Its step is reported to <see cref="ScenarioCheckRuns"/>,
  /// which can cancel it; a cancelled check stores nothing, and a second check of the same draft is refused (AC35, ADR-mj3n).
  /// </summary>
  /// <param name="automatic">The factory started the check on its own (AC35).</param>
  public async Task<Refinement> CheckScenariosAsync(int id, string user, CancellationToken ct = default, bool writeStepsAgain = false, bool automatic = false)
  {
    Refinement draft;
    await using (var db = await contexts.CreateDbContextAsync(ct))
    {
      draft = await RequireAsync(db, id, ct);
      if (!HiddenOn)
      {
        throw new RefinementRefusedException(RefinementDraft.HiddenOff);
      }

      if (draft.State != RefinementState.Drafted || draft.HiddenScenarios.Count == 0)
      {
        throw new RefinementRefusedException("Only a draft with hidden scenarios can be checked against today's code.");
      }
    }

    using var run = _checks.TryBegin(id, user, automatic, ScenarioChecks.Hash(draft.HiddenScenarios), ct)
      ?? throw new RefinementRefusedException("The hidden scenarios are already being checked; the draft shows the result when the check ends.");
    try
    {
      return await CheckAsync(draft, user, writeStepsAgain, run);
    }
    catch (OperationCanceledException) when (run.Cancelled && !ct.IsCancellationRequested)
    {
      throw new RefinementRefusedException("The check was cancelled; nothing was stored.");
    }
    catch (RefinementRefusedException e)
    {
      run.Fail(e.Message);
      throw;
    }
    catch (Exception e) when (e is not OperationCanceledException)
    {
      logger.LogError(e, "The check against today's code of refinement {Id} failed", id);
      run.Fail("The check stopped with an error; the backend log has the details. Check again to retry.");
      throw;
    }
  }

  private async Task<Refinement> CheckAsync(Refinement draft, string user, bool writeStepsAgain, ScenarioCheckRuns.Run run)
  {
    var ct = run.Token;
    var id = draft.Id;
    var hidden = draft.HiddenScenarios;
    await run.WaitTurnAsync();
    run.Step(ScenarioCheckStep.Steps);
    var source = await mirror.RefreshAsync(options.Value.BaseBranch, ct);
    var reuse = !writeStepsAgain && AcceptanceSuites.Current(draft) is not null;
    var written = reuse ? draft.AcceptanceSteps! : await WriteStepsAsync(draft, source.Path, null, ct);
    draft.AcceptanceSteps = written;
    run.Step(ScenarioCheckStep.Scenarios, source.Commit);
    var directory = Path.Combine(Path.GetFullPath(options.Value.DataDirectory, environment.ContentRootPath), "scenario-checks", $"refinement-{id}");
    var outcomes = await RunBaselineAsync(draft, source, directory, ct);
    var testSeam = TestSeam(written, source.Path);

    // REQ-qj87 AC15, AC18, AC20: steps written now whose seam names test code, that do not build on today's code for a
    // reason other than the seam, or that leave a hidden step without a definition, go back to the step writer with
    // those entries, the compiler's errors or those steps, at most MaxStepRepairs times. Stored steps are repaired only
    // on Write again.
    while (!reuse && written.Repairs < MaxStepRepairs && Repair(outcomes, written, testSeam) is { } repair)
    {
      var repairs = written.Repairs + 1;
      written = await WriteStepsAsync(draft, source.Path, repair, ct);
      written.Repairs = repairs;
      draft.AcceptanceSteps = written;
      outcomes = await RunBaselineAsync(draft, source, directory, ct);
      testSeam = TestSeam(written, source.Path);
    }

    outcomes = WithTestSeam(outcomes, testSeam);

    ct.ThrowIfCancellationRequested();

    await using var save = await contexts.CreateDbContextAsync(ct);
    var refinement = await RequireAsync(save, id, ct);
    if (refinement.State != RefinementState.Drafted)
    {
      throw new RefinementRefusedException("The draft was sent back during the check; nothing was stored.");
    }

    if (ScenarioChecks.Hash(refinement.HiddenScenarios) != ScenarioChecks.Hash(hidden))
    {
      throw new RefinementRefusedException("The draft changed during the check; check again.");
    }

    var rewritten = refinement.AcceptanceSteps?.At != written.At;
    refinement.AcceptanceSteps = written;
    refinement.Spec = RefinementDraft.WithCodeSeam(refinement.Spec, written.Seam);
    refinement.ScenarioCheck = new ScenarioCheck
    {
      Commit = source.Commit,
      At = time.GetUtcNow(),
      ScenariosHash = ScenarioChecks.Hash(hidden),
      Outcomes = outcomes.Select(o => new ScenarioCheckOutcome { Feature = o.Feature, Scenario = o.Scenario, Passed = o.Passed, Ran = o.Ran, Unbound = o.Unbound, NeedsSeam = o.NeedsSeam, Message = o.Message }).ToList(),
    };
    await save.SaveChangesAsync(ct);
    if (rewritten)
    {
      var files = written.Files.Count == 0 ? "no step definitions" : string.Join(", ", written.Files.Select(f => f.Path));
      var repaired = written.Repairs == 0 ? "" : $"; repaired {written.Repairs}x to build on today's code";
      await audit.RecordAsync(user, "refinement.steps", Subject(refinement), $"refinement {refinement.Id}: {files}; code seam: {(written.Seam.Count == 0 ? "none" : string.Join("; ", written.Seam))}{repaired}", ct);
    }

    var passing = outcomes.Count(o => o.Ran && o.Passed);
    await audit.RecordAsync(user, "refinement.scenario-check", Subject(refinement), $"refinement {refinement.Id}: {passing} of {outcomes.Count} hidden scenarios pass on {source.Commit}", ct);
    return refinement;
  }

  /// <summary>How often the check asks the step writer to repair steps that do not build on today's code (REQ-qj87 AC15).</summary>
  public const int MaxStepRepairs = 2;

  /// <summary>The draft's hidden scenarios on a fresh clone of today's code in <paramref name="directory"/>.</summary>
  private async Task<IReadOnlyList<ScenarioOutcome>> RunBaselineAsync(Refinement draft, SourceSnapshot source, string directory, CancellationToken ct)
  {
    if (Directory.Exists(directory))
    {
      Directory.Delete(directory, recursive: true);
    }

    return await baseline.RunAsync(source.Path, source.Commit, AcceptanceSuites.For(draft), directory, ct);
  }

  /// <summary>
  /// What the step writer is asked to repair after this check (REQ-qj87 AC15, AC18, AC20); <c>null</c> when nothing. A
  /// seam in test code comes first: repairing the build of steps that call it would keep it.
  /// </summary>
  internal static StepRepair? Repair(IReadOnlyList<ScenarioOutcome> outcomes, AcceptanceSteps written, IReadOnlyList<string>? testSeam = null)
  {
    var generated = GeneratedStepsFile(written);
    var previous = generated?.Content;
    var others = written.Files.Where(f => f != generated && f.Path.EndsWith(".cs", StringComparison.Ordinal)).Select(f => new StepFile(f.Path, f.Content)).ToList();
    if (testSeam is { Count: > 0 })
    {
      return new StepRepair(previous ?? "", "", written.Seam, TestSeam: testSeam, PreviousFiles: others);
    }

    if (BuildErrors(outcomes) is { } errors)
    {
      return previous is null ? null : new StepRepair(previous, errors, written.Seam, PreviousFiles: others);
    }

    var unbound = UnboundSteps(outcomes);
    return unbound.Count > 0 ? new StepRepair(previous ?? "", "", written.Seam, unbound, PreviousFiles: others) : null;
  }

  /// <summary>The step writer's own file: <c>&lt;steps&gt;/Generated/&lt;Name&gt;Steps.cs</c> (REQ-qj87 AC2).</summary>
  private static GeneratedFile? GeneratedStepsFile(AcceptanceSteps written) =>
    written.Files.FirstOrDefault(f => f.Path.EndsWith(".cs", StringComparison.Ordinal) && f.Path.Contains("/Generated/", StringComparison.Ordinal))
    ?? written.Files.FirstOrDefault(f => f.Path.EndsWith(".cs", StringComparison.Ordinal) && !f.Path.StartsWith(written.Steps + "/", StringComparison.Ordinal));

  /// <summary>
  /// The seam entries that add to a type of the test project, as the base commit and the stored files declare it
  /// (REQ-qj87 AC20).
  /// </summary>
  internal static IReadOnlyList<string> TestSeam(AcceptanceSteps written, string repository)
  {
    if (written.Seam.Count == 0)
    {
      return [];
    }

    var types = new HashSet<string>(AcceptanceSuiteWriter.DeclaredTypes(repository, written.Project), StringComparer.Ordinal);
    types.UnionWith(written.Files.Where(f => f.Path.EndsWith(".cs", StringComparison.Ordinal)).SelectMany(f => AcceptanceSuiteWriter.DeclaredTypes(f.Content)));
    return CodeSeam.InTestCode(written.Seam, types);
  }

  /// <summary>
  /// The outcomes once the repairs are done (REQ-qj87 AC20): while the seam names test code, a scenario that needed the
  /// seam says so and does not count as running on today's code.
  /// </summary>
  internal static IReadOnlyList<ScenarioOutcome> WithTestSeam(IReadOnlyList<ScenarioOutcome> outcomes, IReadOnlyList<string> testSeam) =>
    testSeam.Count == 0
      ? outcomes
      : outcomes.Select(o => o.NeedsSeam && !o.Unbound
        ? new ScenarioOutcome(o.Feature, o.Scenario, false, ScenarioOutcome.SeamInTestCode + string.Join("; ", testSeam), Ran: false)
        : o).ToList();

  /// <summary>The steps the check found without a step definition, each once.</summary>
  internal static IReadOnlyList<string> UnboundSteps(IReadOnlyList<ScenarioOutcome> outcomes) =>
    outcomes.Where(o => o.Unbound && o.Message.StartsWith(ReqnrollScenarioRunner.NoBinding, StringComparison.Ordinal))
      .Select(o => o.Message[ReqnrollScenarioRunner.NoBinding.Length..])
      .Distinct(StringComparer.Ordinal)
      .ToList();

  /// <summary>The compiler's errors when no hidden scenario built for a reason other than the seam; else <c>null</c>.</summary>
  private static string? BuildErrors(IReadOnlyList<ScenarioOutcome> outcomes) =>
    outcomes.Count > 0 && outcomes.All(o => o.BuildErrors is not null) ? outcomes[0].BuildErrors : null;

  /// <summary>
  /// Asks the step writer for the steps the hidden scenarios still need and puts them where they go: the repository's
  /// Reqnroll project, or the factory's own, generated when there is none (REQ-qj87 AC2, ADR-phw6). The steps file
  /// starts with <c>#pragma warning disable</c>, so a repository that treats warnings as errors builds it (REQ-qj87 AC13).
  /// </summary>
  private async Task<AcceptanceSteps> WriteStepsAsync(Refinement draft, string repository, StepRepair? repair, CancellationToken ct)
  {
    var scenarios = options.Value.Scenarios;
    var layout = AcceptanceLayout.For(
      scenarios,
      AcceptanceSuiteWriter.ReferencesReqnroll(repository, scenarios.Project),
      AcceptanceSuiteWriter.ReferencesReqnroll(repository, scenarios.FactoryProject),
      draft.TicketKey.Length > 0 ? draft.TicketKey : $"Refinement{draft.Id}");
    var instructions = Path.Combine(config.Directory, "refinement", "steps.md");
    var prompt = new StepPrompt(File.Exists(instructions) ? await File.ReadAllTextAsync(instructions, ct) : "", repository, draft.HiddenScenarios, draft.VisibleScenarios, layout, Repair: repair);
    var proposal = await stepWriter.WriteAsync(prompt, ct);

    var files = new List<GeneratedFile>();
    var unwritten = proposal.Unwritten.ToList();
    if (proposal.Steps.Trim().Length > 0)
    {
      files.Add(new GeneratedFile { Path = layout.StepsFile, Content = WithoutWarnings(proposal.Steps.ReplaceLineEndings("\n")) });
    }

    // REQ-qj87 AC21: other files of the step folder, stored and shipped like the generated one; nothing outside it.
    foreach (var file in proposal.Files ?? [])
    {
      var path = file.Path.Replace('\\', '/').Trim('/');
      if (layout.HoldsStepFile(path) && files.All(f => f.Path != path))
      {
        files.Add(new GeneratedFile { Path = path, Content = file.Content.ReplaceLineEndings("\n") });
      }
      else
      {
        unwritten.Add(new UnwrittenStep { Step = $"(the file {path})", Reason = $"Only C# files in the step folder {layout.Steps}, other than {layout.StepsFile}, are stored with the steps." });
      }
    }

    if (layout.GenerateProject)
    {
      if (proposal.ProductProject is { Length: > 0 } product)
      {
        var framework = AcceptanceSuiteWriter.TargetFrameworkOf(repository, product) ?? proposal.TargetFramework ?? "net10.0";
        files.Add(new GeneratedFile { Path = layout.ProjectFile, Content = AcceptanceSuiteWriter.ProjectFile(AcceptanceSuiteWriter.Relative(layout.Project, product), framework) });
      }
      else
      {
        unwritten.Add(new UnwrittenStep { Step = "(the test project)", Reason = $"The step writer named no product project for {layout.ProjectFile} to reference." });
      }
    }

    return new AcceptanceSteps
    {
      ScenariosHash = ScenarioChecks.Hash(draft.HiddenScenarios),
      At = time.GetUtcNow(),
      Project = layout.Project,
      Steps = layout.Steps,
      ProjectGenerated = layout.GenerateProject,
      Files = files,
      Seam = proposal.Seam.ToList(),
      Unwritten = unwritten,
    };
  }

  /// <summary>A steps file with every compiler warning off, once (REQ-qj87 AC13).</summary>
  internal static string WithoutWarnings(string steps) =>
    WarningsOff().IsMatch(steps) ? steps : "#pragma warning disable\n" + steps;

  [GeneratedRegex(@"^\s*#pragma\s+warning\s+disable\s*$", RegexOptions.Multiline)]
  private static partial Regex WarningsOff();

  /// <summary>Why a draft without a reason is not sent back.</summary>
  public const string SendBackNeedsAReason = "Say in one sentence why the draft goes back.";

  public async Task<Refinement> RestartAsync(int id, string user, CancellationToken ct = default)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    var refinement = await RequireAsync(db, id, ct);
    var ticket = await TicketOfAsync(db, refinement, ct);
    RefinementConversation.Restart(refinement);
    if (refinement.NewFeature && refinement.TicketKey.Length == 0)
    {
      // The name comes from the idea, which starts over too (REQ-037 AC14).
      refinement.FeatureSummary = "";
      ticket = TicketOf(refinement);
    }

    // REQ-002 AC33, ADR-gzq6: the first read is taken again while nothing it read has changed.
    if (!await ReuseFirstReadAsync(refinement, ticket, ct))
    {
      await ResearchAsync(refinement, ticket, ct);
    }

    RefinementConversation.Ask(refinement, await AskAsync(refinement, ticket, ct), time.GetUtcNow());
    await db.SaveChangesAsync(ct);
    _checks.Cancel(refinement.Id);
    await audit.RecordAsync(user, "refinement.restart", Subject(refinement), $"refinement {refinement.Id}", ct);
    return refinement;
  }

  /// <summary>
  /// Deletes a refinement that is not approved and that no approval wrote to the tracker yet (REQ-002 AC34,
  /// ADR-gzq6): a ticket goes back to not refined, a new feature is gone. Nothing is written to the tracker.
  /// </summary>
  public async Task DiscardAsync(int id, string user, CancellationToken ct = default)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    var refinement = await RequireAsync(db, id, ct);
    if (refinement.State == RefinementState.Approved)
    {
      throw new RefinementRefusedException("An approved refinement is read-only; it cannot be discarded.");
    }

    if (ApprovalUnfinished(refinement))
    {
      throw new RefinementRefusedException("An approval already wrote to Jira; approve again to finish it.");
    }

    // ADR-r836: the spec comment or the new feature's issue of a withdrawn approval is in the tracker.
    if (refinement.WithdrawnAt is not null)
    {
      throw new RefinementRefusedException("An approval of this refinement already wrote to the tracker; it cannot be discarded. Send it back or start over instead.");
    }

    db.Refinements.Remove(refinement);
    await db.SaveChangesAsync(ct);
    var detail = refinement.NewFeature ? $"refinement {refinement.Id}: {refinement.FeatureLabel}" : $"refinement {refinement.Id}";
    _checks.Cancel(id);
    await audit.RecordAsync(user, "refinement.discard", Subject(refinement), detail, ct);
  }

  /// <summary>Saves the user's edits to the draft (REQ-002 AC9), and a new feature's name (REQ-037 AC14).</summary>
  /// <param name="name">A new feature's name; <c>null</c> keeps it. Refused for a ticket.</param>
  /// <param name="issueType">A new feature's issue type, one of the tracker's <c>FeatureIssueTypes</c> (REQ-jby9 AC4); <c>null</c> keeps it.</param>
  public async Task<Refinement> UpdateDraftAsync(int id, string spec, IReadOnlyList<SubTask> subTasks, bool? refactoring = null, CancellationToken ct = default, string? name = null, string? issueType = null)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    var refinement = await RequireAsync(db, id, ct);
    RequireEditableDraft(refinement);
    if (subTasks.Count != refinement.Answers.Rules.Count)
    {
      throw new RefinementRefusedException("There is one sub-task per rule; change the rules by restarting the refinement.");
    }

    var previous = refinement.FeatureSummary;
    if (name is not null)
    {
      if (!refinement.NewFeature)
      {
        throw new RefinementRefusedException("Only a new feature has a name to edit; a ticket's summary is changed in the issue tracker.");
      }

      // ADR-r836: after a withdrawn approval the issue exists; its summary is changed in the tracker.
      if (refinement.TicketKey.Length > 0 && FeatureName.Clean(name) != refinement.FeatureSummary)
      {
        throw new RefinementRefusedException($"{refinement.TicketKey} already exists; change its summary in the issue tracker.");
      }

      refinement.FeatureSummary = FeatureName.Clean(name)
        ?? throw new RefinementRefusedException($"Give the feature a one-line name of at most {FeatureName.MaxLength} characters.");
    }

    if (issueType is not null && refinement.NewFeature && refinement.TicketKey.Length > 0)
    {
      // ADR-r836: after a withdrawn approval the issue exists; its type is changed in the tracker.
      if (issueType != refinement.FeatureIssueType)
      {
        throw new RefinementRefusedException($"{refinement.TicketKey} already exists; change its issue type in the issue tracker.");
      }
    }
    else if (issueType is not null)
    {
      refinement.FeatureIssueType = FeatureIssueType(refinement, issueType);
    }

    refinement.Spec = spec;
    if (refinement.FeatureSummary != previous)
    {
      // The spec's title and the feature files carry the name (REQ-037 AC14).
      var title = $"# Spec: {previous}";
      if (refinement.Spec.StartsWith(title + "\n", StringComparison.Ordinal) || refinement.Spec == title)
      {
        refinement.Spec = $"# Spec: {refinement.FeatureSummary}" + refinement.Spec[title.Length..];
      }

      (refinement.VisibleScenarios, refinement.HiddenScenarios) = RefinementDraft.Scenarios(TicketOf(refinement), refinement.Answers, HiddenOn);
    }

    refinement.Refactoring = refactoring ?? refinement.Refactoring;
    refinement.SubTasks = subTasks.Select(t => new SubTask { Summary = t.Summary.Trim(), Description = t.Description }).ToList();
    await db.SaveChangesAsync(ct);
    return refinement;
  }

  /// <summary>
  /// Hides or shows one example of the draft (REQ-038 AC4); the visible and hidden feature files follow.
  /// </summary>
  /// <param name="rule">The rule's index, 0 for the first.</param>
  /// <param name="example">The example's index within the rule, 0 for the first.</param>
  public async Task<Refinement> SetHiddenAsync(int id, int rule, int example, bool hidden, CancellationToken ct = default)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    var refinement = await RequireAsync(db, id, ct);
    RequireEditableDraft(refinement);
    if (rule < 0 || rule >= refinement.Answers.Rules.Count || example < 0 || example >= refinement.Answers.Rules[rule].Examples.Count)
    {
      throw new KeyNotFoundException($"Refinement {id} has no example {example + 1} of rule {rule + 1}");
    }

    if (hidden && !HiddenOn)
    {
      throw new RefinementRefusedException(RefinementDraft.HiddenOff);
    }

    RefinementDraft.SetHidden(refinement, await TicketOfAsync(db, refinement, ct), rule, example, hidden, HiddenOn);
    await db.SaveChangesAsync(ct);
    return refinement;
  }

  private static void RequireEditableDraft(Refinement refinement)
  {
    if (refinement.State != RefinementState.Drafted)
    {
      throw new RefinementRefusedException("Only a draft can be edited.");
    }

    if (ApprovalUnfinished(refinement))
    {
      throw new RefinementRefusedException("An approval already wrote to Jira; approve again to finish it.");
    }
  }

  /// <summary>
  /// Approves the draft (REQ-002 AC5, AC6, AC10, AC11): checks the Definition of Ready,
  /// comments the spec, and marks it approved. Sub-tasks follow with the plan (REQ-034 AC16).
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

    // REQ-038 AC10: a draft built while hidden scenarios were on shows every example once they are off.
    if (!HiddenOn && refinement.HiddenScenarios.Count > 0 && refinement.SpecCommentId is null)
    {
      RefinementDraft.ShowAll(refinement, await TicketOfAsync(db, refinement, ct));
    }

    var missing = RefinementDraft.DefinitionOfReady(refinement, HiddenOn).Where(c => !c.Met).Select(c => c.Label).ToList();
    if (missing.Count > 0)
    {
      throw new RefinementRefusedException("The Definition of Ready is not met: " + string.Join(", ", missing) + ".");
    }

    // An edit of the spec after the check must not drop the code seam the hidden steps call (REQ-qj87 AC4).
    refinement.Spec = RefinementDraft.WithCodeSeam(refinement.Spec, AcceptanceSuites.Current(refinement)?.Seam ?? []);

    if (refinement.NewFeature && refinement.TicketKey.Length == 0)
    {
      await CreateFeatureIssueAsync(db, refinement, user);
    }

    // Sub-tasks are written when the plan is approved (REQ-034 AC16, ADR-d6mj), not here.
    if (refinement.SpecCommentId is null)
    {
      var comment = await outbound.AddJiraCommentAsync(user, refinement.TicketKey, RefinementDraft.JiraComment(refinement, user, markdown: options.Value.IssueTracker == IssueTrackerSystem.GitHubIssues), ct);
      refinement.SpecCommentId = comment.Id;
      await db.SaveChangesAsync(CancellationToken.None);
    }

    refinement.State = RefinementState.Approved;
    refinement.ApprovedBy = user;
    refinement.ApprovedAt = time.GetUtcNow();
    await db.SaveChangesAsync(ct);
    await audit.RecordAsync(user, "refinement.approve", refinement.TicketKey, $"refinement {refinement.Id}", ct);
    if (workflow is not null)
    {
      await workflow.MoveAsync(user, refinement.TicketKey, WorkflowStep.SpecApproved, CancellationToken.None);
    }

    return refinement;
  }

  /// <summary>
  /// Withdraws a spec's approval, so it is a draft again (REQ-002 AC36, ADR-r836): it can be sent back to the chat,
  /// started over, have an open question answered or be approved again. Refused while the ticket's plan is approved or a
  /// run of the ticket waits or runs, and for a refinement approved with sub-tasks (before ADR-d6mj). Nothing is written
  /// to the tracker: the spec comment and a new feature's issue stay, and approving again writes a new comment.
  /// </summary>
  public async Task<Refinement> UnapproveAsync(int id, string user, CancellationToken ct = default)
  {
    // Not while an approval of the same refinement writes.
    await _approving.WaitAsync(ct);
    try
    {
      await using var db = await contexts.CreateDbContextAsync(ct);
      // BEGIN IMMEDIATE: a plan approval or a run start of another service cannot commit between the checks
      // below and this save; the plan approval checks the spec under the same lock (ADR-p72h).
      await using var transaction = await db.Database.BeginTransactionAsync(ct);
      var refinement = await RequireAsync(db, id, ct);
      if (refinement.State != RefinementState.Approved)
      {
        throw new RefinementRefusedException("The spec is not approved; there is no approval to withdraw.");
      }

      if (refinement.SubTasks.Any(t => t.JiraKey is not null))
      {
        throw new RefinementRefusedException("The spec was approved with its sub-tasks; refine the ticket again instead.");
      }

      if (await db.Plans.AnyAsync(p => p.RefinementId == id && p.State == PlanState.Approved, ct))
      {
        throw new RefinementRefusedException("The plan of the spec is approved; withdraw the plan's approval first.");
      }

      var run = await db.Runs.AsNoTracking()
        .Where(r => r.TicketKey == refinement.TicketKey && (r.Status == RunStatus.Planned || r.Status == RunStatus.Running))
        .Select(r => (int?)r.Id)
        .FirstOrDefaultAsync(ct);
      if (run is not null)
      {
        throw new RefinementRefusedException($"Run {run} of {refinement.TicketKey} has not ended; withdraw the approval once it has.");
      }

      refinement.State = RefinementState.Drafted;
      refinement.ApprovedBy = null;
      refinement.ApprovedAt = null;
      // Approving again writes a new comment, which says that it replaces this one.
      refinement.SpecCommentId = null;
      refinement.WithdrawnBy = user;
      refinement.WithdrawnAt = time.GetUtcNow();
      await db.SaveChangesAsync(ct);
      await transaction.CommitAsync(ct);
      await audit.RecordAsync(user, "refinement.unapprove", Subject(refinement), $"refinement {refinement.Id}", ct);
      return refinement;
    }
    finally
    {
      _approving.Release();
    }
  }

  // REQ-jby9 AC4: one of the tracker's types, as the tracker spells it; empty for its default.
  private string FeatureIssueType(Refinement refinement, string issueType)
  {
    if (!refinement.NewFeature)
    {
      throw new RefinementRefusedException("Only a new feature has an issue type to choose; a ticket's type is changed in the issue tracker.");
    }

    if (issueType.Trim().Length == 0)
    {
      return "";
    }

    return jira.FeatureIssueTypes.FirstOrDefault(t => string.Equals(t, issueType.Trim(), StringComparison.OrdinalIgnoreCase))
      ?? throw new RefinementRefusedException(jira.FeatureIssueTypes.Count == 0
        ? "The issue tracker has no issue types to choose from."
        : $"A new feature can be a {string.Join(", ", jira.FeatureIssueTypes)}, not a {issueType.Trim()}.");
  }

  // REQ-037 AC8: the issue first, saved at once, so a retried approval does not create it twice.
  // It is synced as a ticket at once, so it can be planned; the hidden scenarios take its key.
  private async Task CreateFeatureIssueAsync(FactoryDbContext db, Refinement refinement, string user)
  {
    var description = $"{refinement.Answers.Idea.Trim()}\n\nWhy: {refinement.Answers.Why.Trim()}\n\nRefined in the Software Factory.";
    if (refinement.FeatureSummary.Length == 0)
    {
      refinement.FeatureSummary = FeatureName.From(refinement.Answers.Idea);
    }

    var issue = await outbound.CreateJiraIssueAsync(user, options.Value.TrackerProject, new NewIssue(refinement.FeatureSummary, description)
    {
      IssueType = refinement.FeatureIssueType.Length == 0 ? null : refinement.FeatureIssueType,
      AcceptanceCriteria = refinement.Answers.Rules.Select(r => r.Display).ToList(),
      // REQ-jby9 AC5: an epic among the Jira issues of the context becomes the new issue's epic.
      RelatedIssues = refinement.Context.Where(c => c.Kind == ContextKind.JiraIssue).Select(c => c.Reference).ToList(),
    });
    refinement.TicketKey = issue.Key;
    var ticket = await db.Tickets.FirstOrDefaultAsync(t => t.Key == issue.Key);
    if (ticket is null)
    {
      ticket = new Ticket { Key = issue.Key };
      db.Tickets.Add(ticket);
    }

    ticket.Summary = issue.Summary;
    ticket.Description = issue.Description;
    ticket.AcceptanceCriteria = issue.AcceptanceCriteria.ToList();
    ticket.IssueType = issue.IssueType;
    ticket.Status = issue.Status;
    ticket.SyncedAt = time.GetUtcNow();
    // REQ-qj87 AC19: the scenarios take the key, their steps do not change; what was checked and written for them stays theirs.
    var steps = AcceptanceSuites.Current(refinement);
    var check = ScenarioChecks.Current(refinement);
    (refinement.VisibleScenarios, refinement.HiddenScenarios) = RefinementDraft.Scenarios(ticket, refinement.Answers, HiddenOn);
    var hash = ScenarioChecks.Hash(refinement.HiddenScenarios);
    if (steps is not null)
    {
      steps.ScenariosHash = hash;
    }

    if (check is not null)
    {
      check.ScenariosHash = hash;
    }

    // The spec and the sub-tasks name the visible feature files (REQ-038): they take the key too.
    var named = $"features/{issue.Key.ToLowerInvariant()}-";
    refinement.Spec = refinement.Spec.Replace("features/new-", named, StringComparison.Ordinal);
    refinement.SubTasks = refinement.SubTasks
      .Select(t => new SubTask { Summary = t.Summary, Description = t.Description.Replace("features/new-", named, StringComparison.Ordinal), JiraKey = t.JiraKey })
      .ToList();
    await db.SaveChangesAsync(CancellationToken.None);
  }

  /// <summary>
  /// The agent reads the code and lists what is already there and what is to change (REQ-002 AC25, ADR-0073):
  /// before the first question, and again when the chat reaches the rules. A failure does not block the
  /// refinement; it goes on with the lists of the read before, if any.
  /// </summary>
  private async Task ResearchAsync(Refinement refinement, Ticket ticket, CancellationToken ct)
  {
    var answers = refinement.Answers;
    try
    {
      activities?.Step("Reading the code");
      var prompt = new RefinementPrompt(ticket, refinement.Step, answers, null, await ReadInstructionsAsync(ct), refinement.Context, Activity: activities?.Details);
      var head = await mirror.RefreshAsync(options.Value.BaseBranch, ct);
      var research = await agent.ResearchAsync(prompt, ct);
      answers.Existing = Clean(research.Existing);
      answers.Changes = Clean(research.Changes);
      answers.ResearchFailed = false;
      answers.ResearchedAt = refinement.Step;
      if (refinement.Step == RefinementStep.Idea)
      {
        // Kept for starting over (REQ-002 AC33, ADR-gzq6).
        answers.FirstRead = new FirstCodeRead { Key = FirstReadKey(head.Commit, ticket, refinement.Context), Existing = [.. answers.Existing], Changes = [.. answers.Changes] };
      }
    }
    catch (Exception e) when (!ct.IsCancellationRequested)
    {
      // The id, not the ticket key: text from the tracker or the developer never goes into the log.
      logger.LogWarning(e, "The refinement agent could not read the code for refinement {Id}", refinement.Id);
      answers.ResearchFailed = true;
    }
  }

  /// <summary>
  /// Takes the kept first read when the base branch's head, the ticket and the context are as they were
  /// (REQ-002 AC33, ADR-gzq6). Whether it was taken; a failing mirror leaves it to a new read.
  /// </summary>
  private async Task<bool> ReuseFirstReadAsync(Refinement refinement, Ticket ticket, CancellationToken ct)
  {
    if (refinement.Answers.FirstRead is not { } kept)
    {
      return false;
    }

    try
    {
      activities?.Step("Checking whether the code changed");
      var head = await mirror.RefreshAsync(options.Value.BaseBranch, ct);
      if (kept.Key != FirstReadKey(head.Commit, ticket, refinement.Context))
      {
        return false;
      }
    }
    catch (Exception e) when (!ct.IsCancellationRequested)
    {
      logger.LogWarning(e, "The mirror could not be refreshed before starting refinement {Id} over", refinement.Id);
      return false;
    }

    var answers = refinement.Answers;
    answers.Existing = [.. kept.Existing];
    answers.Changes = [.. kept.Changes];
    answers.ResearchFailed = false;
    answers.ResearchedAt = RefinementStep.Idea;
    return true;
  }

  /// <summary>What the first read depends on (ADR-gzq6): the base branch's head, the ticket's text and the context.</summary>
  internal static string FirstReadKey(string commit, Ticket ticket, IEnumerable<ContextItem> context)
  {
    var parts = new List<string> { commit, ticket.Summary, ticket.Description };
    parts.AddRange(ticket.AcceptanceCriteria);
    parts.AddRange(context.SelectMany(c => new[] { c.Kind.ToString(), c.Reference, c.Content }));
    // Each part with its length, so that no two different lists give the same text.
    var text = string.Concat(parts.Select(p => $"{p.Length}:{p}"));
    return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)));
  }

  /// <summary>At most this many lines per list of the code research (ADR-0073): a rough guide, not a plan.</summary>
  public const int MaxResearchLines = 8;

  private static List<string> Clean(IReadOnlyList<string> lines) =>
    lines.Select(l => l.Trim().TrimStart('-', '*', ' ').Trim()).Where(l => l.Length > 0).Distinct().Take(MaxResearchLines).ToList();

  private async Task<AgentTurn> AskAsync(Refinement refinement, Ticket ticket, CancellationToken ct)
  {
    var instructions = await ReadInstructionsAsync(ct);
    // ADR-0058: a new feature is named on the first turn after its idea is accepted.
    var nameFeature = refinement.NewFeature && refinement.TicketKey.Length == 0
      && refinement.FeatureSummary.Length == 0 && refinement.Answers.Idea.Trim().Length > 0;
    var rule = RefinementConversation.CurrentRule(refinement);
    activities?.Step(StepOf(refinement.Step, rule));
    var prompt = new RefinementPrompt(
      ticket, refinement.Step, refinement.Answers, rule, instructions,
      refinement.Context, RefinementConversation.MayGrill(refinement), nameFeature, activities?.Details);
    // REQ-002 AC24: the agent reads the mirror, so it holds the base branch's head, and exists, before the turn.
    await mirror.RefreshAsync(options.Value.BaseBranch, ct);
    var turn = await agent.NextAsync(prompt, ct);
    if (nameFeature)
    {
      refinement.FeatureSummary = FeatureName.Clean(turn.Name) ?? FeatureName.From(refinement.Answers.Idea);
    }

    return turn;
  }

  /// <summary>What the chat says the agent is doing while it writes its turn (REQ-002 AC29).</summary>
  internal static string StepOf(RefinementStep step, string? rule) => step switch
  {
    RefinementStep.Rules => "Writing the rules",
    RefinementStep.Examples when !string.IsNullOrWhiteSpace(rule) => $"Writing the examples for “{rule}”",
    RefinementStep.Examples => "Writing the examples",
    _ => "Thinking about the next question",
  };

  /// <summary>The ticket being refined; for a new feature without an issue yet, one made of its summary and description.</summary>
  /// <summary>A new feature's ticket with its current name (it is named once the idea is accepted); a ticket as it is.</summary>
  private static Ticket TicketOf(Refinement refinement, Ticket ticket) =>
    refinement.NewFeature && refinement.TicketKey.Length == 0 ? TicketOf(refinement) : ticket;

  private static Ticket TicketOf(Refinement refinement) =>
    new() { Key = "", Summary = refinement.FeatureSummary, Description = refinement.FeatureDescription };

  private static async Task<Ticket> TicketOfAsync(FactoryDbContext db, Refinement refinement, CancellationToken ct) =>
    refinement.NewFeature && refinement.TicketKey.Length == 0 ? TicketOf(refinement) : await RequireTicketAsync(db, refinement.TicketKey, ct);

  /// <summary>
  /// Whether an approval of the draft stopped half-way: it wrote the spec comment, a sub-task or a new feature's issue,
  /// and the draft cannot be edited until approving again finishes it. A new feature's issue left by a withdrawn
  /// approval (REQ-002 AC36, ADR-r836) does not count: approving again creates no second one.
  /// </summary>
  private static bool ApprovalUnfinished(Refinement refinement) =>
    refinement.SpecCommentId is not null || refinement.SubTasks.Any(t => t.JiraKey is not null)
    || (refinement.NewFeature && refinement.TicketKey.Length > 0 && refinement.WithdrawnAt is null);

  /// <summary>What the audit log names: the ticket key, or the new feature.</summary>
  private static string Subject(Refinement refinement) =>
    refinement.TicketKey.Length > 0 ? refinement.TicketKey : $"new feature {refinement.Id}";

  private async Task<string> ReadInstructionsAsync(CancellationToken ct)
  {
    var path = Path.Combine(config.Directory, "refinement", "system.md");
    return File.Exists(path) ? await File.ReadAllTextAsync(path, ct) : "";
  }

  private static IQueryable<Refinement> Latest(FactoryDbContext db, string ticketKey) =>
    db.Refinements.Where(r => r.TicketKey == ticketKey && r.TicketKey != "").OrderByDescending(r => r.Id);

  private static async Task<Refinement> RequireAsync(FactoryDbContext db, int id, CancellationToken ct) =>
    await db.Refinements.FirstOrDefaultAsync(r => r.Id == id, ct) ?? throw new KeyNotFoundException($"Refinement {id} does not exist");

  private static async Task<Ticket> RequireTicketAsync(FactoryDbContext db, string key, CancellationToken ct) =>
    await db.Tickets.AsNoTracking().FirstOrDefaultAsync(t => t.Key == key, ct) ?? throw new KeyNotFoundException($"Ticket {key} is not synced from Jira");
}
