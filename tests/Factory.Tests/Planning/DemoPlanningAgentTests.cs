using Factory.Core.Domain;
using Factory.Core.Planning;
using Factory.Executors.Fake;
using Factory.Tests.Support;

namespace Factory.Tests.Planning;

/// <summary>REQ-034 AC1, AC6: the demo planning agent's research, plans and split.</summary>
public class DemoPlanningAgentTests
{
  private readonly DemoPlanningAgent _agent = new();

  private static PlanningPrompt Prompt(string key, params string[] rules) =>
    new(DemoSpecs.TicketOf(key), "spec", rules, "Plan it.");

  [Fact]
  public async Task PlanAsync_WhenTheTicketIsCurated_ShouldCoverEveryRule()
  {
    var prompt = Prompt("ACME-101", "The target is lowered at night", "The set target applies by day");

    var plan = await _agent.PlanAsync(prompt, await _agent.ResearchAsync(prompt));

    Assert.True(PlanReview.Passes(new ImplementationPlan { Tasks = [.. plan.Tasks], Risks = plan.Risks, Rollback = plan.Rollback, OutOfScope = plan.OutOfScope }, prompt.Rules));
  }

  [Fact]
  public async Task PlanAsync_WhenTheTicketIsNotCurated_ShouldPlanOneTaskPerRuleAndLeaveTheFilesToTheDeveloper()
  {
    var prompt = Prompt("ACME-103", "Warn below 10 %", "Warn once a day");

    var plan = await _agent.PlanAsync(prompt, await _agent.ResearchAsync(prompt));

    Assert.Equal([1, 2], plan.Tasks.Select(t => Assert.Single(t.Rules)));
    Assert.All(plan.Tasks, t => Assert.Empty(t.Files));
    Assert.Contains("name the files", await _agent.ResearchAsync(prompt));
    var draft = new ImplementationPlan { Tasks = [.. plan.Tasks], Risks = plan.Risks, Rollback = plan.Rollback, OutOfScope = plan.OutOfScope };
    Assert.False(PlanReview.Checks(draft, prompt.Rules).Single(c => c.Label == PlanReview.FilesCheck).Met);
  }

  [Fact]
  public async Task PlanAsync_WhenTheRefinementHasFewerRulesThanTheCuratedPlan_ShouldPlanFromTheRules()
  {
    var plan = await _agent.PlanAsync(Prompt("ACME-105", "Only one rule"), "");

    Assert.Equal([1], Assert.Single(plan.Tasks).Rules);
  }

  [Fact]
  public async Task SplitAsync_WhenATaskHasSeveralFiles_ShouldMakeOneTaskPerFileKeepingRulesAndCheck()
  {
    var task = new PlanTask { Title = "Big", Files = ["src/A.cs", "src/B.cs"], Rules = [1, 2], Check = "Tests pass", Size = TaskSize.L };

    var parts = await _agent.SplitAsync(Prompt("ACME-104", "r1", "r2"), task);

    Assert.Equal(["src/A.cs", "src/B.cs"], parts.Select(p => Assert.Single(p.Files)));
    Assert.All(parts, p => Assert.Equal(("1,2", "Tests pass", TaskSize.M), (string.Join(',', p.Rules), p.Check, p.Size)));
  }

  [Fact]
  public async Task SplitAsync_WhenATaskHasOneFile_ShouldMakeItMedium() =>
    Assert.Equal(TaskSize.M, Assert.Single(await _agent.SplitAsync(Prompt("ACME-104", "r1"), new PlanTask { Files = ["src/A.cs"], Rules = [1], Size = TaskSize.L })).Size);
}
