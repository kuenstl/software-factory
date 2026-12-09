using System.Net.Http.Json;
using Factory.Tests.Support;
using Factory.Web.Api;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>Step bindings of ServerHosting.feature (REQ-018, ADR-0037).</summary>
[Binding]
public sealed class ServerHostingSteps(DemoContext demo)
{
  private Exception? _start;

  [Given("the factory runs as a team server for {string}")]
  public void GivenATeamServer(string group) => demo.App = new DemoApp { ServerGroup = group };

  [Given("{string} in {string} is signed in with Windows")]
  public void GivenSignedIn(string user, string group) => demo.RequireApp().WindowsUser = (user, [group]);

  [When(@"^an anonymous client reads (/\S+)$")]
  public async Task WhenAnAnonymousClientReads(string path) => demo.Response = await demo.RequireApp().CreateClient().GetAsync(path);

  [Then("every audit entry of {word} names {string}")]
  public async Task ThenEveryAuditEntryNames(string target, string user)
  {
    var entries = (await demo.RequireApp().CreateClient().GetFromJsonAsync<List<AuditEntryDto>>("/api/audit"))!
      .Where(e => e.Target.Contains(target, StringComparison.Ordinal))
      .ToList();
    Assert.NotEmpty(entries);
    Assert.All(entries, e => Assert.Equal(user, e.Actor));
  }

  [Given("a team server is configured without {word}")]
  public void GivenAServerWithout(string setting)
  {
    var app = new DemoApp { ServerGroup = "CORP\\Factory-Users" };
    app.MissingServerSettings.Add(setting);
    demo.App = app;
  }

  [When("the team server starts")]
  public void WhenTheServerStarts() => _start = Record.Exception(() => demo.RequireApp().Services);

  [Then("the server start stops naming {string}")]
  public void ThenTheServerStartStops(string setting) =>
    Assert.Contains(setting, Assert.IsType<InvalidOperationException>(_start).Message);
}
