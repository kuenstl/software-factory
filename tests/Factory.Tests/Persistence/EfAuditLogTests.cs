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
  public async Task PageAsync_WhenThereAreMoreEntriesThanOnePage_ShouldReturnTheLatestAndWhereTheNextPageStarts()
  {
    await RecordAsync(5);

    var page = await _audit.PageAsync(from: null, pageSize: 2);

    Assert.Equal(["run 5", "run 4"], page.Entries.Select(e => e.Target));
    Assert.Equal(2, page.Older);
  }

  [Fact]
  public async Task PageAsync_WhenGivenFrom_ShouldReturnEveryEntryFromThatOneOn()
  {
    await RecordAsync(5);

    var page = await _audit.PageAsync(from: 2, pageSize: 2);

    Assert.Equal(["run 5", "run 4", "run 3", "run 2"], page.Entries.Select(e => e.Target));
    Assert.Equal(1, page.Older);
  }

  [Fact]
  public async Task PageAsync_WhenTheOldestEntryIsShown_ShouldOfferNoOlderPage()
  {
    await RecordAsync(3);

    var page = await _audit.PageAsync(from: 1, pageSize: 2);

    Assert.Equal(3, page.Entries.Count);
    Assert.Null(page.Older);
  }

  [Fact]
  public async Task PageAsync_WhenTheLogIsEmpty_ShouldReturnNoEntriesAndNoOlderPage()
  {
    var page = await _audit.PageAsync(from: null, pageSize: 2);

    Assert.Empty(page.Entries);
    Assert.Null(page.Older);
  }

  [Fact]
  public async Task RecordAsync_WhenCalled_ShouldStampTheCurrentTime()
  {
    await _audit.RecordAsync("alice", "run.start", "run 1", "");

    Assert.Equal(FixedTimeProvider.DefaultNow, (await _audit.ListAsync(1)).Single().At);
  }

  // Entries "run 1" … "run <count>", ids 1 … count.
  private async Task RecordAsync(int count)
  {
    for (var i = 1; i <= count; i++)
    {
      await _audit.RecordAsync("alice", "run.start", $"run {i}", "");
    }
  }

  private sealed class Contexts(DbContextOptions<FactoryDbContext> options) : IDbContextFactory<FactoryDbContext>
  {
    public FactoryDbContext CreateDbContext() => new(options);
  }
}
