using System.Net;
using Factory.Core;
using Factory.Core.Health;
using Factory.Core.Ports;
using Factory.Core.Secrets;
using Factory.Tests.Support;
using Factory.Web.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Factory.Tests.Web;

/// <summary>REQ-008 AC1: the health page's connectivity checks.</summary>
public class ConnectionChecksTests
{
  private static ConnectionChecks Checks(TimeSpan timeout, params ConnectionCheck[] checks) =>
    new(checks, Options.Create(new FactoryOptions { ConnectionCheckTimeout = timeout }), TimeProvider.System);

  private static ConnectionCheck Answering(string system, string detail) => new(system, _ => Task.FromResult(detail));

  private static ConnectionCheck Throwing(string system, Exception e) => new(system, _ => Task.FromException<string>(e));

  [Fact]
  public async Task RunAsync_WhenOneSystemFails_ShouldStillReportTheOthersInOrder()
  {
    var results = await Checks(TimeSpan.FromSeconds(5),
      Answering("Jira", "signed in as Factory Bot"),
      Throwing("Bitbucket", new ConnectorException("Bitbucket", HttpStatusCode.Unauthorized, "GET /rest/api/latest/projects/ACME/repos/thermostat failed with 401")),
      Throwing("TeamCity", new SecretNotFoundException("teamcity-token"))).RunAsync();

    Assert.Equal(
      [
        ("Jira", true, "signed in as Factory Bot"),
        ("Bitbucket", false, "Bitbucket: GET /rest/api/latest/projects/ACME/repos/thermostat failed with 401"),
        ("TeamCity", false, "Secret 'teamcity-token' is not configured"),
      ],
      results.Select(r => (r.System, r.Reachable, r.Detail)));
  }

  [Fact]
  public async Task RunAsync_WhenASystemDoesNotAnswer_ShouldFailItAfterTheTimeout()
  {
    var silent = new ConnectionCheck("Jira", async ct =>
    {
      await Task.Delay(Timeout.Infinite, ct);
      return "never";
    });

    var result = Assert.Single(await Checks(TimeSpan.FromMilliseconds(50), silent).RunAsync());

    Assert.Equal((false, "Jira did not answer within 0.05 s"), (result.Reachable, result.Detail));
  }

  [Fact]
  public async Task RunAsync_WhenACheckHasABug_ShouldNotHideIt()
  {
    await Assert.ThrowsAsync<NullReferenceException>(() => Checks(TimeSpan.FromSeconds(5), Throwing("Jira", new NullReferenceException())).RunAsync());
  }

  [Fact]
  public void AgentCheck_WhenTheToolIsMissingOrSignedOut_ShouldFailNamingIt()
  {
    var missing = Assert.Throws<ConnectorException>(() => FactoryServiceCollectionExtensions.AgentCheck(new AgentTool("claude", "Claude CLI", false, "", "", null)));
    var signedOut = Assert.Throws<ConnectorException>(() => FactoryServiceCollectionExtensions.AgentCheck(new AgentTool("claude", "Claude CLI", true, "/usr/bin/claude", "2.1.0", false)));

    Assert.Equal("Claude CLI: not found on this machine; install it or set its path", missing.Message);
    Assert.Equal("Claude CLI: not signed in at /usr/bin/claude", signedOut.Message);
  }

  [Fact]
  public void AgentCheck_WhenTheToolIsThere_ShouldNameItsVersionAndPath()
  {
    Assert.Equal("Copilot CLI 1.0.34 at /usr/bin/copilot", FactoryServiceCollectionExtensions.AgentCheck(new AgentTool("copilot-sdk", "Copilot CLI", true, "/usr/bin/copilot", "1.0.34", null)));
    Assert.Equal("Claude CLI 2.1.0 at /usr/bin/claude, signed in", FactoryServiceCollectionExtensions.AgentCheck(new AgentTool("claude", "Claude CLI", true, "/usr/bin/claude", "2.1.0", true)));
  }

  [Theory]
  [InlineData("TeamCity", false, new string[] { "Jira", "Bitbucket" })]
  [InlineData("TeamCity", true, new[] { "Jira", "Bitbucket", "TeamCity" })]
  [InlineData("GitHubActions", false, new string[] { "Jira", "Bitbucket" })]
  [InlineData("GitHubActions", true, new[] { "Jira", "Bitbucket", "GitHub Actions" })]
  public void AddFactoryConnectors_WhenTheBuildAgentIsOnOrOff_ShouldCheckTheBuildServerOnlyWhenOn(string buildServer, bool buildAgent, string[] systems)
  {
    var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
      ["Factory:BuildServer"] = buildServer,
      ["Factory:Repository:Owner"] = "acme",
      ["Factory:Repository:Name"] = "thermostat",
      ["Factory:Jira:BaseUrl"] = "https://jira.example.test",
      ["Factory:Bitbucket:BaseUrl"] = "https://bitbucket.example.test",
      ["Factory:TeamCity:BaseUrl"] = "https://teamcity.example.test",
      ["Factory:Executors:BuildAgent:Enabled"] = buildAgent ? "true" : "false",
      ["Factory:Executors:BuildAgent:OrchestratorUrl"] = "https://factory.example.test",
    }).Build();

    using var services = new ServiceCollection().AddFactoryConnectors(configuration).BuildServiceProvider();

    Assert.Equal(systems, services.GetServices<ConnectionCheck>().Select(c => c.System));
  }

  [Fact]
  public async Task DemoMode_WhenChecked_ShouldReachEveryFake()
  {
    using var app = new DemoApp();

    var results = await app.Services.GetRequiredService<ConnectionChecks>().RunAsync();

    Assert.Equal(["Jira", "Bitbucket", "TeamCity", "Agent"], results.Select(r => r.System));
    Assert.All(results, r => Assert.True(r.Reachable, r.Detail));
  }
}
