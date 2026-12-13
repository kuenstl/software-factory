using Factory.Core.Domain;
using Factory.Core.Verification;
using Factory.Web.Hosting;

namespace Factory.Tests.Support;

/// <summary>
/// The check against today's code without building anything: every hidden scenario ran, has every step bound and
/// fails, as for a ticket that changes behaviour. <see cref="DemoApp"/> uses it unless a test asks for the real check,
/// which runs the demo repository's Reqnroll tests and takes seconds (REQ-002 AC22, ADR-k99k).
/// </summary>
public sealed class FailingScenarioBaseline : IScenarioBaseline
{
  public Task<IReadOnlyList<ScenarioOutcome>> RunAsync(string sourceRepository, string commit, AcceptanceSuite scenarios, string directory, CancellationToken ct = default) =>
    Task.FromResult<IReadOnlyList<ScenarioOutcome>>(scenarios.Features.Select(s => new ScenarioOutcome(s.FileName, s.FileName, Passed: false, "fails today")).ToList());
}

/// <summary>The check against today's code where no hidden scenario ran, e.g. a test project that did not build (REQ-qj87 AC7).</summary>
public sealed class NotRunScenarioBaseline : IScenarioBaseline
{
  public Task<IReadOnlyList<ScenarioOutcome>> RunAsync(string sourceRepository, string commit, AcceptanceSuite scenarios, string directory, CancellationToken ct = default) =>
    Task.FromResult<IReadOnlyList<ScenarioOutcome>>(scenarios.Features.Select(s => new ScenarioOutcome(s.FileName, s.FileName, Passed: false, "the test project did not build", Ran: false)).ToList());
}

/// <summary>Approval as a person does it: check a draft with hidden scenarios against today's code, then approve (ADR-k99k).</summary>
public static class RefinementApproval
{
  public static async Task<Refinement> CheckAndApproveAsync(this RefinementService refinements, int id, string user)
  {
    if ((await refinements.FindByIdAsync(id))!.HiddenScenarios.Count > 0)
    {
      await refinements.CheckScenariosAsync(id, user);
    }

    return await refinements.ApproveAsync(id, user);
  }
}

/// <summary>
/// The check against today's code that holds on in its second step until the test lets it go, so a test sees it
/// running, cancels it or changes the draft meanwhile (REQ-002 AC35). It then fails every scenario, as <see cref="FailingScenarioBaseline"/>.
/// </summary>
public sealed class GatedScenarioBaseline : IScenarioBaseline
{
  /// <summary>Set once the scenarios run.</summary>
  public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

  /// <summary>Set by the test to let the run end.</summary>
  public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

  public async Task<IReadOnlyList<ScenarioOutcome>> RunAsync(string sourceRepository, string commit, AcceptanceSuite scenarios, string directory, CancellationToken ct = default)
  {
    Started.TrySetResult();
    await Release.Task.WaitAsync(ct);
    return scenarios.Features.Select(s => new ScenarioOutcome(s.FileName, s.FileName, Passed: false, "fails today")).ToList();
  }
}

/// <summary>The check against today's code where the test run itself breaks, e.g. a disk that is full (REQ-002 AC35).</summary>
public sealed class ThrowingScenarioBaseline : IScenarioBaseline
{
  public Task<IReadOnlyList<ScenarioOutcome>> RunAsync(string sourceRepository, string commit, AcceptanceSuite scenarios, string directory, CancellationToken ct = default) =>
    throw new IOException("No space left on device");
}
