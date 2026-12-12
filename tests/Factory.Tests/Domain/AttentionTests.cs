using Factory.Core.Domain;
using Factory.Core.Execution;
using Factory.Core.Health;

namespace Factory.Tests.Domain;

/// <summary>REQ-016: what waits for a person.</summary>
public class AttentionTests
{
  private static Ticket T(string key) => new() { Key = key, Summary = $"Summary of {key}" };

  private static Refinement R(int id, string key, RefinementState state) => new() { Id = id, TicketKey = key, State = state };

  private static ImplementationPlan P(int id, int refinementId, PlanState state) => new() { Id = id, RefinementId = refinementId, TicketKey = "ACME-101", State = state };

  private static IReadOnlyList<AttentionItem> Collect(
    IEnumerable<Ticket>? tickets = null, IEnumerable<Refinement>? refinements = null,
    IEnumerable<Run>? runs = null, IEnumerable<ReviewFinding>? findings = null, int problems = 0, IEnumerable<ImplementationPlan>? plans = null) =>
    Attention.Collect(tickets ?? [], refinements ?? [], runs ?? [], findings ?? [], problems, plans);

  [Fact]
  public void Collect_WhenATicketHasNoRefinement_ShouldAskToRefineIt()
  {
    var item = Assert.Single(Collect([T("ACME-101")]));

    Assert.Equal((AttentionKind.Refine, Stage.Refine, "ACME-101", "Refine"), (item.Kind, item.Stage, item.Subject, item.Action));
  }

  [Fact]
  public void Collect_WhenTheLatestRefinementIsDrafted_ShouldAskToApproveTheSpec()
  {
    var item = Assert.Single(Collect([T("ACME-101")], [R(1, "ACME-101", RefinementState.Approved), R(2, "ACME-101", RefinementState.Drafted)]));

    Assert.Equal("Approve spec", item.Action);
  }

  [Fact]
  public void Collect_WhenARefinementIsStillGrilling_ShouldListNothing()
  {
    Assert.Empty(Collect([T("ACME-101")], [R(1, "ACME-101", RefinementState.Grilling)]));
  }

  [Fact]
  public void Collect_WhenAnApprovedSpecHasNoPlan_ShouldAskToWriteOne()
  {
    var item = Assert.Single(Collect([T("ACME-101")], [R(1, "ACME-101", RefinementState.Approved)]));

    Assert.Equal((AttentionKind.WritePlan, Stage.Plan, "Write plan"), (item.Kind, item.Stage!.Value, item.Action));
  }

  [Fact]
  public void Collect_WhenThePlanIsADraft_ShouldAskToReviewIt()
  {
    var item = Assert.Single(Collect([T("ACME-101")], [R(1, "ACME-101", RefinementState.Approved)], plans: [P(3, 1, PlanState.Drafted)]));

    Assert.Equal((AttentionKind.ReviewPlan, Stage.Plan, "Review plan"), (item.Kind, item.Stage!.Value, item.Action));
  }

  [Fact]
  public void Collect_WhenOnlyAnEarlierRefinementHasAPlan_ShouldAskForANewPlan()
  {
    // REQ-034 AC8: a plan belongs to one approved refinement.
    var item = Assert.Single(Collect([T("ACME-101")], [R(1, "ACME-101", RefinementState.Approved), R(2, "ACME-101", RefinementState.Approved)], plans: [P(3, 1, PlanState.Approved)]));

    Assert.Equal(AttentionKind.WritePlan, item.Kind);
  }

  [Fact]
  public void Collect_WhenAnApprovedPlanHasNoRun_ShouldAskToStartOne()
  {
    var item = Assert.Single(Collect([T("ACME-101")], [R(1, "ACME-101", RefinementState.Approved)], plans: [P(3, 1, PlanState.Approved)]));

    Assert.Equal((AttentionKind.PlanRun, Stage.Plan, "Start a run"), (item.Kind, item.Stage!.Value, item.Action));
  }

  [Fact]
  public void Collect_WhenAnApprovedPlanHasARun_ShouldNotAskToStartAgain()
  {
    Assert.Empty(Collect([T("ACME-101")], [R(1, "ACME-101", RefinementState.Approved)], [new Run { Id = 7, TicketKey = "ACME-101", Status = RunStatus.Planned }], plans: [P(3, 1, PlanState.Approved)]));
  }

  [Theory]
  [InlineData(RunStatus.Failed, null, "Ended failed")]
  [InlineData(RunStatus.Rejected, null, "Ended rejected")]
  [InlineData(RunStatus.Succeeded, ExecutionStatus.Blocked, "Blocked with open questions")]
  public void Collect_WhenARunNeedsReading_ShouldAskToReadTheReport(RunStatus status, ExecutionStatus? result, string why)
  {
    var run = new Run { Id = 7, TicketKey = "ACME-101", Status = status, Result = result is null ? null : new RunResult { Status = result.Value } };

    var item = Assert.Single(Collect(runs: [run]));

    Assert.Equal((Stage.Implement, "run 7", $"ACME-101 · {why}", 7), (item.Stage!.Value, item.Subject, item.Detail, item.RunId!.Value));
  }

