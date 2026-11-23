using Factory.Tests.Support;
using Factory.Web.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Factory.Tests.Web;

/// <summary>REQ-008 AC1, AC2: connectivity checks and token expiry.</summary>
public sealed class HealthServiceTests
{
  [Fact]
  public async Task CheckAsync_WhenInDemoMode_ShouldReachEveryFake()
  {
    using var app = new DemoApp();

    var checks = await app.Services.GetRequiredService<HealthService>().CheckAsync();

    Assert.Equal(["Jira", "Bitbucket", "TeamCity", "Source mirror", "Copilot"], checks.Select(c => c.System));
    Assert.All(checks, c => Assert.True(c.Ok, c.System + ": " + c.Detail));
  }

  [Theory]
  [InlineData(15, false)]
  [InlineData(14, true)]
  [InlineData(-1, true)]
  public void Warn_WhenTheTokenExpiresSoon_ShouldWarnFrom14DaysBefore(int daysLeft, bool warn) =>
    Assert.Equal(warn, new TokenExpiry("jira-token", "Jira", true, null, daysLeft).Warn);

  [Fact]
  public void Warn_WhenNoExpiryIsRecorded_ShouldNotWarn() => Assert.False(new TokenExpiry("jira-token", "Jira", true, null, null).Warn);

  [Fact]
  public async Task HealthPage_WhenOpened_ShouldShowTheConnectionsAndTheBudgets()
  {
    using var app = new DemoApp();
    using var client = app.CreateClient();

    var html = await client.GetStringAsync("/health");

    Assert.Contains("id=\"connectivity\"", html);
    Assert.Contains("Run budget", html);
  }

  private sealed class RecordedExpiry : Factory.Core.Secrets.ISecretProvider
  {
    public Task<string> GetSecretAsync(string name, CancellationToken ct = default) => Task.FromResult("value");

    public Task<DateOnly?> GetExpiryAsync(string name, CancellationToken ct = default) =>
      Task.FromResult<DateOnly?>(name == "jira-token" ? new DateOnly(2026, 11, 29) : null);
  }

  [Fact]
  public async Task TokensAsync_WhenAnExpiryIsRecorded_ShouldCountTheDaysLeftAndWarn()
  {
    using var app = new DemoApp { ExtraServices = s => s.AddSingleton<Factory.Core.Secrets.ISecretProvider>(new RecordedExpiry()) };

    var tokens = await app.Services.GetRequiredService<HealthService>().TokensAsync();

    var jira = Assert.Single(tokens, t => t.UsedFor == "Jira");
    Assert.Equal((10, true), (jira.DaysLeft!.Value, jira.Warn));
    Assert.Equal(["jira-token", "bitbucket-token", "teamcity-token", "copilot-token"], tokens.Select(t => t.Secret));
  }

  private sealed class Unreadable : Factory.Core.Secrets.ISecretProvider
  {
    public Task<string> GetSecretAsync(string name, CancellationToken ct = default) => throw new UnauthorizedAccessException("Access to secrets.json is denied.");
  }

  [Fact]
  public async Task TokensAsync_WhenTheSecretsCannotBeRead_ShouldShowTheProblemInsteadOfFailing()
  {
    using var app = new DemoApp { ExtraServices = s => s.AddSingleton<Factory.Core.Secrets.ISecretProvider>(new Unreadable()) };

    var tokens = await app.Services.GetRequiredService<HealthService>().TokensAsync();

    Assert.All(tokens, t => Assert.Contains("denied", t.Problem));
  }

  private static HealthService Production(IEnumerable<Factory.Core.Execution.IExecutor> executors)
  {
    var time = new FixedTimeProvider();
    return new HealthService(
      Factory.Connectors.Fakes.DemoData.CreateJira(time), Factory.Connectors.Fakes.DemoData.CreateBitbucket(time), new NeverCalledTeamCity(),
      new NoMirror(), new Unreadable(), executors,
      Microsoft.Extensions.Options.Options.Create(new Factory.Core.FactoryOptions { Mode = Factory.Core.FactoryMode.Production }),
      new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build(), time);
  }

  [Fact]
  public async Task CheckAsync_WhenTheTeamCityExecutorIsOff_ShouldNotCheckTeamCityOrListItsToken()
  {
    var health = Production([new Factory.Executors.Fake.FakeExecutor()]);

    var teamCity = Assert.Single(await health.CheckAsync(), c => c.System == "TeamCity");
    var tokens = await health.TokensAsync();

    Assert.Equal((true, "not used: the TeamCity executor is off"), (teamCity.Ok, teamCity.Detail));
    Assert.Equal(["jira-token", "bitbucket-token"], tokens.Select(t => t.Secret));
  }

  [Fact]
  public async Task CheckAsync_WhenTheMirrorIsNotClonedYet_ShouldSaySoWithoutCloning()
  {
    var mirror = Assert.Single(await Production([]).CheckAsync(), c => c.System == "Source mirror");

    Assert.Equal((false, "not cloned yet; the startup sync clones it from Bitbucket"), (mirror.Ok, mirror.Detail));
  }

  private sealed class NoMirror : Factory.Core.Ports.ISourceMirror
  {
    public Task<Factory.Core.Ports.SourceSnapshot> RefreshAsync(string branch, CancellationToken ct = default) => throw new InvalidOperationException("the health page must not refresh the mirror");

    public Task<Factory.Core.Ports.SourceSnapshot?> PeekAsync(CancellationToken ct = default) => Task.FromResult<Factory.Core.Ports.SourceSnapshot?>(null);
  }

  private sealed class NeverCalledTeamCity : Factory.Core.Ports.IBuildServer
  {
    public Task<Factory.Core.Ports.Build> TriggerBuildAsync(string buildTypeId, string branch, IReadOnlyDictionary<string, string> parameters, IReadOnlyDictionary<string, string>? passwords = null, CancellationToken ct = default) => throw new InvalidOperationException();

    public Task<Factory.Core.Ports.Build?> GetBuildAsync(long id, CancellationToken ct = default) => throw new InvalidOperationException("TeamCity must not be called");

    public Task<IReadOnlyList<Factory.Core.Ports.BuildArtifact>> ListArtifactsAsync(long buildId, CancellationToken ct = default) => throw new InvalidOperationException();

    public Task<byte[]> DownloadArtifactAsync(long buildId, string path, CancellationToken ct = default) => throw new InvalidOperationException();
  }
}
