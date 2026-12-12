using Factory.Core;
using Factory.Executors.Verification;
using Factory.Web.Hosting;

namespace Factory.Tests.Web;

/// <summary>REQ-013 AC5, ADR-0082: which runner verification and the check against today's code use.</summary>
public class ScenarioRunnerWiringTests
{
  [Fact]
  public void ScenarioRunner_WhenNothingIsConfigured_ShouldRunTheRepositorysReqnrollSteps()
  {
    var options = new ScenarioOptions();

    Assert.IsType<ReqnrollScenarioRunner>(FactoryServiceCollectionExtensions.ScenarioRunner(options));
    Assert.Equal(("tests/Acme.Thermostat.Tests", "tests/Acme.Thermostat.Tests/Steps"), (options.Project, options.Steps));
  }

  [Fact]
  public void ScenarioRunner_WhenStepBindingsAreAsked_ShouldUseTheDemoBindings() =>
    Assert.IsType<StepBindingScenarioRunner>(FactoryServiceCollectionExtensions.ScenarioRunner(new ScenarioOptions { Runner = ScenarioRunnerKind.StepBindings }));
}
