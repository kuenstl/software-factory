using Factory.Core.Domain;
using Factory.Core.Runs;
using static Factory.Tests.Runs.NightTestData;

namespace Factory.Tests.Runs;

public class RunPlannerTests
{
  private static readonly DateOnly Night = new(2026, 11, 19);
  private static readonly Dictionary<string, ApprovedPlan> Approved = new() { ["ACME-101"] = new ApprovedPlan(7, 3) };

  private static PlanRequest Request(string[] keys, string[] versions, string? executor = "fake") =>
    new(keys, "implement-ticket", versions, executor, Night, "dev", At(19, 15));

  [Fact]
  public void Plan_WhenTwoVersionsAreChosen_ShouldPlanOneRunPerVersionWithTheConfigCommit()
  {
    var outcome = RunPlanner.Plan(Request(["ACME-101"], ["v1", "v2"]), Approved, Config(), ["fake"], 0);

    Assert.True(outcome.Accepted);
    Assert.Equal(["v1", "v2"], outcome.Runs.Select(r => r.PromptVersion));
    Assert.All(outcome.Runs, r => Assert.Equal(("abc123", 7, 3, RunStatus.Planned), (r.FactoryConfigCommit!, r.RefinementId!.Value, r.PlanId!.Value, r.Status)));
  }

  [Fact]
  public void Plan_WhenRunsAreStarted_ShouldStartThemNowWithoutAWindow() =>
    Assert.Null(Assert.Single(RunPlanner.Plan(Request(["ACME-101"], ["v2"]), Approved, Config(), ["fake"], 0).Runs).NotBefore);

  [Fact]
  public void Plan_WhenTheTicketHasNoApprovedPlan_ShouldRefuseWithTheReason()
  {
    var outcome = RunPlanner.Plan(Request(["ACME-103"], ["v2"]), Approved, Config(), ["fake"], 0);

    Assert.Empty(outcome.Runs);
    Assert.Contains("ACME-103 has no approved plan", outcome.Problems);
  }

  [Fact]
  public void Plan_WhenTheRunTypeIsReportOnly_ShouldStartATicketWithoutAnApprovedPlan()
  {
    // REQ-024 AC4: a report-level run changes nothing, so it needs no approved spec.
    var config = Config() with { RunTypes = new Dictionary<string, Factory.Core.Configuration.RunTypeConfig> { ["implement-ticket"] = RunType() with { Autonomy = Factory.Core.Configuration.Autonomy.Report } } };

    var outcome = RunPlanner.Plan(Request(["ACME-103"], ["v2"]), Approved, config, ["fake"], 0);

    Assert.True(outcome.Accepted, string.Join("; ", outcome.Problems));
    Assert.Equal((null, null), (Assert.Single(outcome.Runs).RefinementId, outcome.Runs[0].PlanId));
  }

  [Fact]
  public void Plan_WhenATicketOrVersionIsChosenTwice_ShouldRefuseInsteadOfPlanningItTwice()
  {
    var outcome = RunPlanner.Plan(Request(["ACME-101", "ACME-101"], ["v2", "v2"]), Approved, Config(), ["fake"], 0);

    Assert.Empty(outcome.Runs);
    Assert.Contains("ACME-101 is chosen more than once", outcome.Problems);
    Assert.Contains("Prompt version v2 is chosen more than once", outcome.Problems);
  }

  [Fact]
  public void Plan_WhenTheNightWouldExceedItsLimit_ShouldRefuse() =>
    Assert.Contains(RunPlanner.Plan(Request(["ACME-101"], ["v1", "v2"]), Approved, Config(), ["fake"], 2).Problems, p => p.Contains("the limit is 3"));

  [Fact]
  public void Plan_WhenTheVersionOrExecutorIsUnknown_ShouldNameBoth()
  {
    var problems = RunPlanner.Plan(Request(["ACME-101"], ["v9"], executor: "build-agent"), Approved, Config(), ["fake"], 0).Problems;

    Assert.Contains("implement-ticket has no prompt version v9", problems);
    Assert.Contains("Executor build-agent is not configured", problems);
  }

  [Fact]
  public void GroupExperiments_WhenOneTicketHasTwoRuns_ShouldGroupOnlyThose()
  {
    var runs = new List<Run> { new() { Id = 4, TicketKey = "ACME-101" }, new() { Id = 5, TicketKey = "ACME-101" }, new() { Id = 6, TicketKey = "ACME-102" } };

    RunPlanner.GroupExperiments(runs);

    Assert.Equal(["ab-ACME-101-4", "ab-ACME-101-4", null], runs.Select(r => r.ExperimentGroup));
  }

  [Fact]
  public void Budget_WhenRunsArePlanned_ShouldCountRunsAndTheirTokenBudgets()
  {
    var budget = RunPlanner.Budget(Night, [new Run { RunType = "implement-ticket" }, new Run { RunType = "implement-ticket" }], Config());

    Assert.Equal((2, 3, 800_000L), (budget.Runs, budget.MaxRuns, budget.Tokens));
  }

  [Fact]
  public void Plan_WhenNothingIsChosen_ShouldAskForATicketAndAVersion()
  {
    var outcome = RunPlanner.Plan(Request([], []), Approved, Config(), ["fake"], 0);

    Assert.Contains("Choose at least one ticket", outcome.Problems);
    Assert.Contains("Choose at least one prompt version", outcome.Problems);
  }

  [Fact]
  public void Plan_WhenTheRunTypeIsUnknown_ShouldRefuse()
  {
    var outcome = RunPlanner.Plan(Request(["ACME-101"], ["v1"]) with { RunType = "deploy" }, Approved, Config(), ["fake"], 0);

    Assert.Contains("Run type deploy is not in run-types.yaml", outcome.Problems);
  }

  [Fact]
  public void Plan_WhenTheExecutorIsNotConfigured_ShouldRefuse() =>
    Assert.Contains("Executor gpu is not configured", RunPlanner.Plan(Request(["ACME-101"], ["v1"], executor: "gpu"), Approved, Config(), ["fake"], 0).Problems);

  [Fact]
  public void Plan_WhenNoExecutorIsNamed_ShouldUseTheFirstConfigured()
  {
    var runs = RunPlanner.Plan(Request(["ACME-101"], ["v1", "v2"], executor: null), Approved, Config(), ["claude", "fake"], 0).Runs;

    Assert.Equal(["claude", "claude"], runs.Select(r => r.Executor));
  }

  [Fact]
  public void Plan_WhenNoExecutorIsNamedAndNoneIsConfigured_ShouldRefuse() =>
    Assert.Contains("No executor is configured", RunPlanner.Plan(Request(["ACME-101"], ["v1"], executor: null), Approved, Config(), [], 0).Problems);
}
