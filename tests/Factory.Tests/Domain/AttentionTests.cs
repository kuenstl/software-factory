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
  [InlineData(RunStatus.Failed, null, "Run 7 failed")]
  [InlineData(RunStatus.Rejected, null, "Run 7 was rejected by the patch guard")]
  [InlineData(RunStatus.Cancelled, null, "Run 7 was cancelled")]
  [InlineData(RunStatus.Succeeded, ExecutionStatus.Blocked, "Run 7 is blocked with open questions")]
  public void Collect_WhenARunNeedsReading_ShouldAskToReadTheReportUnderItsTicket(RunStatus status, ExecutionStatus? result, string detail)
  {
    var run = new Run { Id = 7, TicketKey = "ACME-101", Status = status, Result = result is null ? null : new RunResult { Status = result.Value } };

    var item = Assert.Single(Collect(runs: [run]));

    Assert.Equal((Stage.Implement, "ACME-101", detail, 7), (item.Stage!.Value, item.Subject, item.Detail, item.RunId!.Value));
  }

  [Fact]
  public void Collect_WhenTheReportWasMarkedAsRead_ShouldListNothing()
  {
    var run = new Run { Id = 7, TicketKey = "ACME-101", Status = RunStatus.Failed, ReportReadAt = DateTimeOffset.UnixEpoch, ReportReadBy = "dev" };

    Assert.Empty(Collect(runs: [run]));
  }

  [Theory]
  [InlineData(RunStatus.Running)]
  [InlineData(RunStatus.Succeeded)]
  [InlineData(RunStatus.Failed)]
  public void Collect_WhenALaterRunOfTheSameTicketAndRunTypeExists_ShouldDropTheEarlierReport(RunStatus later)
  {
    var runs = new[]
    {
      new Run { Id = 3, TicketKey = "ACME-101", RunType = "implement-ticket", Status = RunStatus.Failed },
      new Run { Id = 5, TicketKey = "ACME-101", RunType = "implement-ticket", Status = later },
    };

    var items = Collect(runs: runs);

    Assert.DoesNotContain(items, i => i.RunId == 3);
  }

  [Fact]
  public void Collect_WhenTheLaterRunHasAnotherRunType_ShouldKeepTheEarlierReport()
  {
    var runs = new[]
    {
      new Run { Id = 3, TicketKey = "ACME-101", RunType = "implement-ticket", Status = RunStatus.Failed },
      new Run { Id = 5, TicketKey = "ACME-101", RunType = "triage", Status = RunStatus.Succeeded },
    };

    var item = Assert.Single(Collect(runs: runs));

    Assert.Equal(3, item.RunId);
  }

  [Fact]
  public void Collect_WhenARunHasNoTicket_ShouldNameTheRun()
  {
    var item = Assert.Single(Collect(runs: [new Run { Id = 4, Status = RunStatus.Failed }]));

    Assert.Equal("run 4", item.Subject);
  }

  [Fact]
  public void Collect_WhenTwoOrMoreTicketsHaveNoRefinement_ShouldFoldThemIntoOneItem()
  {
    var item = Assert.Single(Collect([T("ACME-5"), T("ACME-2"), T("ACME-10"), T("ACME-3"), T("ACME-4")]));

    Assert.Equal(
      (AttentionKind.ChooseTicket, Stage.Refine, "5 tickets", "Not refined yet: ACME-2, ACME-3, ACME-4 and 2 more", "Choose one", "ACME-2"),
      (item.Kind, item.Stage!.Value, item.Subject, item.Detail, item.Action, item.TicketKey));
  }

  [Fact]
  public void Collect_WhenThreeTicketsHaveNoRefinement_ShouldNameThemAll()
  {
    var item = Assert.Single(Collect([T("ACME-1"), T("ACME-2"), T("ACME-3")]));

    Assert.Equal("Not refined yet: ACME-1, ACME-2, ACME-3", item.Detail);
  }

  [Fact]
  public void Collect_WhenTheBacklogIsFolded_ShouldListStartedRefinementsBeforeIt()
  {
    var items = Collect([T("ACME-1"), T("ACME-2"), T("ACME-3")], [R(1, "ACME-3", RefinementState.Drafted)]);

    Assert.Equal([(AttentionKind.ApproveSpec, "ACME-3"), (AttentionKind.ChooseTicket, "2 tickets")], items.Select(i => (i.Kind, i.Subject)));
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

    Assert.Equal(["2 tickets", "ACME-2", "ACME-1"], items.Select(i => i.Subject));
  }

  [Fact]
  public void CountByStage_WhenSomeStagesAreEmpty_ShouldStillListEveryStageAndCountAFoldedItemOnce()
  {
    var counts = Attention.CountByStage(Collect([T("ACME-1"), T("ACME-2")], problems: 1));

    Assert.Equal([1, 0, 0, 0], counts.OrderBy(c => c.Key).Select(c => c.Value));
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

  private static Run Ended(int id, string runType, ExecutionStatus how, DateTimeOffset at) =>
    new() { Id = id, TicketKey = $"ACME-{100 + id}", RunType = runType, Status = RunStatus.Failed, FinishedAt = at, ReportReadAt = at, Result = new RunResult { Status = how } };

  private static readonly DateOnly Today = new(2026, 12, 16);

  private static DateTimeOffset At(int daysAgo) => new(Today.AddDays(-daysAgo).ToDateTime(new TimeOnly(12, 0)), TimeZoneInfo.Local.GetUtcOffset(Today.AddDays(-daysAgo).ToDateTime(new TimeOnly(12, 0))));

  [Fact]
  public void Collect_WhenThreeRunsOfARunTypeEndedOverBudgetOrTimedOutThisWeek_ShouldAskToCheckTheBudget()
  {
    Run[] runs =
    [
      Ended(1, "implement-ticket", ExecutionStatus.BudgetExceeded, At(6)),
      Ended(2, "implement-ticket", ExecutionStatus.TimedOut, At(2)),
      Ended(3, "implement-ticket", ExecutionStatus.BudgetExceeded, At(0)),
      Ended(4, "implement-ticket", ExecutionStatus.Succeeded, At(0)),
      Ended(5, "fix-bug", ExecutionStatus.BudgetExceeded, At(0)),
    ];

    var item = Assert.Single(Attention.Collect([], [], runs, [], 0, null, null, Today));

    Assert.Equal(
      (AttentionKind.CheckBudget, (Stage?)null, "implement-ticket", "3 of 4 runs in the last 7 days ended over budget or timed out", "Check the budget"),
      (item.Kind, item.Stage, item.Subject, item.Detail, item.Action));
  }

  [Fact]
  public void Collect_WhenOneOfTheThreeRunsIsOlderThanAWeek_ShouldNotWarn()
  {
    Run[] runs =
    [
      Ended(1, "implement-ticket", ExecutionStatus.BudgetExceeded, At(7)),
      Ended(2, "implement-ticket", ExecutionStatus.TimedOut, At(2)),
      Ended(3, "implement-ticket", ExecutionStatus.BudgetExceeded, At(0)),
    ];

    Assert.Empty(Attention.Collect([], [], runs, [], 0, null, null, Today));
  }

  [Fact]
  public void Collect_WhenNoDayIsGiven_ShouldNotWarnAboutBudgets()
  {
    var runs = Enumerable.Range(1, 3).Select(i => Ended(i, "implement-ticket", ExecutionStatus.BudgetExceeded, At(0)));

    Assert.Empty(Collect(runs: runs));
  }

  [Fact]
  public void Collect_WhenABudgetWarningAndOtherItemsWait_ShouldListItWithTheFactoryItemsBeforeTheStages()
  {
    var runs = Enumerable.Range(1, 3).Select(i => Ended(i, "implement-ticket", ExecutionStatus.BudgetExceeded, At(0)));

    var items = Attention.Collect([T("ACME-101")], [], runs, [], 1, null, null, Today);

    Assert.Equal([AttentionKind.FixConfiguration, AttentionKind.CheckBudget, AttentionKind.Refine], items.Select(i => i.Kind));
  }
}
