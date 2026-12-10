using System.Runtime.CompilerServices;
using Factory.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Factory.Web.Hosting;

/// <summary>
/// Announces on the <see cref="ChangeFeed"/> the areas of every save to the factory database
/// (REQ-030 AC2), whichever service or background job saved it. The areas are read before the
/// save, while the change tracker still knows what changed, and announced once it succeeded.
/// </summary>
public sealed class ChangeFeedInterceptor(ChangeFeed feed) : SaveChangesInterceptor
{
  /// <summary>The area of every entity the database stores; a test checks that none is missing.</summary>
  public static readonly IReadOnlyDictionary<Type, string> AreaOf = new Dictionary<Type, string>
  {
    [typeof(Ticket)] = "tickets",
    [typeof(Refinement)] = "refinements",
    [typeof(ImplementationPlan)] = "plans",
    [typeof(Run)] = "runs",
    [typeof(RunResult)] = "runs",
    [typeof(PullRequestReview)] = "reviews",
    [typeof(ReviewFinding)] = "reviews",
    [typeof(AuditEntry)] = "audit",
  };

  // The areas of a save in progress, per context; a context saves one change set at a time.
  private readonly ConditionalWeakTable<DbContext, List<string>> _saving = [];

  public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
  {
    Remember(eventData.Context);
    return result;
  }

  public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
  {
    Remember(eventData.Context);
    return ValueTask.FromResult(result);
  }

  public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
  {
    Announce(eventData.Context);
    return result;
  }

  public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
  {
    Announce(eventData.Context);
    return ValueTask.FromResult(result);
  }

  public override void SaveChangesFailed(DbContextErrorEventData eventData) => Forget(eventData.Context);

  public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
  {
    Forget(eventData.Context);
    return Task.CompletedTask;
  }

  public override void SaveChangesCanceled(DbContextEventData eventData) => Forget(eventData.Context);

  public override Task SaveChangesCanceledAsync(DbContextEventData eventData, CancellationToken cancellationToken = default)
  {
    Forget(eventData.Context);
    return Task.CompletedTask;
  }

  /// <summary>The areas of the entities a save adds, changes or deletes; an owned entity counts for its owner.</summary>
  public static List<string> AreasOf(DbContext context) =>
    context.ChangeTracker.Entries()
      .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
      .Select(e => AreaOf.GetValueOrDefault(Root(e.Metadata).ClrType))
      .OfType<string>()
      .Distinct()
      .ToList();

  private static IReadOnlyEntityType Root(IReadOnlyEntityType type)
  {
    while (type.FindOwnership() is { } ownership)
    {
      type = ownership.PrincipalEntityType;
    }

    return type;
  }

  private void Remember(DbContext? context)
  {
    if (context is not null)
    {
      _saving.AddOrUpdate(context, AreasOf(context));
    }
  }

  private void Announce(DbContext? context)
  {
    if (context is not null && _saving.TryGetValue(context, out var areas))
    {
      _saving.Remove(context);
      feed.Publish(areas);
    }
  }

  private void Forget(DbContext? context)
  {
    if (context is not null)
    {
      _saving.Remove(context);
    }
  }
}
