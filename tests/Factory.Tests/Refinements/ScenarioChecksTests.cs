using Factory.Core.Domain;
using Factory.Core.Refinement;

namespace Factory.Tests.Refinements;

/// <summary>REQ-002 AC22, ADR-0050: what a check against today's code adds to the Definition of Ready.</summary>
public class ScenarioChecksTests
{
  private static readonly List<HiddenScenario> Hidden = [new() { FileName = "a.feature", Content = "Feature: A" }, new() { FileName = "b.feature", Content = "Feature: B" }];

  private static Core.Domain.Refinement Checked(bool refactoring, params (bool Ran, bool Passed)[] outcomes) => new()
  {
    HiddenScenarios = Hidden,
    Refactoring = refactoring,
    ScenarioCheck = new ScenarioCheck
    {
      Commit = "abc",
      ScenariosHash = ScenarioChecks.Hash(Hidden),
      Outcomes = outcomes.Select((o, i) => new ScenarioCheckOutcome { Feature = $"f{i}", Ran = o.Ran, Passed = o.Passed }).ToList(),
    },
  };

  [Fact]
  public void Ready_WhenNothingWasChecked_ShouldAskNothingMore() =>
    Assert.Null(ScenarioChecks.Ready(new Core.Domain.Refinement { HiddenScenarios = Hidden }));

  [Fact]
  public void Ready_WhenTheScenariosChangedSinceTheCheck_ShouldIgnoreTheCheck()
  {
    var refinement = Checked(false, (true, true), (true, true));
    refinement.HiddenScenarios = [new() { FileName = "a.feature", Content = "Feature: A changed" }];

    Assert.Null(ScenarioChecks.Ready(refinement));
  }

  [Theory]
  [InlineData(true, false, true)]
  [InlineData(false, false, true)]
  [InlineData(true, true, false)]
  public void Ready_WhenNotARefactoring_ShouldFailOnlyWhenEveryScenarioPasses(bool ran, bool passed, bool met) =>
    Assert.Equal(new ReadyCheck(ScenarioChecks.SomeScenarioFails, met), ScenarioChecks.Ready(Checked(false, (true, true), (ran, passed))));

  [Theory]
  [InlineData(true, true, true)]
  [InlineData(false, false, true)]
  [InlineData(true, false, false)]
  public void Ready_WhenARefactoring_ShouldFailWhenAScenarioThatRanFails(bool ran, bool passed, bool met) =>
    Assert.Equal(new ReadyCheck(ScenarioChecks.EveryScenarioPasses, met), ScenarioChecks.Ready(Checked(true, (true, true), (ran, passed))));

  [Fact]
  public void DefinitionOfReady_WhenAFailingCheckIsStored_ShouldListIt() =>
    Assert.Contains(RefinementDraft.DefinitionOfReady(Checked(false, (true, true))), c => c == new ReadyCheck(ScenarioChecks.SomeScenarioFails, false));

  [Fact]
  public void SendBack_WhenADraftWasChecked_ShouldForgetTheCheck()
  {
    var refinement = Checked(false, (true, true));
    refinement.State = RefinementState.Drafted;

    RefinementConversation.SendBack(refinement, "why", DateTimeOffset.UnixEpoch);

    Assert.Null(refinement.ScenarioCheck);
  }
}
