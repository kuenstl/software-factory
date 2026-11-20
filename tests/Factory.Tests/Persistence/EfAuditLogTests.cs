using Factory.Persistence;
using Factory.Tests.Support;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Factory.Tests.Persistence;

public sealed class EfAuditLogTests : IAsyncLifetime
{
  private readonly SqliteConnection _connection = new("Data Source=:memory:");
  private readonly FixedTimeProvider _time = new();
  private EfAuditLog _audit = null!;

  public async Task InitializeAsync()
  {
    await _connection.OpenAsync();
    var factory = new Contexts(new DbContextOptionsBuilder<FactoryDbContext>().UseSqlite(_connection).Options);
    await using (var db = factory.CreateDbContext())
    {
      await db.Database.MigrateAsync();
    }

    _audit = new EfAuditLog(factory, _time);
  }

  public async Task DisposeAsync() => await _connection.DisposeAsync();

  [Fact]
  public async Task ListAsync_WhenSeveralEntriesExist_ShouldReturnNewestFirst()
  {
    await _audit.RecordAsync("alice", "run.start", "run 1", "");
    _time.Advance(TimeSpan.FromMinutes(1));
    await _audit.RecordAsync("bob", "jira.comment", "ACME-101", "");

    var entries = await _audit.ListAsync(10);

    Assert.Equal(["jira.comment", "run.start"], entries.Select(e => e.Action));
  }

  [Fact]
  public async Task RecordAsync_WhenCalled_ShouldStampTheCurrentTime()
  {
    await _audit.RecordAsync("alice", "run.start", "run 1", "");

    Assert.Equal(FixedTimeProvider.DefaultNow, (await _audit.ListAsync(1)).Single().At);
  }

  private sealed class Contexts(DbContextOptions<FactoryDbContext> options) : IDbContextFactory<FactoryDbContext>
  {
    public FactoryDbContext CreateDbContext() => new(options);
  }
}
