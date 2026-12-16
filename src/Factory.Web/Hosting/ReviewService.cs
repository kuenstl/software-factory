using Factory.Core;
using Factory.Core.Audit;
using Factory.Core.Configuration;
using Factory.Core.Domain;
using Factory.Core.Outbound;
using Factory.Core.Ports;
using Factory.Core.Refinement;
using Factory.Core.Review;
using Factory.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Factory.Web.Hosting;

/// <summary>A factory pull request on the review board with its latest review and findings.</summary>
/// <param name="Run">The night run that opened the pull request, if the factory still knows it (REQ-026 AC10).</param>
/// <param name="FixRuns">The review fix runs of the pull request, oldest first, with their results (REQ-nj7d AC7).</param>
/// <param name="FixOffered">Whether the configuration names a review fix run type (REQ-nj7d AC1).</param>
/// <param name="AcceptanceFiles">The paths that grade the pull request's runs (REQ-qj87 AC9); findings on them are left to a
/// person (REQ-nj7d AC10).</param>
public sealed record BoardEntry(PullRequest PullRequest, PullRequestReview? Review, IReadOnlyList<ReviewFinding> Findings, Run? Run = null, IReadOnlyList<Run>? FixRuns = null, bool FixOffered = false, IReadOnlyCollection<string>? AcceptanceFiles = null)
{
  /// <summary><see cref="FixRuns"/>, never <c>null</c>.</summary>
  public IReadOnlyList<Run> FixRunsOrNone => FixRuns ?? [];

  /// <summary>The latest review fix run, if any.</summary>
  public Run? LatestFix => FixRunsOrNone.Count > 0 ? FixRunsOrNone[^1] : null;

  /// <summary>The findings a review fix can take now (REQ-nj7d business rules).</summary>
  public IReadOnlyList<ReviewFinding> LeftToFix => ReviewFix.LeftToFix(Findings, PushedFixRuns, AcceptanceFiles);

  /// <summary>The accepted findings on the factory's acceptance files, which a review fix does not take (REQ-nj7d AC10).</summary>
  public IReadOnlyList<ReviewFinding> OnAcceptanceFiles => ReviewFix.OnAcceptanceFiles(Findings, PushedFixRuns, AcceptanceFiles);

  private HashSet<int> PushedFixRuns => FixRunsOrNone.Where(r => r.Status == RunStatus.Succeeded).Select(r => r.Id).ToHashSet();

  /// <summary>How the board refuses a fix whose findings are all about the factory's acceptance files (REQ-nj7d AC10).</summary>
  public const string OnlyAcceptanceFiles = "about the factory's acceptance files";

  /// <summary>
  /// Why a review fix cannot start now, or <c>null</c> when it can (REQ-nj7d AC2). The board shows the button only
  /// when the fix is offered at all.
  /// </summary>
  public string? FixRefusal =>
    !FixOffered ? "run-types.yaml names no reviewFixRunType"
    : Run is null ? $"The factory has no run of pull request #{PullRequest.Id}"
    : LatestFix is { Status: RunStatus.Planned or RunStatus.Running } busy ? $"Review fix run {busy.Id} of pull request #{PullRequest.Id} is still {busy.Status.ToString().ToLowerInvariant()}"
    : LeftToFix.Count == 0 && OnAcceptanceFiles.Count > 0
      ? $"Every accepted finding of pull request #{PullRequest.Id} is {OnlyAcceptanceFiles}, which grade its runs; change them by hand on the branch"
    : LeftToFix.Count == 0 ? $"Pull request #{PullRequest.Id} has no accepted finding left to fix"
    : null;
}

/// <summary>The critics' review of one diff: hunks in board order with their kept findings, and the files it read.</summary>
/// <param name="Dropped">Findings only one pass reported.</param>
/// <param name="Files">The new version of the files the diff changes; empty when the diff did not apply.</param>
public sealed record DiffReview(IReadOnlyList<(ReviewedHunk Hunk, IReadOnlyList<ProposedFinding> Kept)> Hunks, int Dropped, IReadOnlyDictionary<string, string> Files);

