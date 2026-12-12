using Factory.Connectors.Fakes;
using Factory.Core.Ports;
using Factory.Persistence;
using Factory.Tests.Support;
using Factory.Web.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Factory.Tests.Web;

/// <summary>REQ-jby9 AC1: sub-tasks are left out of the tickets by the tracker's flag, whatever their type is called.</summary>
public sealed class TicketSyncTests
{
  private static readonly Issue Translated = new("ACME-150", "Unteraufgabe", "Konstante anlegen", "", "Offen", "ACME-101", [], []) { IsSubTask = true };

  private static readonly Issue SubTaskLookalike = new("ACME-151", "Sub-task", "A story whose type is called Sub-task", "", "To Do", null, [], []);

  [Fact]
  public async Task SyncAsync_WhenJiraFlagsAnIssueAsASubTask_ShouldLeaveItOutWhateverItsTypeIsCalled()
  {
    using var app = new DemoApp { ExtraServices = s => s.AddSingleton<IIssueTracker>(sp => new InMemoryJira(sp.GetRequiredService<TimeProvider>(), [.. DemoData.Issues, Translated, SubTaskLookalike])) };

    await app.Services.GetRequiredService<TicketSync>().SyncAsync("test");

    await using var db = await app.Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync();
    var keys = await db.Tickets.Select(t => t.Key).ToListAsync();
    Assert.DoesNotContain("ACME-150", keys);
    Assert.Contains("ACME-151", keys);
  }
}
