using System.IO.Compression;
using Factory.Core.Audit;
using Factory.Core.Bundles;
using Factory.Core.Domain;
using Factory.Core.Planning;
using Factory.Persistence;
using Factory.Web.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>Step bindings of ImplementationPlan.feature (REQ-034).</summary>
[Binding]
public sealed class ImplementationPlanSteps(DemoContext demo)
{
  private const string User = "demo.developer";

  private ImplementationPlan? _plan;

  private IServiceProvider Services => demo.RequireApp().Services;

  private PlanningService Planning => Services.GetRequiredService<PlanningService>();

  [When(@"^I write the plan of (ACME-\d+)$")]
  public async Task WhenIWriteThePlan(string key) => _plan = await Planning.WriteAsync(key, User);

  [When(@"^I write and approve the plan of (ACME-\d+)$")]
  public async Task WhenIWriteAndApproveThePlan(string key)
  {
    await WhenIWriteThePlan(key);
    await WhenIApproveThePlan();
  }

  [When("I approve the plan")]
  public async Task WhenIApproveThePlan() => _plan = await Planning.ApproveAsync(Plan.Id, User);

  [When(@"^I split task (\d+) of the plan$")]
  public async Task WhenISplitTask(int number) => _plan = await Planning.SplitAsync(Plan.Id, number - 1, User);

  [When("I remove task {int} and add the open question {string}")]
  public async Task WhenIRemoveATaskAndAddAQuestion(int number, string question)
  {
    var tasks = Plan.Tasks.Where((_, i) => i != number - 1).ToList();
    _plan = await Planning.UpdateAsync(Plan.Id, new PlanEdit(tasks, Plan.Risks, Plan.Rollback, Plan.OutOfScope, [question]), User);
  }

  [Then(@"^the plan has (\d+) tasks$")]
  public void ThenThePlanHasTasks(int count) => Assert.Equal(count, Plan.Tasks.Count);

  [Then("all five checks of the plan pass")]
  public async Task ThenAllChecksPass()
  {
    var checks = await ChecksAsync();
    Assert.Equal(5, checks.Count);
    Assert.All(checks, c => Assert.True(c.Met, $"{c.Number}. {c.Label}: {string.Join("; ", c.Problems)}"));
  }

  [Then(@"^task (\d+) covers rule (\d+), names ""(.+)"" and has the risk (\w+)$")]
  public async Task ThenTaskCoversRule(int number, int rule, string file, string risk)
  {
    var task = Plan.Tasks[number - 1];
    Assert.Contains(rule, task.Rules);
    Assert.Contains(file, task.Files);
    var zones = (await Services.GetRequiredService<FactoryConfigSource>().LoadAsync()).RequireValid().RiskZones;
    Assert.Equal(Enum.Parse<RiskTier>(risk), PlanReview.RiskOf(task, zones));
  }

  [Then("the plan holds the research findings")]
  public void ThenThePlanHoldsTheResearch() => Assert.Contains("src/Acme.Thermostat/Thermostat.cs", Plan.Research);

  [Then("the plan is approved by {string}")]
  public void ThenThePlanIsApproved(string user) => Assert.Equal((PlanState.Approved, user), (Plan.State, Plan.ApprovedBy));

  [Then(@"^the audit log records ""(.+)"" and ""(.+)"" for (ACME-\d+)$")]
  public async Task ThenTheAuditLogRecords(string first, string second, string key)
  {
    var entries = await Services.GetRequiredService<IAuditLog>().ListAsync(100);
    Assert.Contains(entries, e => e.Action == first && e.Target == key && e.Actor == User);
    Assert.Contains(entries, e => e.Action == second && e.Target == key && e.Actor == User);
  }

  [Then(@"^check (\d) ""(.+)"" fails because ""(.+)""$")]
  public async Task ThenCheckFails(int number, string label, string problem)
  {
    var check = (await ChecksAsync()).Single(c => c.Number == number);
    Assert.Equal(label, check.Label);
    Assert.False(check.Met);
    Assert.Contains(problem, check.Problems);
  }

  [Then(@"^approving the plan is refused because of check (\d)$")]
  public Task ThenApprovingIsRefused(int number) => ThenApprovingIsRefusedBecauseOf([number]);

  [Then(@"^approving the plan is refused because of check (\d) and check (\d)$")]
  public Task ThenApprovingIsRefusedForTwo(int first, int second) => ThenApprovingIsRefusedBecauseOf([first, second]);

  [Then(@"^the run's bundle holds plan\.md with ""(.+)""$")]
  public async Task ThenTheBundleHoldsThePlan(string text) => Assert.Contains(text, await BundleFileAsync(BundleFiles.Plan));

  [Then("the run's prompt holds the plan as untrusted data")]
  public async Task ThenThePromptHoldsThePlan() =>
    Assert.Contains("<untrusted-data source=\"plan\">", await BundleFileAsync(BundleFiles.Prompt));

  [Then("the run's impact files are the files of the plan's tasks, each once")]
  public async Task ThenTheImpactFilesAreThePlansFiles() =>
    Assert.Equal(
      ["src/Acme.Thermostat/Thermostat.cs", "tests/Acme.Thermostat.Tests/ThermostatTests.cs"],
      (await BundleFileAsync(BundleFiles.ImpactFiles)).Split('\n', StringSplitOptions.RemoveEmptyEntries));

  [Then("the planning agent was given no impact files")]
  public void ThenTheAgentWasGivenNoImpactFiles() =>
    Assert.DoesNotContain(typeof(PlanningPrompt).GetProperties(), p => p.Name.Contains("Impact", StringComparison.Ordinal));

  [Then("every task of the plan names its files")]
  public void ThenEveryTaskNamesItsFiles() => Assert.All(Plan.Tasks, t => Assert.NotEmpty(t.Files));

  private async Task ThenApprovingIsRefusedBecauseOf(int[] numbers)
  {
    var refused = await Assert.ThrowsAsync<PlanRefusedException>(() => Planning.ApproveAsync(Plan.Id, User));
    var checks = await ChecksAsync();
    foreach (var check in checks)
    {
      Assert.Equal(numbers.Contains(check.Number), refused.Message.Contains($"{check.Number}. {check.Label}", StringComparison.Ordinal));
    }

    Assert.Equal(PlanState.Drafted, (await Planning.FindAsync(Plan.TicketKey))!.Plan!.State);
  }

  private ImplementationPlan Plan => _plan ?? throw new InvalidOperationException("Write a plan first");

  private async Task<IReadOnlyList<PlanCheck>> ChecksAsync() => PlanReview.Checks(Plan, await Planning.RulesOfAsync(Plan));

  private async Task<string> BundleFileAsync(string name)
  {
    await using var db = await Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync();
    var run = await db.Runs.SingleAsync();
    using var zip = ZipFile.OpenRead(run.BundlePath!);
    using var reader = new StreamReader(zip.GetEntry(name)!.Open());
    return await reader.ReadToEndAsync();
  }
}