/// <summary>
/// The risk-based review (REQ-007): hunks with context, tiers, two reviewer
/// passes, agreed findings, decisions and posting through the
/// <see cref="OutboundWriter"/>. Never merges anything.
/// </summary>
public sealed class ReviewService(
  IDbContextFactory<FactoryDbContext> contexts,
  ISourceControl bitbucket,
  IHunkReviewer reviewer,
  IPatchedFiles patchedFiles,
  IMainCheck mainCheck,
  ISourceMirror mirror,
  FactoryConfigSource config,
  OutboundWriter outbound,
  IAuditLog audit,
  IOptions<FactoryOptions> options,
  IHostEnvironment environment,
  TimeProvider time)
{
  /// <summary>Branches the factory pushes; only their pull requests are reviewed.</summary>
  public const string BranchPrefix = "factory/";

  private RepositoryRef Repo => new(options.Value.Repository.Owner, options.Value.Repository.Name);

  /// <summary>Open factory pull requests, newest first, with their reviews.</summary>
  public async Task<IReadOnlyList<BoardEntry>> LoadBoardAsync(CancellationToken ct = default)
  {
    var pullRequests = (await bitbucket.ListPullRequestsAsync(Repo, ct))
      .Where(p => p.State == PullRequestState.Open && p.FromBranch.StartsWith(BranchPrefix, StringComparison.Ordinal))
      .ToList();
    var ids = pullRequests.Select(p => p.Id).ToList();
    await using var db = await contexts.CreateDbContextAsync(ct);
    var reviews = await db.PullRequestReviews.AsNoTracking().Where(r => r.ProjectKey == Repo.ProjectKey && r.RepositorySlug == Repo.Slug && ids.Contains(r.PullRequestId)).ToListAsync(ct);
    var findings = await db.ReviewFindings.AsNoTracking().Where(f => f.ProjectKey == Repo.ProjectKey && f.RepositorySlug == Repo.Slug && ids.Contains(f.PullRequestId)).ToListAsync(ct);
    var runs = await db.Runs.AsNoTracking().Include(r => r.Result).Where(r => r.Result!.PullRequestId != null && ids.Contains(r.Result.PullRequestId!.Value)).ToListAsync(ct);
    var openers = runs.Where(r => r.FixOfRunId == null).ToList();
    // A review fix run names its pull request only once it pushed; one still planned is found by the run it fixes.
    var openerIds = openers.Select(r => r.Id).ToList();
    var fixRuns = await db.Runs.AsNoTracking().Include(r => r.Result).Where(r => r.FixOfRunId != null && openerIds.Contains(r.FixOfRunId!.Value)).OrderBy(r => r.Id).ToListAsync(ct);
    var offered = (await config.LoadAsync(ct)).Config?.ReviewFixRunType is not null;
    var refinementIds = openers.Where(r => r.RefinementId is not null).Select(r => r.RefinementId!.Value).ToList();
    var refinements = await db.Refinements.AsNoTracking().Where(r => refinementIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id, ct);
    return pullRequests
      .Select(p =>
      {
        var opener = openers.FirstOrDefault(r => r.Result!.PullRequestId == p.Id && r.Result.Branch == p.FromBranch);
        return new BoardEntry(
          p,
          reviews.FirstOrDefault(r => r.PullRequestId == p.Id),
          findings.Where(f => f.PullRequestId == p.Id).OrderBy(f => f.HunkIndex).ThenBy(f => f.Line).ToList(),
          opener,
          opener is null ? [] : fixRuns.Where(r => r.FixOfRunId == opener.Id).ToList(),
          offered,
          // With hidden scenarios off, nothing of the refinement grades the fix (REQ-038 AC10), so every finding is the agent's.
          options.Value.Scenarios.Hidden && opener?.RefinementId is { } refinementId && refinements.TryGetValue(refinementId, out var refinement)
            ? AcceptanceSuites.GuardedPaths(refinement, options.Value.Scenarios, opener.TicketKey)
            : null);
      })
      .ToList();
  }

  /// <summary>One open factory pull request of the board, or <c>null</c> (REQ-nj7d AC2).</summary>
  public async Task<BoardEntry?> LoadEntryAsync(int pullRequestId, CancellationToken ct = default) =>
    (await LoadBoardAsync(ct)).FirstOrDefault(e => e.PullRequest.Id == pullRequestId);

  /// <summary>
  /// Checks an open factory pull request against the base branch's head (REQ-s7r2 AC2), or returns <c>null</c>
  /// when it is not an open factory pull request (AC5). Writes nothing outside the data directory.
  /// </summary>
  public async Task<MainCheck?> CheckMainAsync(int pullRequestId, CancellationToken ct = default)
  {
    var pullRequest = await bitbucket.GetPullRequestAsync(Repo, pullRequestId, ct);
    if (pullRequest is not { State: PullRequestState.Open } || !pullRequest.FromBranch.StartsWith(BranchPrefix, StringComparison.Ordinal))
    {
      return null;
    }

    var diff = await bitbucket.GetPullRequestDiffAsync(Repo, pullRequestId, ct);
    Run? run;
    await using (var db = await contexts.CreateDbContextAsync(ct))
    {
      run = await db.Runs.AsNoTracking().Include(r => r.Result).FirstOrDefaultAsync(r => r.FixOfRunId == null && r.Result!.PullRequestId == pullRequestId && r.Result.Branch == pullRequest.FromBranch, ct);
    }

    var source = await mirror.RefreshAsync(options.Value.BaseBranch, ct);
    var baseCommit = run?.Result?.BaseCommit is { Length: > 0 } commit ? commit : source.Commit;
    var checkout = FreshDirectory("main-check", $"pr-{pullRequestId}");
    try
    {
      return await mainCheck.CheckAsync(source.Path, baseCommit, source.Commit, diff, checkout, ct);
    }
    finally
    {
      NightRunner.DeleteQuietly(checkout);
    }
  }

  /// <summary>Reviews a pull request (REQ-007 AC1–AC4, AC11) and auto-posts per tier (AC13).</summary>
  public async Task<PullRequestReview> ReviewAsync(int pullRequestId, string actor, CancellationToken ct = default)
  {
    var factory = (await config.LoadAsync(ct)).RequireValid();
    var pullRequest = await bitbucket.GetPullRequestAsync(Repo, pullRequestId, ct) ?? throw new KeyNotFoundException($"Pull request #{pullRequestId} does not exist");
    var diff = await bitbucket.GetPullRequestDiffAsync(Repo, pullRequestId, ct);

    Run? run;
    Refinement? refinement;
    Ticket? ticket;
    await using (var db = await contexts.CreateDbContextAsync(ct))
    {
      // The run that opened the pull request, not a review fix run of it (REQ-nj7d business rules).
      run = await db.Runs.AsNoTracking().Include(r => r.Result).FirstOrDefaultAsync(r => r.FixOfRunId == null && r.Result!.PullRequestId == pullRequestId && r.Result.Branch == pullRequest.FromBranch, ct);
      refinement = run?.RefinementId is { } refinementId ? await db.Refinements.AsNoTracking().FirstOrDefaultAsync(r => r.Id == refinementId, ct) : null;
      ticket = run is null ? null : await db.Tickets.AsNoTracking().FirstOrDefaultAsync(t => t.Key == run.TicketKey, ct);
    }

    var source = await mirror.RefreshAsync(options.Value.BaseBranch, ct);
    var baseCommit = run?.Result?.BaseCommit is { Length: > 0 } commit ? commit : source.Commit;
    var reviewed = await ReviewDiffAsync(factory, diff, source.Path, baseCommit, refinement, ticket, $"pr-{pullRequestId}", ct);

    var review = await SaveAsync(pullRequest, run, reviewed, ct);
    var keptCount = reviewed.Hunks.Sum(r => r.Kept.Count);
    await audit.RecordAsync(actor, "review.run", $"{Repo} #{pullRequestId}", $"{reviewed.Hunks.Count} hunks, {keptCount} findings kept, {reviewed.Dropped} dropped", ct);

    var autoTiers = factory.AutoPostTiers.Select(ReviewRules.ToRisk).ToHashSet();
    if (autoTiers.Count > 0)
    {
      await PostAsync(pullRequestId, NightRunner.Actor, f => autoTiers.Contains(f.Tier) && f.Status is FindingStatus.Open or FindingStatus.Accepted, ct);
    }

    return review;
  }

  /// <summary>
  /// The critics' review of one diff against <paramref name="baseCommit"/> (REQ-007 AC1–AC4, AC8–AC10): hunks with
  /// their context and spec section, two reviewer passes, the agreed findings and each hunk's tier, highest risk
  /// first. The review station runs it on a pull request; the critic rounds on a run's patch before there is one
  /// (REQ-mj26 AC2). Writes nothing outside the data directory.
  /// </summary>
  /// <param name="sourceRepository">The local source mirror, which holds <paramref name="baseCommit"/>.</param>
  /// <param name="checkout">The name of the scratch checkout under <c>review/</c>, removed when the files are read.</param>
  public async Task<DiffReview> ReviewDiffAsync(FactoryConfig factory, string diff, string sourceRepository, string baseCommit, Refinement? refinement, Ticket? ticket, string checkout, CancellationToken ct = default)
  {
    var folder = FreshDirectory("review", checkout);
    IReadOnlyDictionary<string, string> files;
    try
    {
      files = await patchedFiles.ReadAsync(sourceRepository, baseCommit, diff, folder, ct);
    }
    finally
    {
      NightRunner.DeleteQuietly(folder); // the files are read; the checkout only fills the disk
    }

    var instructions = await InstructionsAsync(factory, ct);
    var hunks = DiffHunks.Parse(diff);
    var paths = hunks.Select(h => h.FilePath).Distinct().ToList();

    var reviewed = new List<(ReviewedHunk Hunk, IReadOnlyList<ProposedFinding> Kept)>();
    var dropped = 0;
    foreach (var hunk in hunks)
    {
      var (from, to) = hunk.ChangedNewLines;
      var context = files.TryGetValue(hunk.FilePath, out var content)
        ? CodeContext.Find(content.Replace("\r", "").Split('\n'), from, to)
        : new HunkContext(null, from, to, hunk.Text);
      var spec = ReviewRules.SpecSection(refinement?.Spec ?? "", hunk.Text + "\n" + context.Text);
      var criteria = ticket?.AcceptanceCriteria ?? [];
      var first = await reviewer.ReviewAsync(new HunkReviewRequest(1, instructions, hunk.FilePath, hunk.Text, context.Text, spec, criteria), ct);
      var second = await reviewer.ReviewAsync(new HunkReviewRequest(2, instructions, hunk.FilePath, hunk.Text, context.Text, spec, criteria), ct);
      var (kept, droppedHere) = ReviewRules.Agree(first.Findings, second.Findings);
      dropped += droppedHere;

      RiskTier? reviewerTier = first.Tier is null ? second.Tier : second.Tier is null ? first.Tier : (RiskTier)Math.Max((int)first.Tier.Value, (int)second.Tier.Value);
      var decision = ReviewRules.Tier(hunk.FilePath, factory.RiskZones, reviewerTier, hunk.ChangedLines);
      reviewed.Add((new ReviewedHunk
      {
        FilePath = hunk.FilePath,
        Diff = hunk.Text,
        ContextName = context.Name ?? "",
        Context = context.Text,
        Tier = decision.Tier,
        TierSource = decision.Source,
        ReviewerTier = reviewerTier,
        Categories = kept.Select(f => f.Category).Concat(first.Categories.Intersect(second.Categories)).Distinct().ToList(),
        Signals = ReviewRules.Signals(hunk, paths).ToList(),
        ChangedLines = hunk.ChangedLines,
        FromLine = from,
        ToLine = to,
        SpecSection = spec,
      }, kept));
    }

    var ordered = reviewed
      .OrderByDescending(r => r.Hunk.Tier)
      .ThenByDescending(r => r.Kept.Count)
      .ThenByDescending(r => r.Hunk.ChangedLines)
      .ThenBy(r => r.Hunk.FilePath, StringComparer.Ordinal)
      .ToList();
    return new DiffReview(ordered, dropped, files);
  }

  /// <summary>Accepts or dismisses a finding that is not posted yet (REQ-007 AC5).</summary>
  public async Task DecideAsync(int findingId, bool accept, string user, CancellationToken ct = default)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    var finding = await db.ReviewFindings.SingleAsync(f => f.Id == findingId, ct);
    if (finding.Status is FindingStatus.Posted or FindingStatus.Fixed)
    {
      throw new InvalidOperationException(finding.Status == FindingStatus.Posted ? "The finding is already posted" : "A review fix of the finding is already pushed");
    }

    finding.Status = accept ? FindingStatus.Accepted : FindingStatus.Dismissed;
    finding.DecidedBy = user;
    await db.SaveChangesAsync(ct);
    await audit.RecordAsync(user, accept ? "review.accept" : "review.dismiss", $"{Repo} #{finding.PullRequestId}", $"{finding.FilePath}:{finding.Line} {finding.Reason}", ct);
  }

  /// <summary>Posts the accepted findings as line comments (REQ-007 AC6, AC12).</summary>
  /// <returns>How many comments were posted.</returns>
  public Task<int> PostAcceptedAsync(int pullRequestId, string user, CancellationToken ct = default) =>
    PostAsync(pullRequestId, user, f => f.Status == FindingStatus.Accepted, ct);

  /// <summary>The comment text: severity first, then the reason, the tier and the category.</summary>
  public static string CommentOf(ReviewFinding finding) =>
    $"{finding.Severity}: {finding.Reason}\n\n_Factory review · tier {finding.Tier.ToString().ToLowerInvariant()} · {finding.Category}_";

  private async Task<int> PostAsync(int pullRequestId, string actor, Func<ReviewFinding, bool> which, CancellationToken ct)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    var findings = (await db.ReviewFindings
      .Where(f => f.ProjectKey == Repo.ProjectKey && f.RepositorySlug == Repo.Slug && f.PullRequestId == pullRequestId && f.PostedCommentId == null)
      .ToListAsync(ct)).Where(which).OrderBy(f => f.HunkIndex).ThenBy(f => f.Line).ToList();
    if (findings.Count == 0)
    {
      return 0;
    }

    // Anchored on the line the diff shows (added or context); a line the diff does not show
    // gets a general comment that names it, since source control refuses such an anchor.
    var hunks = DiffHunks.Parse(await bitbucket.GetPullRequestDiffAsync(Repo, pullRequestId, ct));
    foreach (var finding in findings)
    {
      var anchor = DiffHunks.AnchorOf(hunks, finding.FilePath, finding.Line);
      var text = anchor is null ? $"`{finding.FilePath}` line {finding.Line}\n\n{CommentOf(finding)}" : CommentOf(finding);
      var comment = await outbound.PostPullRequestCommentAsync(actor, Repo, pullRequestId, text, anchor, ct);
      finding.Status = FindingStatus.Posted;
      finding.PostedCommentId = comment.Id;
      finding.PostedBy = actor;
      await db.SaveChangesAsync(ct);
    }

    return findings.Count;
  }

  private async Task<PullRequestReview> SaveAsync(PullRequest pullRequest, Run? run, DiffReview reviewed, CancellationToken ct)
  {
    var hunks = reviewed.Hunks;
    var now = time.GetUtcNow();
    await using var db = await contexts.CreateDbContextAsync(ct);
    var review = await db.PullRequestReviews.FirstOrDefaultAsync(r => r.ProjectKey == Repo.ProjectKey && r.RepositorySlug == Repo.Slug && r.PullRequestId == pullRequest.Id, ct);
    if (review is null)
    {
      review = new PullRequestReview { ProjectKey = Repo.ProjectKey, RepositorySlug = Repo.Slug, PullRequestId = pullRequest.Id };
      db.PullRequestReviews.Add(review);
    }

    review.Title = pullRequest.Title;
    review.FromBranch = pullRequest.FromBranch;
    review.RunId = run?.Id;
    review.TicketKey = run?.TicketKey ?? "";
    review.Hunks = hunks.Select(h => h.Hunk).ToList();
    review.DroppedFindings = reviewed.Dropped;
    review.ReviewedAt = now;

    // A new review replaces the open findings; decided and posted ones stay (REQ-007 AC11).
    var existing = await db.ReviewFindings.Where(f => f.ProjectKey == Repo.ProjectKey && f.RepositorySlug == Repo.Slug && f.PullRequestId == pullRequest.Id).ToListAsync(ct);
    db.ReviewFindings.RemoveRange(existing.Where(f => f.Status == FindingStatus.Open));
    var decided = existing.Where(f => f.Status != FindingStatus.Open).ToList();

    // The new review may order the hunks differently: decided findings follow their file and line.
    foreach (var finding in decided)
    {
      finding.HunkIndex = HunkOf(review.Hunks, finding.FilePath, finding.Line);
    }

    // A posted finding whose lines the pull request no longer has was acted on (REQ-007 AC15, ADR-h9xg); a review
    // that could not read the files says nothing about them.
    if (reviewed.Files.Count > 0)
    {
      var changed = review.Hunks.Select(h => h.FilePath).ToHashSet(StringComparer.Ordinal);
      foreach (var finding in decided.Where(f => f.Status == FindingStatus.Posted && f.ActedOnAt is null && FindingOutcome.ActedOn(f.Snippet, f.FilePath, reviewed.Files, changed)))
      {
        finding.ActedOnAt = now;
      }
    }

    var escalations = run?.Result?.Escalations ?? [];
    foreach (var (hunk, index) in hunks.Select((h, i) => (h, i)))
    {
      foreach (var finding in hunk.Kept.Where(k => !decided.Any(d => d.FilePath == hunk.Hunk.FilePath && d.Line == k.Line && d.Reason == k.Reason)))
      {
        db.ReviewFindings.Add(new ReviewFinding
        {
          ProjectKey = Repo.ProjectKey,
          RepositorySlug = Repo.Slug,
          PullRequestId = pullRequest.Id,
          FilePath = hunk.Hunk.FilePath,
          Line = finding.Line,
          Tier = hunk.Hunk.Tier,
          Severity = finding.Severity,
          Confidence = finding.Confidence,
          Reason = finding.Reason,
          Category = finding.Category,
          HunkIndex = index,
          Status = FindingStatus.Open,
          CreatedAt = now,
          // What the critic rounds left to a person says why (REQ-mj26 AC9).
          Escalation = escalations.FirstOrDefault(e => CriticRules.Matches(e, hunk.Hunk.FilePath, finding.Line, finding.Category))?.Why,
          Snippet = reviewed.Files.TryGetValue(hunk.Hunk.FilePath, out var content) ? FindingOutcome.Snippet(content, finding.Line) : "",
        });
      }
    }

    await db.SaveChangesAsync(ct);
    return review;
  }

  /// <summary>The board index of the hunk that holds a line: the hunk around it, else the nearest in the same file, else -1.</summary>
  public static int HunkOf(IReadOnlyList<ReviewedHunk> hunks, string path, int line) =>
    hunks.Select((h, i) => (Hunk: h, Index: i))
      .Where(x => x.Hunk.FilePath == path)
      .OrderBy(x => line < x.Hunk.FromLine ? x.Hunk.FromLine - line : line > x.Hunk.ToLine ? line - x.Hunk.ToLine : 0)
      .Select(x => x.Index)
      .DefaultIfEmpty(-1)
      .First();

  private static async Task<string> InstructionsAsync(FactoryConfig factory, CancellationToken ct)
  {
    var folder = Path.Combine(factory.Directory, "review");
    var parts = new List<string> { await File.ReadAllTextAsync(Path.Combine(folder, "reviewer.md"), ct) };
    var skills = Path.Combine(folder, "skills");
    if (Directory.Exists(skills))
    {
      foreach (var skill in Directory.EnumerateFiles(skills, "*.md").Order(StringComparer.Ordinal))
      {
        parts.Add(await File.ReadAllTextAsync(skill, ct));
      }
    }

    return string.Join("\n\n", parts);
  }

  private string FreshDirectory(string folder, string name)
  {
    var path = Path.Combine(Path.GetFullPath(options.Value.DataDirectory, environment.ContentRootPath), folder, name);
    if (Directory.Exists(path))
    {
      Directory.Delete(path, recursive: true);
    }

    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    return path;
  }
}
