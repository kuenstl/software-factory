using Factory.Core.Domain;
using Factory.Core.Execution;

namespace Factory.Core.Verification;

/// <summary>What to verify: a patch on a base commit of the source repository (REQ-013).</summary>
/// <param name="Directory">An empty folder for the verification checkout.</param>
public sealed record VerificationRequest(
  string SourceRepository,
  string BaseCommit,
  string Patch,
  string TestCommand,
  IReadOnlyList<HiddenScenario> HiddenScenarios,
  string Directory);

/// <summary>One hidden scenario's outcome.</summary>
public sealed record ScenarioOutcome(string Feature, string Scenario, bool Passed, string Message);

/// <param name="PatchApplied">False when <c>git apply</c> refused the patch; nothing else ran.</param>
public sealed record VerificationResult(
  bool PatchApplied,
  TestResults Tests,
  IReadOnlyList<ScenarioOutcome> Scenarios,
  string Mutation)
{
  public int ScenariosPassed => Scenarios.Count(s => s.Passed);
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
