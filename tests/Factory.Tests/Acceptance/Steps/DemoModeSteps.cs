using System.Net;
using Factory.Core.Bundles;
using Factory.Core.Execution;
using Factory.Executors.Fake;
using Factory.Tests.Support;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>
/// Step bindings of DemoMode.feature (REQ-001). Reqnroll creates one instance
/// per scenario and disposes it afterwards, so scenarios share no state.
/// </summary>
[Binding]
public sealed class DemoModeSteps : IDisposable
{
  private DemoApp? _app;
  private string _html = "";
  private ContextBundle? _bundle;
  private ExecutionResult? _result;

  [Given("the factory runs in demo mode")]
  public void GivenTheFactoryRunsInDemoMode() => _app = new DemoApp();

  [When("I open the overview page")]
  public Task WhenIOpenTheOverviewPage() => OpenAsync("/");

  [When("I open the audit log page")]
  public Task WhenIOpenTheAuditLogPage() => OpenAsync("/audit");

  [Then(@"^I see the tickets (.+)$")]
  public void ThenISeeTheTickets(string keys)
  {
    foreach (var key in keys.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
    {
      Assert.Contains($"<td class=\"key\">{key}</td>", _html);
    }
  }

  [Then("I am signed in as {string}")]
  public void ThenIAmSignedInAs(string user) => Assert.Contains($"Signed in as <strong>{user}</strong>", _html);

  [Then("the page shows that demo mode is active")]
  public void ThenThePageShowsThatDemoModeIsActive() => Assert.Contains("Demo mode</span>", _html);

  [Then("I can navigate to Refinement, Run planner, Morning report, Review board, Health & settings, Audit log")]
  public void ThenICanNavigateToEveryFeaturePage()
  {
    foreach (var label in new[] { "Refinement", "Run planner", "Morning report", "Review board", "Health &amp; settings", "Audit log" })
    {
      Assert.Contains($">{label}</a>", _html);
    }
  }

  [Then("I see an entry {string} by {string}")]
  public void ThenISeeAnEntryBy(string action, string actor)
  {
    Assert.Contains($"<code>{action}</code>", _html);
    Assert.Contains($"<td>{actor}</td>", _html);
  }

  [Given("a context bundle for the demo ticket {word}")]
  public void GivenAContextBundleForTheDemoTicket(string key) => _bundle = TestBundles.For(key);

  [When("the FakeExecutor runs it")]
  public async Task WhenTheFakeExecutorRunsIt() =>
    _result = await new FakeExecutor().ExecuteAsync(_bundle!, new WorkspaceInfo("unused", "main", "base"), CancellationToken.None);

  [Then("the run succeeds")]
  public void ThenTheRunSucceeds() => Assert.Equal(ExecutionStatus.Succeeded, _result!.Status);

  [Then("the patch applies cleanly to the demo repository")]
  public async Task ThenThePatchAppliesCleanly()
  {
    using var temp = new TempDirectory();
    Git.CopyDemoRepo(temp.Path);
    var patchFile = Path.Combine(temp.Path, "change.diff");
    await File.WriteAllTextAsync(patchFile, _result!.Patch);

    var (exitCode, output) = await Git.RunAsync(temp.Path, "apply", "--check", patchFile);

    Assert.True(exitCode == 0, output);
  }

  [Then("the run is blocked with an open question")]
  public void ThenTheRunIsBlockedWithAnOpenQuestion()
  {
    Assert.Equal(ExecutionStatus.Blocked, _result!.Status);
    Assert.NotEmpty(_result.Report.OpenQuestions);
  }

  [Then("there is no patch")]
  public void ThenThereIsNoPatch() => Assert.Equal("", _result!.Patch);

  public void Dispose() => _app?.Dispose();

  private async Task OpenAsync(string path)
  {
    var response = await _app!.CreateClient().GetAsync(path);
    Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    _html = await response.Content.ReadAsStringAsync();
  }
}
