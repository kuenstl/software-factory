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
