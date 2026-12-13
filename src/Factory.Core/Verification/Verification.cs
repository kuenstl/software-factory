using Factory.Core.Domain;
using Factory.Core.Execution;

namespace Factory.Core.Verification;

/// <summary>What to verify: a patch on a base commit of the source repository (REQ-013).</summary>
/// <param name="Directory">An empty folder for the verification checkout.</param>
/// <param name="FailToPass">Run the hidden scenarios on the base commit too, before the patch is applied (REQ-027).</param>
/// <param name="PassToPass">Run the hidden scenarios on the base commit too, and the test command with only the
/// patch's test files applied there (REQ-022 AC9, AC10, ADR-yg8h).</param>
/// <param name="Mutation">Mutation-test the patch's changed source files after the tests (REQ-bgg8); <c>null</c> for none.</param>
public sealed record VerificationRequest(
  string SourceRepository,
  string BaseCommit,
  string Patch,
  string TestCommand,
  AcceptanceSuite HiddenScenarios,
  string Directory,
  bool FailToPass = false,
  bool PassToPass = false,
  MutationSettings? Mutation = null);

/// <summary>One hidden scenario's outcome.</summary>
/// <param name="Ran">False when the scenario could not check anything: a step without a binding, scenarios that
/// did not build, or no result. Such a failure says nothing about the code (REQ-027 AC4).</param>
/// <param name="Unbound">True when a step of the scenario has no binding, whether the scenarios built or not:
/// the scenario can never check anything, before or after a change (ADR-0081).</param>
/// <param name="NeedsSeam">True when the scenarios did not build only because code the suite's seam names is missing:
/// on today's code that is a scenario that fails, not one that checks nothing (REQ-qj87 AC6).</param>
public sealed record ScenarioOutcome(string Feature, string Scenario, bool Passed, string Message, bool Ran = true, bool Unbound = false, bool NeedsSeam = false)
{
  /// <summary>How the message of a scenario starts whose scenarios did not build; the compiler errors follow (REQ-qj87 AC16).</summary>
  public const string DidNotBuild = "the hidden scenarios did not build: ";

  /// <summary>How the message of a scenario starts that needs the code seam; the missing members and errors follow (REQ-qj87 AC22).</summary>
  public const string NeedsTheSeam = "needs the code seam: ";

  /// <summary>The same after a run's patch, which should have added the seam (REQ-qj87 AC22).</summary>
  public const string SeamNotProvided = "the patch does not provide the code seam: ";

  /// <summary>How the message starts when the seam names test code the change cannot keep; the entries follow (REQ-qj87 AC20).</summary>
  public const string SeamInTestCode = "the code seam names test code: ";

  /// <summary>
  /// The outcome as a run reports it after its patch (REQ-qj87 AC22): one that still needs the seam reads
  /// <see cref="SeamNotProvided"/>; any other is unchanged.
  /// </summary>
  public string AfterPatch => NeedsSeam && Message.StartsWith(NeedsTheSeam, StringComparison.Ordinal)
    ? SeamNotProvided + Message[NeedsTheSeam.Length..]
    : Message;

  /// <summary>The compiler errors when the scenarios did not build for a reason other than the code seam; else <c>null</c>.</summary>
  public string? BuildErrors => !Ran && !NeedsSeam && !Unbound && Message.StartsWith(DidNotBuild, StringComparison.Ordinal)
    ? Message[DidNotBuild.Length..]
    : null;
}

/// <summary>
/// What grades a run: the hidden features, and the step definitions the factory wrote for them with, for a repository
/// without Reqnroll, its generated test project (REQ-qj87, ADR-phw6).
/// </summary>
/// <param name="Features">The hidden feature files.</param>
/// <param name="Files">Generated step definitions (and project file), written into the checkout over anything there.</param>
/// <param name="Project">Repository-relative folder of the test project to run them in; <c>null</c> for the runner's configured one.</param>
/// <param name="Steps">Its folder of step definitions, put back to the base commit before <paramref name="Files"/> go in; <c>null</c> for the configured one.</param>
/// <param name="SeamMembers">Names of the members the code seam adds, e.g. <c>Boost</c>; a build that fails only for want of them needs the seam.</param>
/// <param name="SeamTypes">The types the code seam adds members or constructors to, e.g. <c>Thermostat</c>; a missing
/// constructor or overload of one needs the seam as well (REQ-qj87 AC14).</param>
public sealed record AcceptanceSuite(
  IReadOnlyList<FeatureFile> Features,
  IReadOnlyList<GeneratedFile> Files,
  string? Project = null,
  IReadOnlyList<string>? SeamMembers = null,
  string? Steps = null,
  IReadOnlyList<string>? SeamTypes = null)
{
  /// <summary>Hidden features with no generated files: the repository's own step definitions grade them.</summary>
  public static AcceptanceSuite Of(IReadOnlyList<FeatureFile> features) => new(features, []);
}

