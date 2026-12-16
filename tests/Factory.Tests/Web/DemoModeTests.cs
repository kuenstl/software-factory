using System.Net;
using System.Net.Http.Json;
using Factory.Tests.Acceptance.Steps;
using Factory.Tests.Support;
using Factory.Web.Api;
using Factory.Web.Hosting;
using Microsoft.AspNetCore.Http;

namespace Factory.Tests.Web;

/// <summary>REQ-001: the orchestrator in demo mode. One app per test class (xUnit class fixture).</summary>
public sealed class DemoModeTests(DemoApp app) : IClassFixture<DemoApp>
{
  [Theory]
  [InlineData("/api/overview")]
  [InlineData("/api/refinements")]
  [InlineData("/api/runs/planner")]
  [InlineData("/api/runs")]
  [InlineData("/api/metrics")]
  [InlineData("/api/review")]
  [InlineData("/api/health")]
  [InlineData("/api/audit")]
  [InlineData("/api/stations")]
  public async Task Page_WhenItsDataIsReadInDemoMode_ShouldAnswer(string path)
  {
    var response = await app.CreateClient().GetAsync(path);

    Assert.Equal(HttpStatusCode.OK, response.StatusCode);
  }

  [Theory]
  [InlineData("localhost", HttpStatusCode.OK)]
  [InlineData("127.0.0.1:5114", HttpStatusCode.OK)]
  [InlineData("[::1]:5114", HttpStatusCode.OK)]
  [InlineData("attacker.example", HttpStatusCode.BadRequest)]
  public async Task Api_WhenTheHostIsNotThisMachine_ShouldRefuse(string host, HttpStatusCode expected)
  {
    // DNS rebinding: a page of another site whose name points at 127.0.0.1 still sends its own name as Host.
    var request = new HttpRequestMessage(HttpMethod.Get, "/api/overview");
    request.Headers.Host = host;

    var response = await app.CreateClient().SendAsync(request);

    Assert.Equal(expected, response.StatusCode);
  }

  [Fact]
  public void Startup_WhenOnLinuxOrMacOs_ShouldLetOnlyTheFactorysAccountOpenTheDataDirectory()
  {
    if (OperatingSystem.IsWindows())
    {
      return; // The installer's ACL or %LOCALAPPDATA% restricts it there (QUAL-010).
    }

    _ = app.Services;

    Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(app.DataDirectory));
  }

  [Fact]
  public async Task Api_WhenRequestedFromAnotherMachine_ShouldNotSignTheDemoUserIn()
  {
    // ADR-0018: demo mode can run real agents, so it serves only this machine.
    var context = await app.Server.SendAsync(c =>
    {
      c.Request.Method = "GET";
      c.Request.Path = "/api/overview";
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
  public async Task Overview_WhenReadInDemoMode_ShouldListTheSyncedDemoTickets()
  {
    var overview = await GetAsync<OverviewDto>("/api/overview");

    Assert.All(new[] { "ACME-101", "ACME-102", "ACME-103", "ACME-104" }, key => Assert.Contains(overview.Tickets, t => t.Key == key));
  }

  // REQ-001 AC2: settings real mode saved stay shared (AC7), but the demo keeps its own systems.
  [Fact]
  public async Task Overview_WhenRealModesSettingsNameAnotherTracker_ShouldStillListTheDemoTickets()
  {
    using var demo = new DemoApp
    {
      Settings =
      {
        ["Factory:IssueTracker"] = "GitHubIssues",
        ["Factory:JiraProjectKey"] = "SHOP",
        ["Factory:Repository:Owner"] = "SHOP",
        ["Factory:Repository:Name"] = "webshop",
        ["Factory:SourceControl"] = "GitHub",
        ["Factory:BuildServer"] = "GitHubActions",
      },
    };

    var overview = (await demo.CreateClient().GetFromJsonAsync<OverviewDto>("/api/overview", WebApiSteps.Json))!;
    var me = (await demo.CreateClient().GetFromJsonAsync<MeDto>("/api/me", WebApiSteps.Json))!;

    Assert.Contains(overview.Tickets, t => t.Key == "ACME-101");
    Assert.Equal("Jira", me.IssueTracker);
  }

  [Fact]
  public async Task Me_WhenReadInDemoMode_ShouldNameTheDevUser()
  {
    var me = await GetAsync<MeDto>("/api/me");

    Assert.Equal(("demo.developer", "Demo"), (me.User, me.Mode));
  }

  [Fact]
  public async Task Health_WhenInDemoMode_ShouldShowTheFakesAndTheFakeExecutor()
  {
    var health = await GetAsync<HealthDto>("/api/health");

    Assert.All(new[] { (health.Jira, "InMemoryJira"), (health.SourceControl, "InMemoryBitbucket"), (health.BuildServer, "InMemoryTeamCity") }, c => Assert.StartsWith(c.Item2, c.Item1));
    Assert.Contains("fake", health.Executors);
  }

  [Fact]
  public async Task Health_WhenRepositoryConfigurationIsValid_ShouldShowItsStatusAndRunTypes()
  {
    var health = await GetAsync<HealthDto>("/api/health");

    Assert.True(health.ConfigValid);
    Assert.Empty(health.ConfigProblems);
    Assert.Equal(["implement-ticket", "add-tests", "fix-flaky-test", "refactor", "tech-debt-scan", "fix-bug", "triage", "factory-retrospective", "fix-review"], health.RunTypes);
  }

  [Fact]
  public async Task RefinementView_WhenATicketIsNotRefinedYet_ShouldHaveTheTicketAndNoRefinement()
  {
    var view = await GetAsync<RefinementViewDto>("/api/refinements/ACME-103");

    Assert.Equal("Warn when the battery is low", view.Ticket.Summary);
    Assert.Null(view.Refinement);
  }

  [Fact]
  public async Task Healthz_WhenCalled_ShouldAnswerOk()
  {
    Assert.Equal("ok", await app.CreateClient().GetStringAsync("/healthz"));
  }

  [Fact]
  public void Startup_WhenInDemoMode_ShouldCreateTheDatabaseInTheDemoFolderOfTheDataDirectory()
  {
    _ = app.Services; // starts the host

    // REQ-001 AC7: apart from real mode's factory.db.
    Assert.True(File.Exists(Path.Combine(app.DataDirectory, "demo", "factory.db")));
    Assert.False(File.Exists(Path.Combine(app.DataDirectory, "factory.db")));
  }

  private async Task<T> GetAsync<T>(string path) => (await app.CreateClient().GetFromJsonAsync<T>(path, WebApiSteps.Json))!;
}

/// <summary>REQ-010 AC7: the health page's data lists the problems of a broken configuration.</summary>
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
    var health = (await _app.CreateClient().GetFromJsonAsync<HealthDto>("/api/health", WebApiSteps.Json))!;

    Assert.False(health.ConfigValid);
    Assert.Equal("risk-zones.yaml: zone 1: tier \"critical\" must be high, medium or low", Assert.Single(health.ConfigProblems));
  }
}
