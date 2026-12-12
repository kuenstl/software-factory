using Factory.Connectors.Fakes;
using Factory.Core.Domain;
using Factory.Persistence;
using Factory.Tests.Support;
using Factory.Web.Hosting;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Factory.Tests.Web;

/// <summary>REQ-001 AC8, ADR-0071: real mode moves the demo's database from before ADR-0064 aside.</summary>
public sealed class LegacyDemoDatabaseTests : IDisposable
{
  private readonly TempDirectory _data = new();

  private string Database => Path.Combine(_data.Path, "factory.db");

  public void Dispose() => _data.Dispose();

  private async Task CreateAsync(IEnumerable<(string Key, string Summary)> tickets)
  {
    var options = new DbContextOptionsBuilder<FactoryDbContext>().UseSqlite($"Data Source={Database};Pooling=False").Options;
    await using var db = new FactoryDbContext(options);
    await db.Database.MigrateAsync();
    db.Tickets.AddRange(tickets.Select(t => new Ticket { Key = t.Key, Summary = t.Summary }));
    await db.SaveChangesAsync();
  }

  private static IEnumerable<(string, string)> DemoTickets => DemoData.Issues.Select(i => (i.Key, i.Summary));

  [Fact]
  public async Task MoveAside_WhenTheFileHoldsTheDemosTickets_ShouldMoveItAndItsBundlesIntoTheDemoFolder()
  {
    await CreateAsync(DemoTickets);
    Directory.CreateDirectory(Path.Combine(_data.Path, "bundles", "run-1"));

    var moved = LegacyDemoDatabase.MoveAside(_data.Path);

    Assert.Equal(Path.Combine(_data.Path, "demo", "factory.db"), moved);
    Assert.False(File.Exists(Database));
    Assert.True(File.Exists(moved));
    Assert.True(Directory.Exists(Path.Combine(_data.Path, "demo", "bundles", "run-1")));
    Assert.False(Directory.Exists(Path.Combine(_data.Path, "bundles")));
  }

  [Fact]
  public async Task MoveAside_WhenTheDemoHasItsOwnDatabaseAlready_ShouldKeepBoth()
  {
    await CreateAsync(DemoTickets);
    Directory.CreateDirectory(Path.Combine(_data.Path, "demo"));
    await File.WriteAllTextAsync(Path.Combine(_data.Path, "demo", "factory.db"), "the newer demo");

    var moved = LegacyDemoDatabase.MoveAside(_data.Path);

    Assert.NotNull(moved);
    Assert.StartsWith(Path.Combine(_data.Path, "demo", "factory.before-"), moved);
    Assert.Equal("the newer demo", await File.ReadAllTextAsync(Path.Combine(_data.Path, "demo", "factory.db")));
  }

  [Fact]
  public async Task MoveAside_WhenTheFileHoldsOnlyRealTickets_ShouldLeaveIt()
  {
    // A real project that is also called ACME, but whose tickets are not the demo's.
    await CreateAsync([("ACME-101", "Checkout shows the wrong VAT"), ("ACME-102", "Login times out")]);

    Assert.Null(LegacyDemoDatabase.MoveAside(_data.Path));
    Assert.True(File.Exists(Database));
  }

  [Fact]
  public void MoveAside_WhenThereIsNoDatabase_ShouldDoNothing()
  {
    Assert.Null(LegacyDemoDatabase.MoveAside(_data.Path));
    Assert.False(Directory.Exists(Path.Combine(_data.Path, "demo")));
  }

  [Fact]
  public void HoldsTheDemo_WhenTheFileHasNoTables_ShouldBeFalse()
  {
    using (var connection = new SqliteConnection($"Data Source={Database};Pooling=False"))
    {
      connection.Open();
    }

    Assert.False(LegacyDemoDatabase.HoldsTheDemo(Database));
  }
}
