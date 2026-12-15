using Factory.Core.Bundles;
using Factory.Core.Configuration;
using Factory.Core.Domain;
using Factory.Core.Execution;
using Factory.Core.Guard;
using Factory.Core.Ports;
using Factory.Core.Review;
using Factory.Core.Runs;

namespace Factory.Web.Hosting;

/// <summary>
/// The critic rounds before the pull request (REQ-mj26, ADR-z93g): the critics review the verified patch, the
/// implementer fixes what code can decide, and what only a person can decide is escalated with its reason.
/// </summary>
public sealed partial class NightRunner
{
  /// <summary>What the critic rounds of one run work with.</summary>
  /// <param name="Bundle">The run's bundle request; each round adds its findings and the change so far.</param>
  /// <param name="Hidden">The hidden scenarios, only to check that no round's bundle holds one (QUAL-002).</param>
  /// <param name="GuardedPaths">The acceptance files the patch guard protects (REQ-qj87 AC9).</param>
  /// <param name="Trajectory">The run's trajectory so far; each round adds its own.</param>
  private sealed record CriticRun(
    Run Run,
    Ticket Ticket,
    Refinement? Refinement,
    FactoryConfig Factory,
    RunTypeConfig RunType,
    SourceSnapshot Source,
    IExecutor Executor,
    VerifyChecks Checks,
    IExecutionProgress Tracker,
    BundleRequest Bundle,
    IReadOnlyList<string> Hidden,
    IReadOnlyCollection<string>? GuardedPaths,
    IReadOnlyList<string> ImpactFiles,
    IReadOnlyList<string> Trajectory);

  /// <summary>How a fix round ended: kept, discarded with a reason, or without a change.</summary>
  private sealed record FixOutcome(string? Discarded, bool Unchanged, string AgentNotes);

  /// <summary>
  /// Reviews the run's verified patch and runs fix rounds until no finding is left for the implementer, the run type's
  /// rounds are used up, or a round changed nothing, failed or changed what a person must see (REQ-mj26 AC2 to AC8).
  /// <paramref name="result"/> ends with the last kept patch and its verification, the rounds and the escalations.
  /// </summary>
  private async Task CriticRoundsAsync(CriticRun critic, RunResult result, CancellationToken ct)
  {
    var trajectory = critic.Trajectory.ToList();
    var ofRun = new List<Escalation>();
    var record = new CriticRound { Round = 0, Outcome = CriticRules.Reviewed };
    var round = 0;
    var last = false;
    List<Escalation> escalated = [];
    List<CriticFinding> toFix = [];
    while (true)
    {
      critic.Tracker.Phase(RunProgress.Phases.Critics);
      DiffReview reviewed;
      try
      {
        reviewed = await review.ReviewDiffAsync(critic.Factory, result.Patch, critic.Source.Path, critic.Source.Commit, critic.Refinement, critic.Ticket, FolderName(critic.Run.Id, round), ct);
      }
      catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
      {
        // The critics are a help, not a gate: the verified patch goes on to the pull request and its review (REQ-mj26 AC5).
        log.LogWarning(e, "The critics could not review round {Round} of run {RunId}", round, critic.Run.Id);
        record.Outcome = CriticRules.NotReviewed + OneLine(e.Message);
        result.CriticRounds.Add(record);
        Conclude(result, escalated, toFix, CriticRules.ReviewFailed(round), ofRun);
        break;
      }

      var routed = reviewed.Hunks.SelectMany(h => h.Kept.Select(k => CriticRules.Route(new CriticFinding(h.Hunk.FilePath, k), critic.Factory.RiskZones))).ToList();
      toFix = routed.Where(r => r.Route == CriticRoute.Fix).Select(r => r.Finding).ToList();
      escalated = routed.Where(r => r.Route == CriticRoute.Escalate).Select(r => CriticRules.EscalationOf(r.Finding, r.Why!)).ToList();
      record.Kept = routed.Count;
      result.CriticRounds.Add(record);

      if (toFix.Count == 0 || round == critic.RunType.CriticRounds || last)
      {
        Conclude(result, escalated, toFix, CriticRules.StillReported(round), ofRun);
        break;
      }

      record.SentToFix = toFix.Count;
      round++;
      var before = result.Patch;
      var outcome = await FixRoundAsync(critic, round, toFix, result, trajectory, ct);
      if (outcome.Discarded is { } why)
      {
        result.CriticRounds.Add(new CriticRound { Round = round, Outcome = CriticRules.Discarded + why, AgentNotes = outcome.AgentNotes });
        Conclude(result, escalated, toFix, CriticRules.RoundFailed(round, why), ofRun);
        break;
      }

      if (outcome.Unchanged)
      {
        result.CriticRounds.Add(new CriticRound { Round = round, Outcome = CriticRules.Unchanged, AgentNotes = outcome.AgentNotes });
        Conclude(result, escalated, toFix, CriticRules.LeftUnchanged(round), ofRun);
        break;
      }

      // A change to tests or to a public API stays, but a person must see it: the critics review once more, then stop.
      var changes = CriticRules.ChangeEscalations(round, before, result.Patch);
      ofRun.AddRange(changes.Select(CriticRules.EscalationOfRun));
      last = changes.Count > 0;
      record = new CriticRound { Round = round, Outcome = last ? string.Join("; ", changes) : CriticRules.Fixed, AgentNotes = outcome.AgentNotes };
    }

    if (round > 0)
    {
      result.TrajectoryPath = trajectories.Write(critic.Run.Id, trajectory);
    }

    await audit.RecordAsync(Actor, "run.critics", $"run {critic.Run.Id}", $"{round} fix rounds, {result.Escalations.Count} escalated", ct);
  }

