using System.Reflection;
using System.Text.Json;
using Factory.Core.Bundles;
using Factory.Core.Execution;

namespace Factory.Executors.Fake;

/// <summary>
/// Returns a canned patch and run report for the demo repository
/// (<c>samples/demo-repo</c>), without an agent. Used in demo mode and tests
/// (REQ-001). A ticket with a file <c>Fake/Patches/&lt;ticket key&gt;.diff</c>
/// succeeds with that patch; a ticket with a file <c>Fake/Reports/&lt;ticket key&gt;.md</c> (a run
/// report, e.g. the tech-debt scan of ACME-106) succeeds with that report and no patch (REQ-025);
/// a run type that denies <c>write</c> never gets a canned patch (REQ-028);
/// a review fix run (REQ-nj7d) succeeds only with <c>Fake/Patches/&lt;ticket key&gt;.&lt;run type&gt;.diff</c>, which applies
/// on top of the pull request; a critic round (REQ-mj26 AC11) has no canned fix, returns the change so far it started from
/// and says so in its report; <c>Fake/Notes/&lt;ticket key&gt;[.&lt;run type&gt;].md</c> holds the agent's reasons per file (REQ-4gb8);
/// any other ticket ends <see cref="ExecutionStatus.Blocked"/>
/// with an open question, as a real agent should when it cannot proceed.
/// </summary>
/// <param name="stepDelay">
/// How long each trajectory line waits before the next, so a demo run's page shows its progress
/// (REQ-006 AC11). Zero, the default, answers at once, as tests need.
/// </param>
/// <param name="time">The clock the delay waits on.</param>
public sealed class FakeExecutor(TimeSpan stepDelay = default, TimeProvider? time = null) : IExecutor
{
  /// <summary>The phase the fake reports while it "works".</summary>
  public const string WorkingPhase = "agent working";

  public const string ExecutorName = "fake";

  private static readonly TimeSpan CannedDuration = TimeSpan.FromMinutes(7);

  public string Name => ExecutorName;

  /// <summary>The fake needs nothing on top of the run's timeout; its step delay is seconds.</summary>
  public TimeSpan Overhead => TimeSpan.Zero;

  /// <summary>The ticket keys that have a canned patch.</summary>
  public static IReadOnlyList<string> CannedTickets { get; } = typeof(FakeExecutor).Assembly
    .GetManifestResourceNames()
    .Where(n => n.StartsWith(ResourcePrefix, StringComparison.Ordinal) && n.EndsWith(".diff", StringComparison.Ordinal))
    .Select(n => n[ResourcePrefix.Length..^".diff".Length].Split('.')[0])
    .Distinct()
    .Order(StringComparer.Ordinal)
    .ToList();

  private static string ResourcePrefix => typeof(FakeExecutor).Namespace + ".Patches.";

  public async Task<ExecutionResult> ExecuteAsync(ContextBundle bundle, WorkspaceInfo workspace, IExecutionProgress progress, CancellationToken ct)
  {
    ct.ThrowIfCancellationRequested();
    var manifest = bundle.Manifest;
    if (manifest.CriticRound is { } round)
    {
      var unchanged = Unchanged(manifest, round, workspace.StartPatch);
      await ReplayAsync(unchanged, progress, ct);
      return unchanged with { Model = manifest.Model };
    }

    // A run type that may not write (triage, tech-debt scan, retrospective) gets no canned patch: the guard would reject it (REQ-028 AC5).
    var patch = manifest.DeniedTools.Contains("write") ? null
      : manifest.FixesPullRequest is not null ? Resource($"{manifest.TicketKey}.{manifest.RunType}")
      : LoadPatch(manifest.TicketKey, manifest.PromptVersion);
    var result = patch is not null ? Succeeded(manifest, patch)
      : LoadReport(manifest.TicketKey, manifest.RunType) is { } report ? Reported(manifest, report)
      : Blocked(manifest);
    await ReplayAsync(result, progress, ct);
    // Asks for the run type's model like a real executor; with none, the "runtime" chooses (REQ-005 AC10).
    return result with { Model = manifest.Model };
  }

