using Factory.Core.Domain;
using Factory.Core.Refinement;

namespace Factory.Tests.Refinements;

/// <summary>REQ-002 AC22, ADR-0050, ADR-0081, ADR-k99k: what a check against today's code adds to the Definition of Ready.</summary>
public class ScenarioChecksTests
{
  private static readonly List<FeatureFile> Hidden = [new() { FileName = "a.feature", Content = "Feature: A" }, new() { FileName = "b.feature", Content = "Feature: B" }];

  private static Core.Domain.Refinement Checked(bool refactoring, params (bool Ran, bool Passed)[] outcomes) =>
    Checked(refactoring, outcomes.Select(o => (o.Ran, o.Passed, false)).ToArray());

  private static Core.Domain.Refinement Checked(bool refactoring, params (bool Ran, bool Passed, bool Unbound)[] outcomes) => new()
  {
    HiddenScenarios = Hidden,
    Refactoring = refactoring,
    ScenarioCheck = new ScenarioCheck
    {
      Commit = "abc",
      ScenariosHash = ScenarioChecks.Hash(Hidden),
      Outcomes = outcomes.Select((o, i) => new ScenarioCheckOutcome { Feature = $"f{i}", Ran = o.Ran, Passed = o.Passed, Unbound = o.Unbound }).ToList(),
    },
  };

  [Fact]
  public void Ready_WhenNothingWasChecked_ShouldAskForTheCheck() =>
    Assert.Equal([new ReadyCheck(ScenarioChecks.Checked, false)], ScenarioChecks.Ready(new Core.Domain.Refinement { HiddenScenarios = Hidden }));

  [Fact]
  public void Ready_WhenTheScenariosChangedSinceTheCheck_ShouldAskForANewCheck()
  {
    var refinement = Checked(false, (true, true), (true, true));
    refinement.HiddenScenarios = [new() { FileName = "a.feature", Content = "Feature: A changed" }];

    Assert.Equal([new ReadyCheck(ScenarioChecks.Checked, false)], ScenarioChecks.Ready(refinement));
  }

  [Fact]
  public void Ready_WhenTheDraftHasNoHiddenScenarios_ShouldAskNothingMore() =>
    Assert.Empty(ScenarioChecks.Ready(new Core.Domain.Refinement()));

  [Fact]
  public void DefinitionOfReady_WhenNothingWasChecked_ShouldNotBeMet() =>
    Assert.Contains(new ReadyCheck(ScenarioChecks.Checked, false), RefinementDraft.DefinitionOfReady(new Core.Domain.Refinement { HiddenScenarios = Hidden }));

  [Theory]
  [InlineData(true, false, true)]
  [InlineData(false, false, true)]
  [InlineData(true, true, false)]
  public void Ready_WhenNotARefactoring_ShouldFailOnlyWhenEveryScenarioPasses(bool ran, bool passed, bool met) =>
    Assert.Equal(new ReadyCheck(ScenarioChecks.SomeScenarioFails, met), ScenarioChecks.Ready(Checked(false, (true, true), (ran, passed)))[0]);

  [Theory]
  [InlineData(true, true, true)]
  [InlineData(false, false, true)]
  [InlineData(true, false, false)]
  public void Ready_WhenARefactoring_ShouldFailWhenAScenarioThatRanFails(bool ran, bool passed, bool met) =>
    Assert.Equal(new ReadyCheck(ScenarioChecks.EveryScenarioPasses, met), ScenarioChecks.Ready(Checked(true, (true, true), (ran, passed)))[0]);

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void Ready_WhenAScenarioHasAStepWithoutABinding_ShouldFailEitherWay(bool refactoring) =>
    Assert.Contains(new ReadyCheck(ScenarioChecks.EveryStepBound, false), ScenarioChecks.Ready(Checked(refactoring, (true, false, false), (false, false, true))));

  [Fact]
  public void Ready_WhenAScenarioDidNotBuildWithEveryStepBound_ShouldNotBlockOnBindings() =>
    Assert.Contains(new ReadyCheck(ScenarioChecks.EveryStepBound, true), ScenarioChecks.Ready(Checked(false, (true, false, false), (false, false, false))));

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

  // REQ-qj87 AC6, AC7: a scenario that needs the code seam fails today; a check where nothing ran checks nothing.
  private static Core.Domain.Refinement NeedingTheSeam(bool refactoring)
  {
    var refinement = Checked(refactoring, (false, false, false), (false, false, false));
    refinement.ScenarioCheck!.Outcomes.ForEach(o => o.NeedsSeam = true);
    return refinement;
  }

  [Fact]
  public void Ready_WhenEveryScenarioNeedsTheCodeSeam_ShouldCountThemAsFailingToday() =>
    Assert.All(ScenarioChecks.Ready(NeedingTheSeam(false)), c => Assert.True(c.Met, c.Label));

  [Fact]
  public void Ready_WhenARefactoringNeedsTheCodeSeam_ShouldBlockApproval() =>
    Assert.Contains(new ReadyCheck(ScenarioChecks.EveryScenarioPasses, false), ScenarioChecks.Ready(NeedingTheSeam(true)));

  [Fact]
  public void Ready_WhenNoHiddenScenarioRan_ShouldAskForScenariosThatRun() =>
    Assert.Contains(new ReadyCheck(ScenarioChecks.SomeScenarioRuns, false), ScenarioChecks.Ready(Checked(false, (false, false, false), (false, false, false))));

  [Fact]
  public void Ready_WhenOneHiddenScenarioRan_ShouldNotAskForScenariosThatRun() =>
    Assert.Contains(new ReadyCheck(ScenarioChecks.SomeScenarioRuns, true), ScenarioChecks.Ready(Checked(false, (true, false, false), (false, false, false))));
}