  // The findings a person decides: those escalated at the last review, those the implementer was to fix (with why
  // they are left), and the run's own (REQ-mj26 AC6, AC7).
  private static void Conclude(RunResult result, IEnumerable<Escalation> escalated, IEnumerable<CriticFinding> left, string why, IEnumerable<Escalation> ofRun) =>
    result.Escalations = [.. escalated, .. left.Select(f => CriticRules.EscalationOf(f, why)), .. ofRun];

  /// <summary>
  /// One fix round (REQ-mj26 AC4, AC5): the run's executor on the change so far with the findings, then the patch guard
  /// and verification. A kept round replaces the result's patch and verification; a discarded one changes neither.
  /// The round's tokens, time and trajectory count toward the run either way.
  /// </summary>
  private async Task<FixOutcome> FixRoundAsync(CriticRun critic, int round, IReadOnlyList<CriticFinding> findings, RunResult result, List<string> trajectory, CancellationToken ct)
  {
    var before = result.Patch;
    var runId = critic.Run.Id;
    ExecutionResult execution;
    try
    {
      critic.Tracker.Phase(RunProgress.Phases.Bundle);
      var stored = bundles.Create(critic.Bundle with { Critic = new CriticRoundInput(round, before, CriticRules.Markdown(findings)) }, critic.Factory, critic.Hidden);
      var workspace = new WorkspaceInfo(Fresh("workspaces", FolderName(runId, round)), options.Value.BaseBranch, critic.Source.Commit, critic.Source.Path, before);
      execution = await ExecuteAsync(critic.Executor, stored.Bundle, workspace, critic.Tracker, ct);
    }
    catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
    {
      log.LogWarning(e, "Critic round {Round} of run {RunId} failed", round, runId);
      return new FixOutcome(OneLine($"the round could not run: {e.Message}"), false, "");
    }

    Account(result, execution, trajectory);
    var notes = string.Join('\n', execution.Report.OpenQuestions.Select(q => q.ReplaceLineEndings(" ")));
    if (execution.Status != ExecutionStatus.Succeeded)
    {
      return new FixOutcome(OneLine(FailureReasons.Of(execution) ?? $"the agent ended {execution.Status}"), false, notes);
    }

    var patch = execution.Patch;
    if (patch == before)
    {
      return new FixOutcome(null, true, notes);
    }

    critic.Tracker.Phase(RunProgress.Phases.Guard);
    var guard = PatchGuard.Check(patch, critic.RunType, critic.GuardedPaths);
    if (guard.Rejected)
    {
      return new FixOutcome(OneLine($"the patch guard rejected it ({string.Join("; ", guard.Findings.Where(f => f.Severity == GuardSeverity.Reject))})"), false, notes);
    }

    critic.Tracker.Phase(RunProgress.Phases.Verify);
    var verification = await VerifyPatchAsync(critic.Source, patch, critic.Checks, FolderName(runId, round), ct);
    var probe = new RunResult();
    if (!RecordVerification(probe, verification, patch, critic.Checks))
    {
      return new FixOutcome(OneLine(probe.Summary.Trim()), false, notes);
    }

    RecordVerification(result, verification, patch, critic.Checks);
    result.Patch = patch;
    result.GuardFindings = guard.Findings.Select(f => f.ToString()).ToList();
    result.UnplannedFiles = UnplannedFiles.Of(patch, critic.ImpactFiles);
    // The round's reasons are the newer ones (REQ-4gb8): they come first, and the first note of a file is kept.
    result.ChangeNotes = ChangeNotes.Of(patch, [.. execution.Report.ChangeNotes, .. result.ChangeNotes]);
    return new FixOutcome(null, false, notes);
  }

  // A round's tokens and time are the run's (REQ-mj26 AC8); a source the run already counts is added to.
  private static void Account(RunResult result, ExecutionResult execution, List<string> trajectory)
  {
    foreach (var usage in execution.TokenUsage)
    {
      if (result.TokenUsage.FirstOrDefault(u => u.Source == usage.Source) is { } counted)
      {
        counted.Tokens += usage.Tokens;
      }
      else
      {
        result.TokenUsage.Add(new TokenUsage { Source = usage.Source, Tokens = usage.Tokens });
      }
    }

    result.Duration += execution.Duration;
    trajectory.AddRange(execution.Trajectory);
  }

  private static string OneLine(string text)
  {
    var line = text.ReplaceLineEndings(" ").Trim();
    return line.Length <= 300 ? line : line[..299].TrimEnd() + "…";
  }
}
