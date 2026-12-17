using Factory.Connectors.Fakes;
using Factory.Core;
using Factory.Core.Execution;
using Factory.Core.Ports;
using Factory.Core.Review;
using Factory.Core.Verification;
using Factory.Executors.Verification;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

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
    services.AddSingleton<RunDataRetention>();
    services.AddHostedService<NightScheduler>();
    services.AddSingleton<IScenarioRunner>(sp => ScenarioRunner(sp.GetRequiredService<IOptions<FactoryOptions>>().Value.Scenarios));
    services.AddSingleton<IMutationTester>(sp => MutationTester(sp.GetRequiredService<IOptions<FactoryOptions>>().Value.Mutation));
    services.AddSingleton<IVerifier>(sp => new GitVerifier(sp.GetRequiredService<IScenarioRunner>(), sp.GetRequiredService<IMutationTester>(), TimeSpan.FromMinutes(10)));
    // The draft's check against today's code runs the same scenarios without a patch (REQ-002 AC22, ADR-0050).
    services.AddSingleton<IScenarioBaseline>(sp => new GitScenarioBaseline(sp.GetRequiredService<IScenarioRunner>()));
    // The risk-based review (REQ-007): the Copilot reviewer when enabled, else the demo reviewer.
    services.AddSingleton<ReviewService>();
    services.AddSingleton<IPatchedFiles, GitPatchedFiles>();
    services.AddSingleton<IMainCheck, GitMainCheck>(); // REQ-s7r2
    // The demo mirror builds a factory branch from the in-memory source control's commits (REQ-nj7d AC9, ADR-wkm7).
    services.TryAddSingleton<ISourceMirror>(sp => new DemoSourceMirror(
      sourceRepository,
      mirrorFolder.Path,
      branch => (sp.GetRequiredService<ISourceControl>() as InMemoryBitbucket)?.CommitsOf(branch)));
  }

  /// <summary>Stryker.NET by default, nothing with <c>Factory:Mutation:Tester=Off</c> (REQ-bgg8 AC2, ADR-9x4h).</summary>
  internal static IMutationTester MutationTester(MutationOptions options) => options.Tester == MutationTesterKind.Off
    ? new NoMutationTesting()
    : new StrykerMutationTester(options);

  /// <summary>The repository's Reqnroll step definitions by default, the demo step bindings on request (REQ-013 AC5, ADR-0085).</summary>
  internal static IScenarioRunner ScenarioRunner(ScenarioOptions options) => options.Runner == ScenarioRunnerKind.StepBindings
    ? new StepBindingScenarioRunner(DemoThermostatBindings.Create(), TimeSpan.FromMinutes(5))
    : new ReqnrollScenarioRunner(new ReqnrollScenarios(options.Project, options.Steps), TimeSpan.FromMinutes(5));
}
