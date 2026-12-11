using Factory.Connectors.Fakes;
using Factory.Core.Execution;
using Factory.Core.Ports;
using Factory.Core.Review;
using Factory.Core.Verification;
using Factory.Executors.Verification;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Factory.Web.Hosting;

public static partial class FactoryServiceCollectionExtensions
{
  /// <summary>
  /// The night (REQ-003..006, REQ-012, REQ-013): planner, runner, scheduler and verification, and
  /// the risk-based review (REQ-007). Verification runs the agent's code on this machine (RISK-004).
  /// </summary>
  private static void AddNight(IServiceCollection services, string sourceRepository, SourceMirrorFolder mirrorFolder)
  {
    services.AddSingleton<RunPlanningService>();
    services.AddSingleton<PlanApprovalService>();
    services.AddSingleton<NightRunner>();
    services.AddHostedService<NightScheduler>();
    services.AddSingleton<IVerifier>(_ => new GitVerifier(
      new StepBindingScenarioRunner(DemoThermostatBindings.Create(), TimeSpan.FromMinutes(5)), new NoMutationTesting(), TimeSpan.FromMinutes(10)));
    // The draft's check against today's code runs the same scenarios without a patch (REQ-002 AC22, ADR-0050).
    services.AddSingleton<IScenarioBaseline>(_ => new GitScenarioBaseline(new StepBindingScenarioRunner(DemoThermostatBindings.Create(), TimeSpan.FromMinutes(5))));
    // The risk-based review (REQ-007): the Copilot reviewer when enabled, else the demo reviewer.
    services.AddSingleton<ReviewService>();
    services.AddSingleton<IPatchedFiles, GitPatchedFiles>();
    services.TryAddSingleton<ISourceMirror>(new DemoSourceMirror(sourceRepository, mirrorFolder.Path));
  }
}
