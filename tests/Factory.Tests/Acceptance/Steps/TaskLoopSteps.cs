using Factory.Core.Domain;
using Factory.Executors.Fake;
using Factory.Persistence;
using Factory.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>Step bindings of TaskLoop.feature (REQ-026).</summary>
[Binding]
public sealed class TaskLoopSteps(DemoContext demo)
{
  [Given(@"^the factory runs in demo mode with implement-in-tasks allowing (\d+) fix rounds$")]
  public void GivenDemoModeWithFixRounds(int rounds)
  {
    demo.Config = new FactoryConfigCopy();
    demo.Config.Replace("run-types.yaml", "maxFixRounds: 2", $"maxFixRounds: {rounds}");
    demo.App = new DemoApp { ConfigDirectory = demo.Config.Directory };
  }

  [Given("the factory runs in demo mode with a copy of its configuration")]
  public void GivenDemoModeWithACopy()
  {
    demo.Config = new FactoryConfigCopy();
    demo.App = new DemoApp { ConfigDirectory = demo.Config.Directory };
  }

  [When("implement-ticket becomes a task loop")]
  public void WhenImplementTicketBecomesATaskLoop() =>
    demo.Config!.Replace("run-types.yaml", "    maxPatchLines: 600\n    skills: [skills/csharp-conventions.md]\n    budget:\n      maxPremiumRequests: 30", "    maxPatchLines: 600\n    skills: [skills/csharp-conventions.md]\n    taskLoop: {}\n    budget:\n      maxPremiumRequests: 30");

  [Then("the run failed with the summary {string}")]
  public async Task ThenTheRunFailedWithTheSummary(string summary)
  {
    var run = await RunAsync();
    Assert.Equal((RunStatus.Failed, summary), (run.Status, run.Result!.Summary));
  }

  [Then("the run is categorised {string}")]
  public async Task ThenTheRunIsCategorised(string category) =>
    Assert.Equal(category, Factory.Core.Runs.FailureCategories.Name((await RunAsync()).Result!.FailureCategory!.Value));

  [Then("the run's steps hold, in this order:")]
  public async Task ThenTheStepsHold(DataTable table)
  {
    var expected = table.Rows.Select(r => r["step"]).ToList();
    Assert.Equal(expected, (await RunAsync()).Result!.StepsTaken);
  }

  [Then(@"^the run's patch is the one-shot patch of (ACME-\d+)$")]
  public async Task ThenThePatchIsTheOneShotPatch(string key) =>
    Assert.Equal(WithoutIndexLines(FakeExecutor.LoadPatch(key)!), WithoutIndexLines((await RunAsync()).Result!.Patch));

  [Then("the run's token usage includes {string} and {string}")]
  public async Task ThenTheTokenUsageIncludes(string first, string second)
  {
    var sources = (await RunAsync()).Result!.TokenUsage.Where(t => t.Tokens > 0).Select(t => t.Source).ToList();
    Assert.Contains(first, sources);
    Assert.Contains(second, sources);
  }

  [Then("the run failed with the open question {string}")]
  public async Task ThenTheRunFailedWithTheQuestion(string question)
  {
    var run = await RunAsync();
    Assert.Equal(RunStatus.Failed, run.Status);
    Assert.Contains(run.Result!.OpenQuestions, q => q.StartsWith(question, StringComparison.Ordinal));
  }

  // Blob ids in "index" lines depend on how the diff was made; the change itself must be the same.
  private static List<string> WithoutIndexLines(string patch) =>
    patch.Replace("\r", "").Split('\n').Where(l => !l.StartsWith("index ", StringComparison.Ordinal)).Select(l => l.TrimEnd()).Where(l => l.Length > 0).ToList();

  private async Task<Run> RunAsync()
  {
    var contexts = demo.RequireApp().Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>();
    await using var db = await contexts.CreateDbContextAsync();
    return await db.Runs.AsNoTracking().Include(r => r.Result).SingleAsync();
  }
}
