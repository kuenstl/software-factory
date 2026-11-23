using Factory.Core.Bundles;
using Factory.Core.Execution;
using Factory.Core.TaskLoop;
using Factory.Executors.Copilot;
using Factory.Executors.Fake;
using Factory.Tests.Support;

namespace Factory.Tests.TaskLoop;

/// <summary>REQ-017 AC11: the demo planner plans one task per spec rule.</summary>
public class DemoTaskPlannerTests
{
  [Fact]
  public async Task PlanAsync_WhenTheSpecHasRules_ShouldPlanOneTaskPerRuleWithItsExamples()
  {
    var plan = await new DemoTaskPlanner().PlanAsync(new TaskPlanRequest("", "ACME-101", "", DemoSpecs.Acme101Spec, ["src/Acme.Thermostat/Thermostat.cs"], 8));

    Assert.Equal(["The target is lowered at night", "The set target applies by day"], plan.Tasks.Select(t => t.Title));
    Assert.Contains("when it is 23:00", plan.Tasks[0].Brief);
    Assert.DoesNotContain("12:00", plan.Tasks[0].Brief);
    Assert.Equal(["src/Acme.Thermostat/Thermostat.cs"], plan.Tasks[1].Files);
  }

  [Fact]
  public async Task PlanAsync_WhenTheSpecHasNoRules_ShouldPlanOneTask() =>
    Assert.Single((await new DemoTaskPlanner().PlanAsync(new TaskPlanRequest("", "ACME-109", "", "# Spec\n\nJust do it.", [], 8))).Tasks);
}
