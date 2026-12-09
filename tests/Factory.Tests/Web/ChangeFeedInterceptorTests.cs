using Factory.Core.Domain;
using Factory.Persistence;
using Factory.Web.Hosting;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Factory.Tests.Web;

public sealed class ChangeFeedInterceptorTests : IAsyncLifetime
{
  private readonly SqliteConnection _connection = new("Data Source=:memory:");
  private readonly ChangeFeed _feed = new();
  private DbContextOptions<FactoryDbContext> _options = null!;

  public async Task InitializeAsync()
  {
    await _connection.OpenAsync();
    _options = new DbContextOptionsBuilder<FactoryDbContext>()
      .UseSqlite(_connection)
      .AddInterceptors(new ChangeFeedInterceptor(_feed))
      .Options;
    await using var db = new FactoryDbContext(_options);
    await db.Database.MigrateAsync();
  }

  public async Task DisposeAsync() => await _connection.DisposeAsync();

  [Fact]
  public void AreaOf_WhenTheModelIsBuilt_ShouldNameAKnownAreaForEveryStoredEntity()
  {
    using var db = new FactoryDbContext(_options);
    var stored = db.Model.GetEntityTypes().Where(t => !t.IsOwned()).Select(t => t.ClrType);

    Assert.All(stored, type => Assert.Contains(ChangeFeedInterceptor.AreaOf.GetValueOrDefault(type), ChangeFeed.Areas));
  }

  [Fact]
  public async Task SaveChangesAsync_WhenATicketIsAdded_ShouldAnnounceTickets()
  {
    using var subscription = _feed.Subscribe();
    await using var db = new FactoryDbContext(_options);
    db.Tickets.Add(new Ticket { Key = "ACME-1" });

    await db.SaveChangesAsync();

    Assert.Equal(["tickets"], await ChangeFeedTests.ReadAsync(subscription, 1));
  }

  [Fact]
  public async Task SaveChanges_WhenSavedSynchronously_ShouldAnnounceToo()
  {
    using var subscription = _feed.Subscribe();
    using var db = new FactoryDbContext(_options);
    db.AuditEntries.Add(new AuditEntry { Actor = "alice", Action = "run.plan" });

    db.SaveChanges();

    Assert.Equal(["audit"], await ChangeFeedTests.ReadAsync(subscription, 1));
  }

  [Fact]
  public async Task SaveChangesAsync_WhenOnlyAnOwnedEntityChanges_ShouldAnnounceItsOwner()
  {
    await using var db = new FactoryDbContext(_options);
    var refinement = new Refinement { TicketKey = "ACME-1" };
    db.Refinements.Add(refinement);
    await db.SaveChangesAsync();
    using var subscription = _feed.Subscribe();

    refinement.Messages.Add(new ChatMessage { From = ChatAuthor.Agent, Text = "Which rule comes first?" });
    await db.SaveChangesAsync();

    Assert.Equal(["refinements"], await ChangeFeedTests.ReadAsync(subscription, 1));
  }

  [Fact]
  public async Task SaveChangesAsync_WhenTheSaveFails_ShouldAnnounceNothing()
  {
    await using (var db = new FactoryDbContext(_options))
    {
      db.Tickets.Add(new Ticket { Key = "ACME-1" });
      await db.SaveChangesAsync();
    }

    using var subscription = _feed.Subscribe();
    await using (var db = new FactoryDbContext(_options))
    {
      db.Tickets.Add(new Ticket { Key = "ACME-1" });
      await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    await using (var db = new FactoryDbContext(_options))
    {
      db.AuditEntries.Add(new AuditEntry { Actor = "alice", Action = "run.plan" });
      await db.SaveChangesAsync();
    }

    // The first area read is the audit entry's: the failed ticket save announced nothing.
    Assert.Equal(["audit"], await ChangeFeedTests.ReadAsync(subscription, 1));
  }

  [Fact]
  public async Task SaveChangesAsync_WhenNothingChanged_ShouldAnnounceNothing()
  {
    using var subscription = _feed.Subscribe();
    await using var db = new FactoryDbContext(_options);
    await db.SaveChangesAsync();
    db.AuditEntries.Add(new AuditEntry { Actor = "alice", Action = "run.plan" });

    await db.SaveChangesAsync();

    Assert.Equal(["audit"], await ChangeFeedTests.ReadAsync(subscription, 1));
  }
}
