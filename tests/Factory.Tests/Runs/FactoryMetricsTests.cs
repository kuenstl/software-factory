using Factory.Core.Domain;
using Factory.Core.Execution;
using Factory.Core.Runs;

namespace Factory.Tests.Runs;

public class FactoryMetricsTests
{
  private static readonly DateTimeOffset T0 = new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);

  private static Run Run(
    int id,
    RunStatus status = RunStatus.Succeeded,
    string ticket = "ACME-101",
    string version = "v1",
    string? group = null,
    long tokens = 100,
    int passed = 0,
    int total = 0,
    ExecutionStatus execution = ExecutionStatus.Succeeded) => new()
    {
      Id = id,
      TicketKey = ticket,
      RunType = "implement-ticket",
      PromptVersion = version,
      Status = status,
      ExperimentGroup = group,
      Result = status is RunStatus.Planned or RunStatus.Running ? null : new RunResult
      {
        Status = execution,
        ScenariosPassed = total == 0 ? null : passed,
        ScenariosTotal = total == 0 ? null : total,
        TokenUsage = [new() { Source = "spec", Tokens = tokens }],
      },
    };

  private static MetricsData Build(IEnumerable<Run> runs, IEnumerable<PullRequestReview>? reviews = null, IEnumerable<ReviewFinding>? findings = null, IReadOnlySet<string>? reportRunTypes = null) =>
    FactoryMetrics.Build(runs, [], reviews ?? [], findings ?? [], reportRunTypes);

  private static ReviewFinding Finding(int pullRequest, FindingSeverity severity, FindingStatus status) =>
    new() { ProjectKey = "ACME", RepositorySlug = "thermostat", PullRequestId = pullRequest, Severity = severity, Status = status };

  private static PullRequestReview Review(int pullRequest, int? runId = null, DateTimeOffset? at = null) =>
    new() { ProjectKey = "ACME", RepositorySlug = "thermostat", PullRequestId = pullRequest, RunId = runId, ReviewedAt = at ?? T0 };

  [Fact]
  public void Build_WhenNoRunHasEnded_ShouldRateNothing()
  {
    var metrics = Build([Run(1, RunStatus.Planned), Run(2, RunStatus.Running)]);

    Assert.Equal(0, metrics.EndedRuns);
    Assert.Null(metrics.Autonomy.WithoutHelp.Share);
    Assert.Null(metrics.Cost.MedianPerRun);
    Assert.Null(metrics.Cost.PerPullRequest);
    Assert.Null(metrics.LeadTime.MedianLead);
    Assert.Null(metrics.LeadTime.FlowEfficiency);
    Assert.Null(metrics.LeadTime.MedianReview);
    Assert.All(metrics.Gates, g => Assert.Null(g.Passed.Share));
    Assert.Null(metrics.Noise.Share);
  }

  [Fact]
  public void Build_WhenRunsEndedDifferently_ShouldCountTheRunsWithoutHelpAndTheRejections()
  {
    var metrics = Build([Run(1), Run(2), Run(3, RunStatus.Rejected), Run(4, RunStatus.Failed, execution: ExecutionStatus.Blocked), Run(5, RunStatus.Running)]);

    Assert.Equal(4, metrics.EndedRuns);
    Assert.Equal(new Ratio(2, 4), metrics.Autonomy.WithoutHelp);
    Assert.Equal(0.5, metrics.Autonomy.WithoutHelp.Share);
    Assert.Equal(new Ratio(1, 4), metrics.Autonomy.Rejected);
  }

  [Fact]
  public void Build_WhenRunsHaveScenarios_ShouldAddUpThePassedScenarios() =>
    Assert.Equal(new Ratio(5, 6), Build([Run(1, passed: 2, total: 3), Run(2, passed: 3, total: 3), Run(3)]).Autonomy.ScenariosPassed);

  [Fact]
  public void Build_WhenRunsHaveCauses_ShouldCountTheRunsPerCauseInTheCategorysOrder()
  {
    var spec = Run(1, RunStatus.Failed);
    spec.Result!.FailureCategory = FailureCategory.Spec;
    var context = Run(2, RunStatus.Failed);
    context.Result!.FailureCategory = FailureCategory.Context;
    var again = Run(3, RunStatus.Failed);
    again.Result!.FailureCategory = FailureCategory.Spec;

    var causes = Build([spec, context, again, Run(4)]).Autonomy.Causes;

    Assert.Equal([new CauseCount(FailureCategory.Context, 1), new CauseCount(FailureCategory.Spec, 2)], causes);
  }

  [Fact]
  public void Build_WhenRunsSpentTokens_ShouldGiveTheTotalTheMedianAndThePerPullRequestCost()
  {
    var withPr = Run(2, tokens: 300);
    withPr.Result!.PullRequestId = 7;

    var cost = Build([Run(1, tokens: 100), withPr, Run(3, RunStatus.Failed, tokens: 200, execution: ExecutionStatus.BudgetExceeded), Run(4, RunStatus.Running)]).Cost;

    Assert.Equal(600, cost.Tokens);
    Assert.Equal(200, cost.MedianPerRun);
    Assert.Equal(1, cost.PullRequests);
    Assert.Equal(600, cost.PerPullRequest);
    Assert.Equal(new Ratio(1, 3), cost.OverBudget);
  }

  [Fact]
  public void Build_WhenAnExperimentGroupHasTwoRuns_ShouldNotCountThemAsRework()
  {
    var metrics = Build([Run(1, group: "ab"), Run(2, version: "v2", group: "ab"), Run(3, ticket: "ACME-102"), Run(4, RunStatus.Failed, ticket: "ACME-102")]);

    Assert.Equal(new Ratio(1, 2), metrics.LeadTime.Rework);
  }

  [Fact]
  public void Build_WhenAReportLevelRunEnded_ShouldLeaveItOutOfTheRework()
  {
    var scan = Run(1);
    scan.RunType = "tech-debt-scan";

    Assert.Equal(new Ratio(0, 1), Build([scan, Run(2)], reportRunTypes: new HashSet<string> { "tech-debt-scan" }).LeadTime.Rework);
  }

  [Fact]
  public void Build_WhenRunsFlowedFromARefinementToTheirReview_ShouldGiveTheLeadTimeFlowEfficiencyAndReviewTime()
  {
    var refinement = new Factory.Core.Domain.Refinement { Id = 1, CreatedAt = T0, ApprovedAt = T0.AddMinutes(30) };
    var run = Run(1);
    run.RefinementId = 1;
    run.CreatedAt = T0.AddMinutes(30);
    run.StartedAt = T0.AddMinutes(90);
    run.FinishedAt = T0.AddMinutes(120);
    run.Result!.Duration = TimeSpan.FromMinutes(20);

    var lead = FactoryMetrics.Build([run], [refinement], [Review(5, runId: 1, at: T0.AddMinutes(150))], []).LeadTime;

    // Refinement 30 min work; Implementation 60 min wait, 20 min work; Verification 10 min work; Review 30 min work.
    Assert.Equal(1, lead.Runs);
    Assert.Equal(TimeSpan.FromMinutes(150), lead.MedianLead);
    Assert.Equal(TimeSpan.FromMinutes(90), lead.Work);
    Assert.Equal(TimeSpan.FromMinutes(150), lead.Lead);
    Assert.Equal(0.6, lead.FlowEfficiency!.Value, 3);
    Assert.Equal(1, lead.ReviewedRuns);
    Assert.Equal(TimeSpan.FromMinutes(30), lead.MedianReview);
  }

  [Fact]
  public void Build_WhenRunsMetTheGates_ShouldGiveEachGatesPassRateInTheOrderARunMeetsThem()
  {
    var verified = Run(1, passed: 3, total: 3);
    verified.Result!.Verified = true;
    var failedTests = Run(2, RunStatus.Failed, passed: 1, total: 3);
    failedTests.Result!.Verified = true;
    failedTests.Result.TestsFailed = 2;
    var crashed = Run(4, RunStatus.Failed, execution: ExecutionStatus.Failed);

    var gates = Build([verified, failedTests, Run(3, RunStatus.Rejected), crashed]).Gates.ToDictionary(g => g.Name);

    Assert.Equal(["Patch guard", "Tests", "Hidden scenarios", "AI review"], Build([]).Gates.Select(g => g.Name));
    Assert.Equal((Station.Implementation, new Ratio(2, 3)), (gates["Patch guard"].Station, gates["Patch guard"].Passed));
    Assert.Equal(new Ratio(1, 2), gates["Tests"].Passed);
    Assert.Equal(new Ratio(1, 2), gates["Hidden scenarios"].Passed);
  }

  [Fact]
  public void Build_WhenPullRequestsWereReviewed_ShouldPassThoseWithoutAKeptMajorFinding()
  {
    var reviews = new[] { Review(1), Review(2), Review(3) };
    var findings = new[]
    {
      Finding(1, FindingSeverity.Critical, FindingStatus.Open),
      Finding(2, FindingSeverity.Major, FindingStatus.Dismissed),
      Finding(3, FindingSeverity.Minor, FindingStatus.Accepted),
    };

    var gate = Build([Run(1)], reviews, findings).Gates.Single(g => g.Name == "AI review");

    Assert.Equal((Station.Review, new Ratio(2, 3)), (gate.Station, gate.Passed));
  }

  [Fact]
  public void Build_WhenFindingsWereDecided_ShouldGiveTheDismissedOnesAsNoise()
  {
    var findings = new[]
    {
      Finding(1, FindingSeverity.Minor, FindingStatus.Dismissed),
      Finding(1, FindingSeverity.Minor, FindingStatus.Accepted),
      Finding(1, FindingSeverity.Minor, FindingStatus.Posted),
      Finding(1, FindingSeverity.Minor, FindingStatus.Dismissed),
      Finding(1, FindingSeverity.Minor, FindingStatus.Open),
    };

    Assert.Equal(new Ratio(2, 4), Build([Run(1)], findings: findings).Noise);
  }

  [Fact]
  public void CommentsActedOn_WhenPostedFindingsChangedOrWereTakenByAFixThatPushed_ShouldCountThemOfThePosted()
  {
    var fix = Run(2);
    fix.FixOfRunId = 1;
    var failedFix = Run(3, RunStatus.Failed);
    failedFix.FixOfRunId = 1;
    Run[] runs = [Run(1), fix, failedFix];
    var findings = new[]
    {
      Finding(1, FindingSeverity.Minor, FindingStatus.Posted), Finding(1, FindingSeverity.Minor, FindingStatus.Posted),
      Finding(1, FindingSeverity.Minor, FindingStatus.Posted), Finding(1, FindingSeverity.Minor, FindingStatus.Posted),
      Finding(1, FindingSeverity.Minor, FindingStatus.Accepted),
    };
    findings[0].ActedOnAt = DateTimeOffset.UnixEpoch;
    findings[1].FixRunId = 2;
    findings[2].FixRunId = 3;
    findings[4].ActedOnAt = DateTimeOffset.UnixEpoch;

    Assert.Equal(new Ratio(2, 4), Build(runs, findings: findings).CommentsActedOn);
  }

  [Fact]
  public void Build_WhenTwoVersionsSucceeded_ShouldNameTheHigherScoreBetter() =>
    Assert.Equal("v2", Assert.Single(Build([Run(1, group: "ab", passed: 2, total: 3, tokens: 10), Run(2, version: "v2", group: "ab", passed: 3, total: 3)]).Experiments).Better!.Run.PromptVersion);

  [Fact]
  public void Build_WhenScoresAreEqual_ShouldNameTheCheaperBetter() =>
    Assert.Equal("v1", Build([Run(1, group: "ab", passed: 3, total: 3, tokens: 10), Run(2, version: "v2", group: "ab", passed: 3, total: 3)]).Experiments[0].Better!.Run.PromptVersion);

  [Fact]
  public void Build_WhenARunOfAGroupHasNotEnded_ShouldNameNoWinnerYet()
  {
    var experiment = Assert.Single(Build([Run(1, group: "ab", passed: 3, total: 3), Run(2, RunStatus.Running, version: "v2", group: "ab")]).Experiments);

    Assert.Null(experiment.Better);
    Assert.Equal(1, experiment.Waiting);
  }

  [Fact]
  public void Build_WhenEveryRunOfAGroupHasEnded_ShouldWaitForNone() =>
    Assert.Equal(0, Assert.Single(Build([Run(1, group: "ab", passed: 3, total: 3), Run(2, RunStatus.Failed, version: "v2", group: "ab")]).Experiments).Waiting);

  [Fact]
  public void Build_WhenNoRunOfAGroupSucceeded_ShouldNameNoWinner() =>
    Assert.Null(Build([Run(1, RunStatus.Rejected, group: "ab"), Run(2, RunStatus.Failed, version: "v2", group: "ab")]).Experiments[0].Better);

  [Fact]
  public void Build_WhenThereAreSeveralExperiments_ShouldListTheNewestFirstWithItsRunsInOrder()
  {
    var experiments = Build([Run(1, group: "old"), Run(2, version: "v2", group: "old"), Run(3, group: "new"), Run(4, version: "v2", group: "new")]).Experiments;

    Assert.Equal(["new", "old"], experiments.Select(e => e.Group));
    Assert.Equal([3, 4], experiments[0].Runs.Select(r => r.Run.Id));
  }

  [Fact]
  public void Build_WhenAReportLevelRunHasOpenQuestions_ShouldListThemAsFindingsNotSuggestions()
  {
    // REQ-025 AC4: a scan's items are candidates for tickets, not advice for the prompt or spec.
    var scan = Run(1);
    scan.RunType = "tech-debt-scan";
    scan.Result!.OpenQuestions = ["src/A.cs: duplicated loop"];
    var implement = Run(2);
    implement.Result!.OpenQuestions = ["Which file holds the schedule?"];

    var metrics = Build([scan, implement], reportRunTypes: new HashSet<string> { "tech-debt-scan" });

    Assert.Equal(new Finding(scan.TicketKey, 1, "tech-debt-scan", "src/A.cs: duplicated loop"), Assert.Single(metrics.Findings));
    Assert.Equal(new Suggestion("ACME-101", 2, "Which file holds the schedule?", "AGENTS.md or a skill"), Assert.Single(metrics.Suggestions));
  }

  [Fact]
  public void Build_WhenAReportLevelRunFailed_ShouldListNoFindings()
  {
    var scan = Run(1, RunStatus.Failed);
    scan.RunType = "tech-debt-scan";
    scan.Result!.OpenQuestions = ["src/A.cs: duplicated loop"];

    Assert.Empty(Build([scan], reportRunTypes: new HashSet<string> { "tech-debt-scan" }).Findings);
  }

  [Theory]
  [InlineData("Which test project should the new tests go in?", "AGENTS.md or a skill")]
  [InlineData("What should happen when the target is exactly 30 °C?", "the spec")]
  [InlineData("I was told to keep the change small but not how small.", "the prompt")]
  public void TargetOf_WhenGivenAnOpenQuestion_ShouldPointAtWhatToImprove(string question, string target) =>
    Assert.Equal(target, FactoryMetrics.TargetOf(question));

  [Fact]
  public void Share_WhenTheBaseIsZero_ShouldBeNullNotZero() => Assert.Null(new Ratio(0, 0).Share);
}