  [Fact]
  public void Collect_WhenARunSucceeded_ShouldListNothing()
  {
    Assert.Empty(Collect(runs: [new Run { Id = 7, Status = RunStatus.Succeeded, Result = new RunResult { Status = ExecutionStatus.Succeeded } }]));
  }

  [Fact]
  public void Collect_WhenAPullRequestHasOpenFindings_ShouldListItOnceWithTheCount()
  {
    ReviewFinding F(FindingStatus status) => new() { ProjectKey = "ACME", RepositorySlug = "thermostat", PullRequestId = 12, Status = status };

    var item = Assert.Single(Collect(findings: [F(FindingStatus.Open), F(FindingStatus.Open), F(FindingStatus.Dismissed)]));

    Assert.Equal((Stage.Review, "PR #12", "Decide on 2 findings"), (item.Stage!.Value, item.Subject, item.Action));
  }

  [Fact]
  public void Collect_WhenTheConfigurationIsInvalid_ShouldListItFirst()
  {
    var items = Collect([T("ACME-101")], problems: 2);

    Assert.Equal((AttentionKind.FixConfiguration, "2 problems"), (items[0].Kind, items[0].Detail));
  }

  [Fact]
  public void Collect_WhenItemsSpanStages_ShouldOrderByStageThenKey()
  {
    var items = Collect(
      [T("ACME-10"), T("ACME-9"), T("ACME-2")],
      [R(1, "ACME-2", RefinementState.Approved)],
      [new Run { Id = 3, TicketKey = "ACME-1", Status = RunStatus.Failed }]);

    Assert.Equal(["ACME-9", "ACME-10", "ACME-2", "run 3"], items.Select(i => i.Subject));
  }

  [Fact]
  public void CountByStage_WhenSomeStagesAreEmpty_ShouldStillListEveryStage()
  {
    var counts = Attention.CountByStage(Collect([T("ACME-1"), T("ACME-2")], problems: 1));

    Assert.Equal([2, 0, 0, 0], counts.OrderBy(c => c.Key).Select(c => c.Value));
  }

  [Fact]
  public void Collect_WhenNewFeaturesAreOpen_ShouldListThemUnderRefineByRefinementAndSkipApprovedOnes()
  {
    Refinement Feature(int id, RefinementState state, string key = "") =>
      new() { Id = id, NewFeature = true, TicketKey = key, FeatureSummary = $"Feature {id}", State = state };

    var items = Collect(refinements: [Feature(1, RefinementState.Grilling), Feature(2, RefinementState.Drafted), Feature(3, RefinementState.Approved, "ACME-9")]);

    Assert.Equal(
      [(AttentionKind.Refine, "Feature 1", 1), (AttentionKind.ApproveSpec, "Feature 2", 2)],
      items.Select(i => (i.Kind, i.Detail, i.RefinementId!.Value)));
    Assert.All(items, i => Assert.Equal((Stage.Refine, "New", (string?)null), (i.Stage!.Value, i.Subject, i.TicketKey)));
  }

  [Fact]
  public void Collect_WhenANewFeatureHasNoNameYet_ShouldShowTheStartOfItsFirstMessage()
  {
    var feature = new Refinement { Id = 1, NewFeature = true, FeatureDescription = "Keep pipes from freezing.", State = RefinementState.Grilling };

    var item = Assert.Single(Collect(refinements: [feature]));

    Assert.Equal("Keep pipes from freezing.", item.Detail);
  }

  [Fact]
  public void Collect_WhenATokenExpiresWithinFourteenDays_ShouldAskToRenewItFirst()
  {
    var today = new DateOnly(2026, 12, 12);
    var tokens = new[]
    {
      new TokenExpiry("bitbucket-token", "Bitbucket", true, today.AddDays(30)),
      new TokenExpiry("jira-token", "Jira", true, today.AddDays(3)),
      new TokenExpiry("teamcity-token", "TeamCity", true, today.AddDays(-1)),
      new TokenExpiry("copilot-token", "Copilot", false, null, Required: false),
    };

    var items = Attention.Collect([T("ACME-101")], [], [], [], 1, null, tokens, today);

    Assert.Equal(
      [(AttentionKind.FixConfiguration, "factory/"), (AttentionKind.RenewToken, "teamcity-token"), (AttentionKind.RenewToken, "jira-token"), (AttentionKind.Refine, "ACME-101")],
      items.Select(i => (i.Kind, i.Subject)));
    Assert.Equal(("TeamCity · expired on 2026-12-11", "Jira · expires in 3 days (2026-12-15)", "Renew token", (Stage?)null),
      (items[1].Detail, items[2].Detail, items[2].Action, items[2].Stage));
  }
}