  // Reports the canned trajectory line by line, as a real agent would write it.
  private async Task ReplayAsync(ExecutionResult result, IExecutionProgress progress, CancellationToken ct)
  {
    progress.Phase(WorkingPhase);
    var total = result.TokenUsage.Sum(t => t.Tokens);
    for (var i = 0; i < result.Trajectory.Count; i++)
    {
      if (stepDelay > TimeSpan.Zero)
      {
        await Task.Delay(stepDelay, time ?? TimeProvider.System, ct);
      }

      progress.Line(result.Trajectory[i]);
      progress.Tokens(total * (i + 1) / result.Trajectory.Count);
    }
  }

  /// <summary>
  /// The canned patch of <paramref name="ticketKey"/>: <c>&lt;key&gt;.&lt;version&gt;.diff</c> when there is
  /// one for the prompt version (the demo night's A/B and guard cases), else <c>&lt;key&gt;.diff</c>, else <c>null</c>.
  /// </summary>
  public static string? LoadPatch(string ticketKey, string? promptVersion = null) =>
    (promptVersion is null ? null : Resource($"{ticketKey}.{promptVersion}")) ?? Resource(ticketKey);

  /// <summary>
  /// The canned run report of <paramref name="ticketKey"/>: <c>Fake/Reports/&lt;key&gt;.&lt;run type&gt;.md</c> when there is one
  /// for the run type (the triage of ACME-103, REQ-028), else <c>Fake/Reports/&lt;key&gt;.md</c>, else <c>null</c>.
  /// </summary>
  public static string? LoadReport(string ticketKey, string? runType = null)
  {
    var prefix = typeof(FakeExecutor).Namespace + ".Reports.";
    return (runType is null ? null : Resource($"{ticketKey}.{runType}", prefix, ".md")) ?? Resource(ticketKey, prefix, ".md");
  }

  private static string? Resource(string name, string? prefix = null, string extension = ".diff")
  {
    using var stream = typeof(FakeExecutor).Assembly.GetManifestResourceStream((prefix ?? ResourcePrefix) + name + extension);
    if (stream is null)
    {
      return null;
    }

    using var reader = new StreamReader(stream);
    return reader.ReadToEnd();
  }

  private static ExecutionResult Succeeded(RunManifest manifest, string patch)
  {
    var files = ChangedFiles(patch);
    var steps = files.Select(f => f.StartsWith("tests/", StringComparison.Ordinal) ? $"Added tests in {f}" : $"Changed {f}")
      .Prepend("Read task.md, spec.md, plan.md, features/ and the impact files")
      .Append($"Ran `{manifest.TestCommand}`: all tests passed")
      .ToArray();
    return new ExecutionResult(
      ExecutionStatus.Succeeded,
      patch,
      new TestResults(manifest.TestCommand, Passed: CountAddedTests(patch) + DemoRepositoryTests, Failed: 0, Skipped: 0, Output: "Passed! (canned)"),
      new RunReport(
        manifest.FixesPullRequest is { } pullRequest
          ? $"Addressed the accepted review findings of pull request #{pullRequest} for {manifest.TicketKey} (canned demo result)."
          : $"Implemented {manifest.TicketKey} as specified (canned demo result).",
        [],
        steps,
        Notes(manifest, files)),
      CannedTokens(),
      Trajectory(manifest, steps),
      CannedDuration);
  }

  /// <summary>What a critic round of the demo returns (REQ-mj26 AC11): the change it started from, untouched.</summary>
  public const string LeftUnchangedQuestion = "Left the critics' findings unchanged: the canned demo agent has no fix for them.";

  private static ExecutionResult Unchanged(RunManifest manifest, int round, string startPatch)
  {
    var steps = new[] { "Read findings.md and change.diff", "Left the code as it was" };
    return new ExecutionResult(
      ExecutionStatus.Succeeded,
      startPatch,
      new TestResults(manifest.TestCommand, CountAddedTests(startPatch) + DemoRepositoryTests, 0, 0, "Passed! (canned)"),
      new RunReport($"Critic round {round} of {manifest.TicketKey}: nothing changed (canned demo result).", [LeftUnchangedQuestion], steps),
      CannedTokens(),
      Trajectory(manifest, steps),
      TimeSpan.FromMinutes(1));
  }

