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
}
