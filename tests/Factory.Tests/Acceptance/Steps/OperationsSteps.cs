using Factory.Core.Audit;
using Factory.Core.Secrets;
using Factory.Tests.Support;
using Factory.Web.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>Step bindings of Operations.feature (REQ-008, REQ-009).</summary>
[Binding]
public sealed class OperationsSteps(DemoContext demo)
{
  private string _html = "";
  private IReadOnlyList<TokenExpiry> _tokens = [];

  /// <summary>Every secret is stored; one has a recorded expiry relative to the test clock.</summary>
  private sealed class ExpiringSecret(string name, DateOnly expires) : ISecretProvider
  {
    public Task<string> GetSecretAsync(string secret, CancellationToken ct = default) => Task.FromResult("value");

    public Task<DateOnly?> GetExpiryAsync(string secret, CancellationToken ct = default) => Task.FromResult<DateOnly?>(secret == name ? expires : null);
  }

  [Given(@"^the factory runs with ([\w-]+) expiring in (\d+) days$")]
  public void GivenATokenExpiring(string secret, int days)
  {
    var today = DateOnly.FromDateTime(FixedTimeProvider.DefaultNow.UtcDateTime);
    demo.App = new DemoApp { ExtraServices = s => s.AddSingleton<ISecretProvider>(new ExpiringSecret(secret, today.AddDays(days))) };
  }

  [When("I open the health page")]
  public async Task WhenIOpenTheHealthPage()
  {
    using var client = demo.RequireApp().CreateClient();
    _html = System.Net.WebUtility.HtmlDecode(await client.GetStringAsync("/health"));
  }

  [Then(@"^the connections (.+) are OK$")]
  public async Task ThenTheConnectionsAreOk(string systems)
  {
    var checks = await demo.RequireApp().Services.GetRequiredService<HealthService>().CheckAsync();
    var names = systems.Replace(" and ", ", ").Split(", ");
    Assert.Equal(names, checks.Select(c => c.System));
    Assert.All(checks, c => Assert.True(c.Ok, c.System + ": " + c.Detail));
    Assert.All(names, n => Assert.Contains($"<th>{n}</th>", _html));
  }

  [Then("the page shows the configuration commit and the run budget")]
  public void ThenThePageShowsTheConfiguration()
  {
    Assert.Contains("<th>Commit</th>", _html);
    Assert.Contains("<th>Run budget</th>", _html);
  }

  [When("I look at the tokens")]
  public async Task WhenILookAtTheTokens() => _tokens = await demo.RequireApp().Services.GetRequiredService<HealthService>().TokensAsync();

  [Then(@"^([\w-]+) is flagged ""Expires in (\d+) days""$")]
  public void ThenTheTokenIsFlagged(string secret, int days)
  {
    var token = Assert.Single(_tokens, t => t.Secret == secret);
    Assert.True(token.Warn);
    Assert.Equal(days, token.DaysLeft);
    Assert.All(_tokens.Where(t => t.Secret != secret), t => Assert.False(t.Warn));
  }

  [Then("the newest entry comes first")]
  public async Task ThenTheNewestComesFirst()
  {
    var entries = await demo.RequireApp().Services.GetRequiredService<IAuditLog>().ListAsync(500);
    Assert.Equal(entries.OrderByDescending(e => e.At).ThenByDescending(e => e.Id).Select(e => e.Id), entries.Select(e => e.Id));
    using var client = demo.RequireApp().CreateClient();
    var page = await client.GetStringAsync("/audit");
    Assert.True(page.IndexOf(entries[0].Action, StringComparison.Ordinal) < page.IndexOf("tickets.sync", StringComparison.Ordinal));
  }
}