  private static ExecutionResult Reported(RunManifest manifest, string report)
  {
    var parsed = Copilot.RunReportFile.Parse(report);
    return new ExecutionResult(
      ExecutionStatus.Succeeded,
      "",
      new TestResults(manifest.TestCommand, DemoRepositoryTests, 0, 0, "Passed! (canned)"),
      parsed,
      CannedTokens(),
      Trajectory(manifest, parsed.StepsTaken),
      TimeSpan.FromMinutes(4));
  }

  private static ExecutionResult Blocked(RunManifest manifest)
  {
    var question = $"The spec of {manifest.TicketKey} does not say enough to implement it safely; please clarify the expected behaviour.";
    var steps = new[] { "Read task.md and spec.md", "Stopped: open question written instead of guessing" };
    return new ExecutionResult(
      ExecutionStatus.Blocked,
      "",
      new TestResults(manifest.TestCommand, 0, 0, 0, "Not run"),
      new RunReport($"Blocked on {manifest.TicketKey}.", [question], steps),
      CannedTokens(),
      Trajectory(manifest, steps),
      TimeSpan.FromMinutes(2));
  }

  /// <summary>
  /// The agent's reason per changed file (REQ-4gb8 AC7): <c>Fake/Notes/&lt;key&gt;.&lt;run type&gt;.md</c> or
  /// <c>Fake/Notes/&lt;key&gt;.md</c> (a run report's <c>## Changes</c>), else one plain reason per file.
  /// </summary>
  private static IReadOnlyList<ChangeNote> Notes(RunManifest manifest, IReadOnlyList<string> files)
  {
    var prefix = typeof(FakeExecutor).Namespace + ".Notes.";
    var canned = Resource($"{manifest.TicketKey}.{manifest.RunType}", prefix, ".md") ?? Resource(manifest.TicketKey, prefix, ".md");
    return canned is not null
      ? Copilot.RunReportFile.Parse(canned).ChangeNotes
      : files.Select(f => new ChangeNote(f, f.StartsWith("tests/", StringComparison.Ordinal)
          ? $"Tests for the rules of {manifest.TicketKey}'s spec."
          : $"Changed to implement {manifest.TicketKey} as the plan's tasks describe.")).ToList();
  }

  /// <summary>The tests of samples/demo-repo before any patch (one per [Fact]).</summary>
  private const int DemoRepositoryTests = 5;

  // The files a patch changes, from its "+++ b/" lines, production code first.
  private static IReadOnlyList<string> ChangedFiles(string patch) => patch
    .Split('\n')
    .Where(l => l.StartsWith("+++ b/", StringComparison.Ordinal))
    .Select(l => l["+++ b/".Length..].TrimEnd('\r'))
    .OrderBy(f => f.StartsWith("tests/", StringComparison.Ordinal))
    .ThenBy(f => f, StringComparer.Ordinal)
    .ToList();

  // A [Fact] or [Theory] line added by the patch counts as one test; good enough for a canned result.
  private static int CountAddedTests(string patch) => patch
    .Split('\n')
    .Count(l => l.StartsWith("+    [Fact]", StringComparison.Ordinal) || l.StartsWith("+    [Theory]", StringComparison.Ordinal));

  private static IReadOnlyList<TokenUsage> CannedTokens() =>
  [
    new() { Source = "prompt", Tokens = 1_200 },
    new() { Source = "spec", Tokens = 800 },
    new() { Source = "repository", Tokens = 6_500 },
    new() { Source = "tool-output", Tokens = 2_100 },
  ];

  private static IReadOnlyList<string> Trajectory(RunManifest manifest, IEnumerable<string> steps) => steps
    .Select((step, i) => JsonSerializer.Serialize(new { seq = i + 1, run = manifest.RunId, step }))
    .ToList();
}