/// <param name="PatchApplied">False when <c>git apply</c> refused the patch; nothing else ran.</param>
/// <param name="BaseScenarios">The hidden scenarios' outcomes on the unpatched base commit; empty unless
/// <see cref="VerificationRequest.FailToPass"/> or <see cref="VerificationRequest.PassToPass"/> was asked for (REQ-027, REQ-022).</param>
/// <param name="BaseTests">The test command on the base commit with only the patch's test files applied; <c>null</c>
/// unless <see cref="VerificationRequest.PassToPass"/> was asked for and the patch changes a test file (REQ-022 AC10).</param>
public sealed record VerificationResult(
  bool PatchApplied,
  TestResults Tests,
  IReadOnlyList<ScenarioOutcome> Scenarios,
  MutationResult Mutation,
  IReadOnlyList<ScenarioOutcome>? BaseScenarios = null,
  TestResults? BaseTests = null)
{
  public int ScenariosPassed => Scenarios.Count(s => s.Passed);

  /// <summary>
  /// Scenarios that fail on the base commit: the ones that reproduce the bug. One that does not build there only for
  /// want of the code seam fails there too, as at the check against today's code (REQ-qj87 AC6).
  /// </summary>
  public IReadOnlyList<ScenarioOutcome> Reproducing => (BaseScenarios ?? []).Where(FailsOnBase).ToList();

  /// <summary>Scenarios that could not run on the base commit for another reason than the seam; they reproduce nothing.</summary>
  public IReadOnlyList<ScenarioOutcome> NotRunOnBase => (BaseScenarios ?? []).Where(s => !s.Ran && !s.NeedsSeam).ToList();

  private static bool FailsOnBase(ScenarioOutcome s) => (s.Ran && !s.Passed) || s.NeedsSeam;

  /// <summary>
  /// Reproducing scenarios that do not pass with the patch: the bug is not fixed. The base and the patched outcomes
  /// come from the same scenarios in the same order, so they are paired by position, not by title, which a person
  /// may have written twice (REQ-027 AC6). If the counts differ, every reproducing scenario counts as still failing.
  /// </summary>
  public IReadOnlyList<ScenarioOutcome> StillFailing
  {
    get
    {
      var before = BaseScenarios ?? [];
      if (before.Count != Scenarios.Count)
      {
        return Reproducing;
      }

      return before.Select((b, i) => (Base: b, After: Scenarios[i]))
        .Where(p => FailsOnBase(p.Base) && !(p.After.Ran && p.After.Passed))
        .Select(p => p.Base)
        .ToList();
    }
  }

  /// <summary>Scenarios that did not pass on the base commit, whether they ran or not: they do not describe today's behaviour (REQ-022 AC9).</summary>
  public IReadOnlyList<ScenarioOutcome> NotPassingOnBase => (BaseScenarios ?? []).Where(s => !s.Passed).ToList();

  /// <summary>
  /// Scenarios that passed on the base commit and do not pass with the patch: the behaviour changed (REQ-022 AC11).
  /// Paired by position as in <see cref="StillFailing"/>; if the counts differ, every scenario that passed counts as broken.
  /// </summary>
  public IReadOnlyList<ScenarioOutcome> Broken
  {
    get
    {
      var before = BaseScenarios ?? [];
      if (before.Count != Scenarios.Count)
      {
        return before.Where(s => s.Passed).ToList();
      }

      return before.Select((b, i) => (Base: b, After: Scenarios[i]))
        .Where(p => p.Base.Passed && !p.After.Passed)
        .Select(p => p.After)
        .ToList();
    }
  }
}

