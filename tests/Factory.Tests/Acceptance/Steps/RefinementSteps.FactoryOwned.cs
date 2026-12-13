using System.Globalization;
using Factory.Core.Audit;
using Factory.Core.Refinement;
using Microsoft.Extensions.DependencyInjection;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>Step bindings of FactoryOwnedSteps.feature (REQ-qj87) for the draft.</summary>
public sealed partial class RefinementSteps
{
  [Then("the draft has no generated step definitions and no code seam")]
  public void ThenNoGeneratedSteps()
  {
    var steps = Assert.IsType<Core.Domain.AcceptanceSteps>(_refinement!.AcceptanceSteps);
    Assert.Empty(steps.Files);
    Assert.Empty(steps.Seam);
    Assert.DoesNotContain(RefinementDraft.CodeSeamHeading, _refinement.Spec, StringComparison.Ordinal);
  }

  [Then(@"^the draft has generated step definitions in ([\w./-]+)$")]
  public void ThenGeneratedStepsIn(string path)
  {
    var file = Assert.Single(_refinement!.AcceptanceSteps!.Files, f => f.Path == path);
    Assert.Contains("[Binding]", file.Content, StringComparison.Ordinal);
  }

  [Then(@"^the draft has the generated project ([\w./-]+)$")]
  public void ThenGeneratedProject(string path)
  {
    var steps = _refinement!.AcceptanceSteps!;
    Assert.True(steps.ProjectGenerated);
    Assert.Contains("Reqnroll.xUnit", Assert.Single(steps.Files, f => f.Path == path).Content, StringComparison.Ordinal);
  }

  [Then("the spec names the code seam {string}")]
  public void ThenTheSpecNamesTheSeam(string member)
  {
    var section = _refinement!.Spec[_refinement.Spec.IndexOf(RefinementDraft.CodeSeamHeading, StringComparison.Ordinal)..];
    Assert.Contains($".{member}(", section, StringComparison.Ordinal);
    Assert.Contains(_refinement.AcceptanceSteps!.Seam, s => s.Contains($".{member}(", StringComparison.Ordinal));
  }

  [Then(@"^the step definitions were repaired (once|\d+ times)$")]
  public void ThenTheStepsWereRepaired(string times) =>
    Assert.Equal(times == "once" ? 1 : int.Parse(times.Split(' ')[0], CultureInfo.InvariantCulture), _refinement!.AcceptanceSteps!.Repairs);

  [Then("the check lists every hidden scenario as needing the code seam")]
  public void ThenEveryScenarioNeedsTheSeam()
  {
    var outcomes = _refinement!.ScenarioCheck!.Outcomes;
    Assert.NotEmpty(outcomes);
    Assert.All(outcomes, o => Assert.True(o.NeedsSeam && !o.Ran, o.Message));
  }

  [Then("the code seam names no test code")]
  public void ThenTheSeamNamesNoTestCode()
  {
    Assert.DoesNotContain(_refinement!.AcceptanceSteps!.Seam, s => s.Contains("ThermostatSteps.", StringComparison.Ordinal));
    Assert.DoesNotContain("ThermostatSteps.", _refinement.Spec, StringComparison.Ordinal);
  }

  [Then("the check says every hidden scenario's code seam names test code")]
  public void ThenEveryScenarioSaysTheSeamNamesTestCode()
  {
    var outcomes = _refinement!.ScenarioCheck!.Outcomes;
    Assert.NotEmpty(outcomes);
    Assert.All(outcomes, o => Assert.True(!o.Ran && !o.NeedsSeam && o.Message.StartsWith(Core.Verification.ScenarioOutcome.SeamInTestCode, StringComparison.Ordinal), o.Message));
    Assert.All(outcomes, o => Assert.Contains("ThermostatSteps.CurrentThermostat", o.Message, StringComparison.Ordinal));
  }

  [Then("the audit log records the generated steps by {string}")]
  public async Task ThenTheAuditLogRecordsTheSteps(string user)
  {
    var entries = await demo.RequireApp().Services.GetRequiredService<IAuditLog>().ListAsync(50);
    Assert.Contains(entries, e => e.Actor == user && e.Action == "refinement.steps");
  }

  // REQ-qj87 AC19: the stored steps and check still belong to the hidden scenarios after they took the issue's key.
  [Then("the steps generated for the draft grade the approved feature's hidden scenarios")]
  public async Task ThenTheStepsGradeTheApprovedScenarios()
  {
    var stored = (await Service.FindByIdAsync(_refinement!.Id))!;
    Assert.NotEmpty(stored.HiddenScenarios);
    var steps = Assert.IsType<Core.Domain.AcceptanceSteps>(AcceptanceSuites.Current(stored));
    Assert.Contains(steps.Files, f => f.Content.Contains("[Binding]", StringComparison.Ordinal));
    Assert.NotNull(ScenarioChecks.Current(stored));
  }
}
