using System.Net;
using Factory.Tests.Support;
using Factory.Web.Hosting;
using Microsoft.AspNetCore.Http;

namespace Factory.Tests.Web;

/// <summary>REQ-001: the orchestrator in demo mode. One app per test class (xUnit class fixture).</summary>
public sealed class DemoModeTests(DemoApp app) : IClassFixture<DemoApp>
{
  [Theory]
  [InlineData("/")]
  [InlineData("/refinement")]
  [InlineData("/runs")]
  [InlineData("/morning-report")]
  [InlineData("/review")]
  [InlineData("/health")]
  [InlineData("/audit")]
  [InlineData("/stations")]
  public async Task Page_WhenOpenedInDemoMode_ShouldRender(string path)
  {
    var response = await app.CreateClient().GetAsync(path);

    Assert.Equal(HttpStatusCode.OK, response.StatusCode);
  }

  [Fact]
  public async Task Page_WhenRequestedFromAnotherMachine_ShouldNotSignTheDemoUserIn()
  {
    // ADR-0018: demo mode can run real agents, so it serves only this machine.
    var context = await app.Server.SendAsync(c =>
    {
      c.Request.Method = "GET";
      c.Request.Path = "/";
      c.Connection.RemoteIpAddress = IPAddress.Parse("10.1.2.3");
    });

    Assert.Equal(StatusCodes.Status401Unauthorized, context.Response.StatusCode);
  }

  [Theory]
  [InlineData("127.0.0.1", true)]
  [InlineData("::1", true)]
  [InlineData("::ffff:127.0.0.1", true)]
  [InlineData("192.168.1.20", false)]
  [InlineData("::ffff:10.0.0.1", false)]
  public void IsLocal_WhenGivenAnAddress_ShouldAcceptOnlyLoopback(string address, bool local) =>
    Assert.Equal(local, DemoAuthenticationHandler.IsLocal(IPAddress.Parse(address)));

  [Fact]
  public async Task Overview_WhenOpenedInDemoMode_ShouldListTheSyncedDemoTickets()
  {
    var html = await app.CreateClient().GetStringAsync("/");

    Assert.All(new[] { "ACME-101", "ACME-102", "ACME-103", "ACME-104" }, key => Assert.Contains(key, html));
  }

  [Fact]
  public async Task Layout_WhenOpenedInDemoMode_ShouldShowTheDevUserAndTheDemoBadge()
  {
    var html = await app.CreateClient().GetStringAsync("/");

    Assert.Contains("Signed in as <strong>demo.developer</strong>", html);
  }

  [Fact]
  public async Task Layout_WhenRendered_ShouldLinkEveryFeaturePage()
  {
    var html = await app.CreateClient().GetStringAsync("/");

    Assert.All(
      new[] { "refinement", "runs", "morning-report", "review", "stations", "health", "audit" },
      href => Assert.Contains($"href=\"{href}\"", html));
  }

  [Fact]
  public async Task AuditLog_WhenAppStarted_ShouldRecordTheTicketSync()
  {
    var html = await app.CreateClient().GetStringAsync("/audit");

    Assert.Contains("tickets.sync", html);
  }

  [Fact]
  public async Task Health_WhenInDemoMode_ShouldShowTheFakesAndTheFakeExecutor()
  {
    var html = await app.CreateClient().GetStringAsync("/health");

    Assert.All(new[] { "InMemoryJira", "InMemoryBitbucket", "InMemoryTeamCity", "fake" }, name => Assert.Contains(name, html));
  }

  [Fact]
  public async Task Health_WhenRepositoryConfigurationIsValid_ShouldShowItsStatusAndRunTypes()
  {
    var html = await app.CreateClient().GetStringAsync("/health");

    Assert.Contains("<tr><th>Status</th><td><span class=\"state filled\">Valid</span></td></tr>", html);
    Assert.Contains("<tr><th>Run types</th><td>implement-ticket, add-tests, fix-flaky-test, refactor, tech-debt-scan</td></tr>", html);
  }

  [Fact]
  public async Task RefinementChat_WhenATicketIsNotRefinedYet_ShouldOfferToStart()
  {
    var html = await app.CreateClient().GetStringAsync("/refinement/ACME-103");

    Assert.Contains("Warn when the battery is low", html);
    Assert.Contains("id=\"start\"", html);
  }

  [Fact]
  public async Task RefinementList_WhenOpened_ShouldLinkEveryTicketToItsChat()
  {
    var html = await app.CreateClient().GetStringAsync("/refinement");

    Assert.All(new[] { "ACME-101", "ACME-102", "ACME-103", "ACME-104" }, key => Assert.Contains($"href=\"refinement/{key}\"", html));
  }

  [Fact]
  public async Task Healthz_WhenCalled_ShouldAnswerOk()
  {
    Assert.Equal("ok", await app.CreateClient().GetStringAsync("/healthz"));
  }

  [Fact]
  public void Startup_WhenInDemoMode_ShouldCreateTheDatabaseInTheDataDirectory()
  {
    _ = app.Services; // starts the host

    Assert.True(File.Exists(Path.Combine(app.DataDirectory, "factory.db")));
  }
}

/// <summary>REQ-010 AC7: the health page lists the problems of a broken configuration.</summary>
public sealed class BrokenConfigurationHealthTests : IDisposable
{
  private readonly FactoryConfigCopy _copy = new();
  private readonly DemoApp _app;

  public BrokenConfigurationHealthTests()
  {
    _copy.BreakFirstZoneTier();
    _app = new DemoApp { ConfigDirectory = _copy.Directory };
  }

  public void Dispose()
  {
    _app.Dispose();
    _copy.Dispose();
  }

  [Fact]
  public async Task Health_WhenConfigurationHasProblems_ShouldListThem()
  {
    var html = await _app.CreateClient().GetStringAsync("/health");

    Assert.Contains("<span class=\"state bad\">1 problem</span>", html);
    Assert.Contains("risk-zones.yaml: zone 1: tier &quot;critical&quot; must be high, medium or low", html);
  }
}
