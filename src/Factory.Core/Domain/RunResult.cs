using Factory.Core.Execution;

namespace Factory.Core.Domain;

/// <summary>Why a run failed, as the Implementation page and the metrics show it (REQ-006, REQ-035).</summary>
public enum FailureCategory
{
  Context,
  Prompt,
  Spec,
  MissingTests,
  Infrastructure,
}

/// <summary>
/// The stored outcome of a run: what the executor returned plus what the
/// orchestrator found when it verified the result.
/// </summary>
public class RunResult
{
  public int Id { get; set; }

  public int RunId { get; set; }

  public ExecutionStatus Status { get; set; }

  /// <summary>Unified diff produced by the executor.</summary>
  public string Patch { get; set; } = "";

  public int TestsPassed { get; set; }

  /// <summary>The test command of the run type, e.g. <c>dotnet test</c>; empty when no test ran (REQ-006 AC9).</summary>
  public string TestCommand { get; set; } = "";

  /// <summary>
  /// The end of the test command's output (at most <see cref="MaxTestOutput"/> characters): the orchestrator's
  /// verification when it ran, else the executor's own run (REQ-006 business rules).
  /// </summary>
  public string TestOutput { get; set; } = "";

  /// <summary>How much of a test output is kept: its last 16 KiB.</summary>
  public const int MaxTestOutput = 16 * 1024;

  /// <summary>The last <see cref="MaxTestOutput"/> characters of <paramref name="output"/>, marked with "…" when cut.</summary>
  public static string TailOf(string? output)
  {
    var text = (output ?? "").TrimEnd();
    return text.Length <= MaxTestOutput ? text : "…" + text[^MaxTestOutput..];
  }

  public int TestsFailed { get; set; }

  public string Summary { get; set; } = "";

  public List<string> OpenQuestions { get; set; } = [];

  public List<string> StepsTaken { get; set; } = [];

  public List<TokenUsage> TokenUsage { get; set; } = [];

  /// <summary>The critic rounds before the pull request (REQ-mj26 AC8), round 0 first; empty when the run type has none.</summary>
  public List<CriticRound> CriticRounds { get; set; } = [];

  /// <summary>What the critic rounds left to a person, and why (REQ-mj26 AC8).</summary>
  public List<Escalation> Escalations { get; set; } = [];

  /// <summary>The model id the executor asked for; <c>null</c> when the agent's runtime chose its default (REQ-005 AC10).</summary>
  public string? Model { get; set; }

  /// <summary>File holding the trajectory (JSON lines), readable by the factory's account only (QUAL-010, REQ-006).</summary>
  public string? TrajectoryPath { get; set; }

  public TimeSpan Duration { get; set; }

  /// <summary>Hidden scenarios passed, out of <see cref="ScenariosTotal"/>.</summary>
  public int? ScenariosPassed { get; set; }

  public int? ScenariosTotal { get; set; }

  /// <summary>
  /// Hidden scenarios that failed on the base commit, before the patch (REQ-027): the ones that reproduce
  /// the bug. <c>null</c> when the run type does not verify fail-to-pass.
  /// </summary>
  public int? ScenariosReproducing { get; set; }

  /// <summary>
  /// Hidden scenarios that passed on the base commit, before the patch (REQ-022 AC9): the behaviour a
  /// refactoring keeps. <c>null</c> when the run type does not verify pass-to-pass.
  /// </summary>
  public int? ScenariosKept { get; set; }

  /// <summary>
  /// Tests that passed on the base commit with only the patch's test files applied (REQ-022 AC10).
  /// <c>null</c> when the run type does not verify pass-to-pass or the patch changes no test file.
  /// </summary>
  public int? BaseTestsPassed { get; set; }

  /// <summary>Mutants of the changed code the tests killed (REQ-bgg8 AC5); <c>null</c> when mutation testing did not run.</summary>
  public int? MutantsKilled { get; set; }

  /// <summary>Mutants that count for the score: killed or timed out, survived or uncovered; <c>null</c> when it did not run.</summary>
  public int? MutantsCounted { get; set; }

  /// <summary>
  /// The surviving mutants, one per line, or "not run: …" (REQ-bgg8 AC4, AC5); empty for a run type
  /// without mutation testing.
  /// </summary>
  public string MutationSummary { get; set; } = "";

  /// <summary>Why the mutation score flags the run (REQ-bgg8 AC6); <c>null</c> when it does not.</summary>
  public string? MutationFlag { get; set; }

  /// <summary>The mutation score in percent; <c>null</c> without counted mutants.</summary>
  public double? MutationScore => MutantsCounted is > 0 ? 100.0 * (MutantsKilled ?? 0) / MutantsCounted.Value : null;

  public FailureCategory? FailureCategory { get; set; }

  /// <summary>Reasons the patch guard rejected or flagged the patch.</summary>
  public List<string> GuardFindings { get; set; } = [];

  /// <summary>Files the patch changed that the approved plan does not list (REQ-006 AC8).</summary>
  public List<string> UnplannedFiles { get; set; } = [];

  /// <summary>The agent's reason for each file the patch changes (REQ-4gb8): its own account, untrusted text.</summary>
  public List<ChangeNote> ChangeNotes { get; set; } = [];

  /// <summary>The pushed branch, e.g. <c>factory/ACME-101-7</c>.</summary>
  public string? Branch { get; set; }

  public int? PullRequestId { get; set; }

  /// <summary>Hidden scenarios that failed, as "feature: scenario: message".</summary>
  public List<string> ScenarioFailures { get; set; } = [];

  /// <summary>Whether the orchestrator's verification ran (REQ-013); false for rejected or stopped runs.</summary>
  public bool Verified { get; set; }

  /// <summary>The executor's own test count, before verification.</summary>
  public int ExecutorTestsPassed { get; set; }

  public int ExecutorTestsFailed { get; set; }

  /// <summary>The base commit the patch was made against.</summary>
  public string BaseCommit { get; set; } = "";
}
