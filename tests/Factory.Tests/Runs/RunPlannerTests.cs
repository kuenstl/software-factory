using Factory.Core.Domain;
using Factory.Core.Runs;
using static Factory.Tests.Runs.NightTestData;

namespace Factory.Tests.Runs;

public class RunPlannerTests
{
  private static readonly DateOnly Night = new(2026, 11, 19);
  private static readonly Dictionary<string, int> Approved = new() { ["ACME-101"] = 7 };

  private static PlanRequest Request(string[] keys, string[] versions, bool startNow = false, string executor = "fake") =>
    new(keys, "implement-ticket", versions, executor, startNow, Night, "dev", At(19, 15));

  [Fact]
  public void Plan_WhenTwoVersionsAreChosen_ShouldPlanOneRunPerVersionWithTheConfigCommit()
  {
    var outcome = RunPlanner.Plan(Request(["ACME-101"], ["v1", "v2"]), Approved, Config(), ["fake"], 0);

    Assert.True(outcome.Accepted);
    Assert.Equal(["v1", "v2"], outcome.Runs.Select(r => r.PromptVersion));
    Assert.All(outcome.Runs, r => Assert.Equal(("abc123", 7, RunStatus.Planned), (r.FactoryConfigCommit!, r.RefinementId!.Value, r.Status)));
  }

  [Fact]
  public void Plan_WhenStartingNow_ShouldLeaveNotBeforeEmpty() =>
    Assert.Null(Assert.Single(RunPlanner.Plan(Request(["ACME-101"], ["v2"], startNow: true), Approved, Config(), ["fake"], 0).Runs).NotBefore);

  [Fact]
  public void Plan_WhenTheTicketHasNoApprovedRefinement_ShouldRefuseWithTheReason()
  {
    var outcome = RunPlanner.Plan(Request(["ACME-103"], ["v2"]), Approved, Config(), ["fake"], 0);

    Assert.Empty(outcome.Runs);
    Assert.Contains("ACME-103 has no approved refinement", outcome.Problems);
  }

  [Fact]
  public void Plan_WhenTheNightWouldExceedItsLimit_ShouldRefuse() =>
    Assert.Contains(RunPlanner.Plan(Request(["ACME-101"], ["v1", "v2"]), Approved, Config(), ["fake"], 2).Problems, p => p.Contains("the limit is 3"));

  [Fact]
  public void Plan_WhenTheVersionOrExecutorIsUnknown_ShouldNameBoth()
  {
    var problems = RunPlanner.Plan(Request(["ACME-101"], ["v9"], executor: "teamcity"), Approved, Config(), ["fake"], 0).Problems;

    Assert.Contains("implement-ticket has no prompt version v9", problems);
    Assert.Contains("Executor teamcity is not configured", problems);
  }

  [Fact]
  public void Plan_WhenATaskLoopRunTypeIsOnAnExecutorWithoutTaskLoop_ShouldRefuse()
  {
    var config = TaskLoopConfig();

    var problems = RunPlanner.Plan(Request(["ACME-101"], ["v2"], executor: "teamcity"), Approved, config, ["fake", "teamcity"], 0, taskLoopExecutors: ["fake"]).Problems;

    Assert.Equal(["Run type implement-ticket runs as a task loop, which executor teamcity does not support"], problems);
  }

  [Fact]
  public void Plan_WhenATaskLoopRunTypeIsOnAnExecutorWithTaskLoop_ShouldPlan() =>
    Assert.True(RunPlanner.Plan(Request(["ACME-101"], ["v2"]), Approved, TaskLoopConfig(), ["fake"], 0, taskLoopExecutors: ["fake"]).Accepted);

  [Fact]
  public void Plan_WhenTheRunTypeIsNoTaskLoop_ShouldIgnoreTheTaskLoopExecutors() =>
    Assert.True(RunPlanner.Plan(Request(["ACME-101"], ["v2"], executor: "teamcity"), Approved, Config(), ["teamcity"], 0, taskLoopExecutors: ["fake"]).Accepted);

  private static Factory.Core.Configuration.FactoryConfig TaskLoopConfig()
  {
    var config = Config();
    return config with { RunTypes = new Dictionary<string, Factory.Core.Configuration.RunTypeConfig> { ["implement-ticket"] = RunType() with { TaskLoop = new(8, 2) } } };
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
}
