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
public sealed class DemoModeSteps(DemoContext demo)
{
  private string _html = "";
  private ContextBundle? _bundle;
  private ExecutionResult? _result;

  [Given("the factory runs in demo mode")]
  public void GivenTheFactoryRunsInDemoMode() => demo.App = new DemoApp();

  [Given("the factory runs in demo mode with a broken factory configuration")]
  public void GivenDemoModeWithABrokenConfiguration()
  {
    demo.Config = new FactoryConfigCopy();
    demo.Config.BreakFirstZoneTier();
    demo.App = new DemoApp { ConfigDirectory = demo.Config.Directory };
  }

  [Given(@"^the factory runs in demo mode where ([\w-]+) runs at autonomy ([\w-]+)$")]
  public void GivenDemoModeWithAutonomy(string runType, string autonomy)
  {
    demo.Config = new FactoryConfigCopy();
    demo.Config.Replace("run-types.yaml", $"  {runType}:\n", $"  {runType}:\n    autonomy: {autonomy}\n");
    demo.App = new DemoApp { ConfigDirectory = demo.Config.Directory };
  }

  [Then(@"^""Refine"" is listed for (.+) and (ACME-\d+) in stage I$")]
  public void ThenRefineIsListedFor(string list, string last)
  {
    var subjects = InboxRows().Where(r => r.Contains("data-kind=\"Refine\"") && r.Contains(">I</span>") && r.Contains(">Refine</a>"))
      .Select(r => System.Text.RegularExpressions.Regex.Match(r, "class=\"subject\">([^<]+)<").Groups[1].Value);
    Assert.Equal(list.Split(", ").Append(last), subjects);
  }

  [Then("the navigation shows {int} items for I Refine")]
  public void ThenTheNavigationShowsTheCount(int count) =>
    Assert.Matches($"<span>Refine</span>\\s*<span class=\"count[^\"]*\" aria-label=\"{count} open\">{count}</span>", _html);

  [Then("the first item is {string} with {int} problem")]
  public void ThenTheFirstItemIs(string action, int problems)
  {
    var first = InboxRows().First();
    Assert.Contains($">{action}</a>", first);
    Assert.Contains($"<span class=\"detail\">{problems} problem</span>", first);
  }

  [Then(@"^the ticket list shows (ACME-\d+) ""(.+)"" as ""(.+)""$")]
  public void ThenTheTicketListShows(string key, string summary, string state)
  {
    var table = _html[_html.IndexOf("id=\"tickets\"", StringComparison.Ordinal)..];
    var row = table[table.IndexOf($"<td class=\"key\">{key}</td>", StringComparison.Ordinal)..];
    row = row[..row.IndexOf("</tr>", StringComparison.Ordinal)];
    Assert.Contains($"<td>{summary}</td>", row);
    Assert.Contains($">{state}</span>", row);
  }

  [When("I open the overview page")]
  public Task WhenIOpenTheOverviewPage() => OpenAsync("/");

  private int _status;

  [When("another machine opens the overview page")]
  public async Task WhenAnotherMachineOpensTheOverviewPage()
  {
    var context = await demo.RequireApp().Server.SendAsync(c =>
    {
      c.Request.Method = "GET";
      c.Request.Path = "/";
      c.Connection.RemoteIpAddress = IPAddress.Parse("10.1.2.3");
    });
    _status = context.Response.StatusCode;
  }

  [Then("it is not signed in")]
  public void ThenItIsNotSignedIn() => Assert.Equal((int)HttpStatusCode.Unauthorized, _status);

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

  [Then("I can navigate to Needs you, Refine, Plan, Morning report, Review, Health & settings, Audit log")]
  public void ThenICanNavigateToEveryFeaturePage()
  {
    var nav = _html[_html.IndexOf("<nav class=\"nav\"", StringComparison.Ordinal)..];
    nav = nav[..nav.IndexOf("</nav>", StringComparison.Ordinal)];
    foreach (var (label, href) in new[] { ("Needs you", ""), ("Refine", "refinement"), ("Plan", "runs"), ("Morning report", "morning-report"), ("Review", "review"), ("Health &amp; settings", "health"), ("Audit log", "audit") })
    {
      Assert.Contains($"href=\"{href}\"", nav);
      Assert.Contains($"<span>{label}</span>", nav);
    }
  }

  [Then("I see an entry {string} by {string}")]
  public void ThenISeeAnEntryBy(string action, string actor)
  {
    Assert.Contains($"<code>{action}</code>", _html);
    Assert.Matches($"<td data-label=\"Who\">{actor}</td>", _html);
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

  private IEnumerable<string> InboxRows()
  {
    var inbox = _html[_html.IndexOf("id=\"inbox\"", StringComparison.Ordinal)..];
    inbox = inbox[..inbox.IndexOf("</ol>", StringComparison.Ordinal)];
    return inbox.Split("<li", StringSplitOptions.RemoveEmptyEntries).Skip(1);
  }

  private async Task OpenAsync(string path)
  {
    var response = await demo.RequireApp().CreateClient().GetAsync(path);
    Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    _html = await response.Content.ReadAsStringAsync();
  }
}
