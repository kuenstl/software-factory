using Factory.Core.Domain;
using Factory.Core.Execution;

namespace Factory.Core.Verification;

/// <summary>What to verify: a patch on a base commit of the source repository (REQ-013).</summary>
/// <param name="Directory">An empty folder for the verification checkout.</param>
/// <param name="FailToPass">Run the hidden scenarios on the base commit too, before the patch is applied (REQ-027).</param>
public sealed record VerificationRequest(
  string SourceRepository,
  string BaseCommit,
  string Patch,
  string TestCommand,
  IReadOnlyList<HiddenScenario> HiddenScenarios,
  string Directory,
  bool FailToPass = false);

/// <summary>One hidden scenario's outcome.</summary>
public sealed record ScenarioOutcome(string Feature, string Scenario, bool Passed, string Message);

/// <param name="PatchApplied">False when <c>git apply</c> refused the patch; nothing else ran.</param>
/// <param name="BaseScenarios">The hidden scenarios' outcomes on the unpatched base commit; empty unless
/// <see cref="VerificationRequest.FailToPass"/> was asked for (REQ-027).</param>
public sealed record VerificationResult(
  bool PatchApplied,
  TestResults Tests,
  IReadOnlyList<ScenarioOutcome> Scenarios,
  string Mutation,
  IReadOnlyList<ScenarioOutcome>? BaseScenarios = null)
{
  public int ScenariosPassed => Scenarios.Count(s => s.Passed);

  /// <summary>Scenarios that failed on the base commit: the ones that reproduce the bug.</summary>
  public IReadOnlyList<ScenarioOutcome> Reproducing => (BaseScenarios ?? []).Where(s => !s.Passed).ToList();

  /// <summary>Reproducing scenarios that still fail with the patch: the bug is not fixed.</summary>
  public IReadOnlyList<ScenarioOutcome> StillFailing => Reproducing
    .Where(r => !Scenarios.Any(s => s.Passed && s.Feature == r.Feature && s.Scenario == r.Scenario))
    .ToList();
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
  Task<IReadOnlyList<ScenarioOutcome>> RunAsync(string checkout, IReadOnlyList<HiddenScenario> scenarios, CancellationToken ct = default);
}

/// <summary>Extension point: mutation testing on the changed code (REQ-013 AC3, AC8). Only a no-op exists.</summary>
public interface IMutationTester
{
  /// <returns>A one-line summary for the morning report.</returns>
  Task<string> RunAsync(string checkout, string patch, CancellationToken ct = default);
}

/// <summary>The only mutation tester: reports that nothing ran.</summary>
public sealed class NoMutationTesting : IMutationTester
{
  public const string NotRun = "not run";

  public Task<string> RunAsync(string checkout, string patch, CancellationToken ct = default) => Task.FromResult(NotRun);
}
