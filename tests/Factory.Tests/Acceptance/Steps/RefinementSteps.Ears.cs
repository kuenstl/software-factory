using Factory.Core.Refinement;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>Step bindings of EarsAndFeatureFiles.feature (REQ-038) about the refinement.</summary>
public sealed partial class RefinementSteps
{
  [Then("the agent explains the EARS form")]
  public void ThenTheAgentExplainsTheEarsForm()
  {
    Assert.Equal((false, EarsRequirement.Hint), (_outcome!.Accepted, _outcome.Problem));
    Assert.Contains(EarsRequirement.Hint, _refinement!.Messages[^1].Text);
  }

  [Then("the chat stays on the rules")]
  public void ThenTheChatStaysOnTheRules() =>
    Assert.Equal((Core.Domain.RefinementStep.Rules, 0), (_refinement!.Step, _refinement.Answers.Rules.Count));

  [Then("rule {int} reads {string} as a {string} rule")]
  public void ThenTheRuleReads(int rule, string sentence, string pattern)
  {
    var answer = _refinement!.Answers.Rules[rule - 1];
    Assert.Equal((sentence, pattern), (answer.Requirement, EarsRequirement.Label(EarsRequirement.Parse(answer.Requirement)!.Pattern)));
  }

  [Then("the visible feature file of rule {int} has the step {string}")]
  public void ThenTheVisibleFileHas(int rule, string step) => Assert.Contains($"    {step}\n", _refinement!.VisibleScenarios[rule - 1].Content);

  [Then("the visible feature file of rule {int} does not have the step {string}")]
  public void ThenTheVisibleFileDoesNotHave(int rule, string step) => Assert.DoesNotContain(step, _refinement!.VisibleScenarios[rule - 1].Content);

  [Then("the hidden feature file of rule {int} has the step {string}")]
  public void ThenTheHiddenFileHas(int rule, string step)
  {
    var name = _refinement!.VisibleScenarios[rule - 1].FileName;
    Assert.Contains($"    {step}\n", Assert.Single(_refinement.HiddenScenarios, h => h.FileName == name).Content);
  }

  [Then("the spec names the feature files but lists no example")]
  public void ThenTheSpecListsNoExample()
  {
    Assert.All(_refinement!.VisibleScenarios, f => Assert.Contains($"`features/{f.FileName}`", _refinement.Spec));
    Assert.DoesNotContain("Given", _refinement.Spec);
  }

  [When("I show example {int} of rule {int}")]
  public async Task WhenIShowAnExample(int example, int rule) => _refinement = await Service.SetHiddenAsync(_refinement!.Id, rule - 1, example - 1, false);

  [When("I hide example {int} of rule {int}")]
  public async Task WhenIHideAnExample(int example, int rule) => _refinement = await Service.SetHiddenAsync(_refinement!.Id, rule - 1, example - 1, true);

  [Then("there is no hidden feature file")]
  public void ThenThereIsNoHiddenFile() => Assert.Empty(_refinement!.HiddenScenarios);
}