/// <summary>
/// Extension point: verifies a run's patch on a clean checkout (REQ-013 AC1, AC5, AC7).
/// Runs on the orchestrator and executes the agent's code (RISK-004).
/// </summary>
public interface IVerifier
{
  Task<VerificationResult> VerifyAsync(VerificationRequest request, CancellationToken ct = default);
}

/// <summary>
/// Extension point: runs a ticket's hidden scenarios against a checkout (REQ-013 AC6).
/// Each repository needs its own step bindings.
/// </summary>
public interface IScenarioRunner
{
  Task<IReadOnlyList<ScenarioOutcome>> RunAsync(string checkout, AcceptanceSuite suite, CancellationToken ct = default);
}

/// <summary>
/// Extension point: the hidden scenarios of a draft on today's code, before any change (REQ-002 AC22, ADR-0050).
/// Implementation: <c>GitScenarioBaseline</c>, a clean clone of the source repository at the commit.
/// </summary>
public interface IScenarioBaseline
{
  /// <param name="directory">A fresh directory for the clone.</param>
  Task<IReadOnlyList<ScenarioOutcome>> RunAsync(string sourceRepository, string commit, AcceptanceSuite suite, string directory, CancellationToken ct = default);
}

/// <summary>How a run type asks for mutation testing (REQ-bgg8 AC6): the score below which the run is flagged.</summary>
/// <param name="Threshold">A percentage 1–100, or <c>null</c> for no flag.</param>
public sealed record MutationSettings(int? Threshold = null);

/// <summary>
/// What mutation testing found in the changed code (REQ-bgg8 AC3, AC5). Killed and timed-out mutants are detected,
/// survived and uncovered ones are not; the score is detected out of both, as Stryker computes it.
/// </summary>
/// <param name="Ran">False when nothing was mutation-tested; <paramref name="Summary"/> says why.</param>
/// <param name="Summary">"not run: …", or the surviving mutants, one per line.</param>
public sealed record MutationResult(bool Ran, int Killed, int Survived, int NoCoverage, int Timeout, string Summary)
{
  /// <summary>The summary of a mutation test that did not run, e.g. because no source file changed.</summary>
  public static MutationResult NotRun(string reason) => new(false, 0, 0, 0, 0, "not run: " + reason);

  /// <summary>Mutants the tests noticed.</summary>
  public int Detected => Killed + Timeout;

  /// <summary>Mutants that count for the score.</summary>
  public int Counted => Detected + Survived + NoCoverage;

  /// <summary>The mutation score in percent, 0–100; <c>null</c> when no mutant counted.</summary>
  public double? Score => Ran && Counted > 0 ? 100.0 * Detected / Counted : null;

  /// <summary>"10 of 12 mutants killed (83%)", or the reason it did not run.</summary>
  public string Describe() => Ran ? Describe(Detected, Counted) : Summary;

  /// <summary>"10 of 12 mutants killed (83%)"; "no mutant to test" when none counted. The percentage is rounded down.</summary>
  public static string Describe(int detected, int counted) => counted > 0
    ? $"{detected} of {counted} mutants killed ({Percent(100.0 * detected / counted)}%)"
    : "no mutant to test";

  /// <summary>A score rounded down, so a score just below a threshold never reads as the threshold.</summary>
  public static string Percent(double score) => Math.Floor(score).ToString(System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>
/// Extension point: mutation testing on the changed code (REQ-013 AC3, REQ-bgg8). Implementations: <c>StrykerMutationTester</c>
/// and <see cref="NoMutationTesting"/>. It never throws for a tool that fails: it returns <see cref="MutationResult.NotRun"/>.
/// </summary>
public interface IMutationTester
{
  /// <param name="checkout">The verification checkout with the patch applied.</param>
  Task<MutationResult> RunAsync(string checkout, string patch, MutationSettings settings, CancellationToken ct = default);
}

/// <summary>The mutation tester when mutation testing is off (<c>Factory:Mutation:Tester=Off</c>): reports that nothing ran.</summary>
public sealed class NoMutationTesting : IMutationTester
{
  /// <summary>The result of a verification without mutation testing.</summary>
  public static readonly MutationResult NotRun = MutationResult.NotRun("mutation testing is off");

  public Task<MutationResult> RunAsync(string checkout, string patch, MutationSettings settings, CancellationToken ct = default) => Task.FromResult(NotRun);
}
