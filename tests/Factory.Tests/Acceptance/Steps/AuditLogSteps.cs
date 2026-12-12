using System.Net.Http.Json;
using Factory.Web.Api;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>Step bindings of AuditLog.feature (REQ-009).</summary>
[Binding]
public sealed class AuditLogSteps(DemoContext demo)
{
  [Then(@"^the audit log lists (.+)$")]
  public async Task ThenTheAuditLogLists(string actions)
  {
    var expected = actions.Split(" before ").Select(a => a.Trim('"')).ToList();
    var listed = (await EntriesAsync()).Select(e => e.Action).ToList();
    var positions = expected.Select(a => listed.IndexOf(a)).ToList();
    Assert.DoesNotContain(-1, positions);
    Assert.Equal(positions.Order(), positions);
  }

  [Then("every audit entry names who, what, on what and when")]
  public async Task ThenEveryEntryIsComplete()
  {
    var entries = await EntriesAsync();
    Assert.All(entries, e => Assert.False(string.IsNullOrWhiteSpace(e.Actor) || string.IsNullOrWhiteSpace(e.Action) || string.IsNullOrWhiteSpace(e.Target)));
    Assert.Equal(entries.Select(e => e.At).OrderDescending(), entries.Select(e => e.At));
  }

  private async Task<List<AuditEntryDto>> EntriesAsync() =>
    (await demo.RequireApp().CreateClient().GetFromJsonAsync<List<AuditEntryDto>>("/api/audit", WebApiSteps.Json))!;
}
