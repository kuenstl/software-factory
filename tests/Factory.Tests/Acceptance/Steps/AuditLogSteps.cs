using System.Net.Http.Json;
using Factory.Core.Audit;
using Factory.Web.Api;
using Microsoft.Extensions.DependencyInjection;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>Step bindings of AuditLog.feature (REQ-009).</summary>
[Binding]
public sealed class AuditLogSteps(DemoContext demo)
{
  private long? _from;

  [Given("the audit log holds {int} more entries")]
  public async Task GivenTheAuditLogHoldsMoreEntries(int count)
  {
    var audit = demo.RequireApp().Services.GetRequiredService<IAuditLog>();
    for (var i = 0; i < count; i++)
    {
      await audit.RecordAsync("demo.developer", "run.start", $"run {i + 1}", "");
    }
  }

  [Then(@"^the audit log page lists (\d+) entries, newest first, and offers older ones$")]
  public async Task ThenTheAuditLogPageListsAndOffersOlder(int count)
  {
    var page = await PageAsync();
    Assert.Equal(count, page.Entries.Count);
    Assert.Equal(page.Entries.Select(e => e.Id).OrderDescending(), page.Entries.Select(e => e.Id));
    Assert.NotNull(page.Older);
  }

  [When("I load older audit entries")]
  public async Task WhenILoadOlderAuditEntries() => _from = (await PageAsync()).Older;

  [Then("the audit log page lists every entry, newest first, and offers no older ones")]
  public async Task ThenTheAuditLogPageListsEveryEntry()
  {
    var page = await PageAsync();
    var all = await demo.RequireApp().Services.GetRequiredService<IAuditLog>().ListAsync(int.MaxValue);
    Assert.Equal(all.Select(e => e.Id), page.Entries.Select(e => e.Id));
    Assert.Null(page.Older);
  }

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

  private async Task<IReadOnlyList<AuditEntryDto>> EntriesAsync() => (await PageAsync()).Entries;

  private async Task<AuditLogDto> PageAsync() =>
    (await demo.RequireApp().CreateClient().GetFromJsonAsync<AuditLogDto>(_from is { } from ? $"/api/audit?from={from}" : "/api/audit", WebApiSteps.Json))!;
}
