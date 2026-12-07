using Factory.Core.Domain;
using Factory.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Factory.Web.Hosting;

/// <summary>A synced ticket with the state of its latest refinement, or <c>null</c> when it has none.</summary>
public sealed record TicketWithRefinement(Ticket Ticket, RefinementState? State);

/// <summary>Reads tickets for the overview, the refinement list and the run planner (REQ-001, REQ-002, REQ-003).</summary>
public sealed class TicketQueries(IDbContextFactory<FactoryDbContext> contexts)
{
  /// <summary>Every synced ticket in Jira order, with the state of its latest refinement.</summary>
  public async Task<IReadOnlyList<TicketWithRefinement>> ListAsync(CancellationToken ct = default)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    var tickets = await db.Tickets.AsNoTracking().OrderBy(t => t.Id).ToListAsync(ct);
    var latest = (await db.Refinements.AsNoTracking().ToListAsync(ct))
      .GroupBy(r => r.TicketKey)
      .ToDictionary(g => g.Key, g => g.MaxBy(r => r.Id)!.State);
    return tickets.Select(t => new TicketWithRefinement(t, latest.TryGetValue(t.Key, out var s) ? s : null)).ToList();
  }

  /// <summary>One ticket, or <c>null</c> when it is not synced from Jira.</summary>
  public async Task<Ticket?> FindAsync(string key, CancellationToken ct = default)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    return await db.Tickets.AsNoTracking().FirstOrDefaultAsync(t => t.Key == key, ct);
  }

  /// <summary>Tickets that have an approved refinement, the ones a run can be planned for.</summary>
  public async Task<IReadOnlyList<Ticket>> ApprovedAsync(CancellationToken ct = default)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    var approvedKeys = await db.Refinements.AsNoTracking().Where(r => r.State == RefinementState.Approved).Select(r => r.TicketKey).Distinct().ToListAsync(ct);
    return await db.Tickets.AsNoTracking().Where(t => approvedKeys.Contains(t.Key)).OrderBy(t => t.Id).ToListAsync(ct);
  }
}
