using Factory.Core.Domain;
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

  [Then("hiding example {int} of rule {int} is refused because {string}")]
  public async Task ThenHidingIsRefused(int example, int rule, string reason)
  {
    var refused = await Assert.ThrowsAsync<Factory.Web.Hosting.RefinementRefusedException>(() => Service.SetHiddenAsync(_refinement!.Id, rule - 1, example - 1, true));
    Assert.Equal(reason, refused.Message);
  }

  [Then("there is no hidden feature file")]
  public void ThenThereIsNoHiddenFile() => Assert.Empty(_refinement!.HiddenScenarios);

  // REQ-002 AC23 (ADR-0053).
  [Then("the agent's turn shows the rules it proposes")]
  public void ThenTheAgentsTurnShowsTheRules()
  {
    var last = _refinement!.Messages[^1];
    Assert.Equal((ChatAuthor.Agent, RefinementStep.Rules), (last.From, _refinement.Step));
    Assert.Contains("Targets outside 5 to 30 °C are rejected: If the user sets a target", last.Text);
    Assert.True(RefinementConversation.AwaitsConfirmation(_refinement));
  }

  [Then("the agent proposes the rules again with a rule for {string}")]
  public void ThenTheAgentProposesTheRulesAgain(string condition)
  {
    var lines = _refinement!.Suggestion.Split('\n');
    Assert.Equal(3, lines.Length);
    Assert.Contains(condition, lines[^1]);
    Assert.All(lines, l => Assert.NotNull(EarsRequirement.ParseRuleLine(l)));
    Assert.Contains("I changed the rules", _refinement.Messages[^1].Text);
  }

  [Then("the agent's turn shows the examples it proposes for the first rule")]
  public void ThenTheAgentsTurnShowsTheExamples()
  {
    Assert.Equal((RefinementStep.Examples, 3), (_refinement!.Step, _refinement.Answers.Rules.Count));
    Assert.Contains("Given a target of 20 °C, when the user sets 4 °C, then the change is rejected", _refinement.Messages[^1].Text);
    Assert.Empty(_refinement.Answers.Feedback);
  }

  [Then("the first rule has the examples the agent proposed")]
  public void ThenTheFirstRuleHasTheProposedExamples() =>
    Assert.Equal(
      ["Given a target of 20 °C, when the user sets 4 °C, then the change is rejected", "Given a target of 20 °C, when the user sets 31 °C, then the change is rejected"],
      _refinement!.Answers.Rules[0].Examples);
}
