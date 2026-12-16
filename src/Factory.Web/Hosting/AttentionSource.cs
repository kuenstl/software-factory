using Factory.Core.Domain;
using Factory.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Factory.Web.Hosting;

/// <summary>Loads the records <see cref="Attention"/> decides on (REQ-016).</summary>
public sealed class AttentionSource(IDbContextFactory<FactoryDbContext> contexts, FactoryConfigSource config, TokenExpirySource tokens)
{
  public async Task<IReadOnlyList<AttentionItem>> LoadAsync(CancellationToken ct = default)
  {
    await using var db = await contexts.CreateDbContextAsync(ct);
    var tickets = await db.Tickets.AsNoTracking().ToListAsync(ct);
    var refinements = await db.Refinements.AsNoTracking().ToListAsync(ct);
    var plans = await db.Plans.AsNoTracking().ToListAsync(ct);
    var runs = await db.Runs.AsNoTracking().Include(r => r.Result).ToListAsync(ct);
    var findings = await db.ReviewFindings.AsNoTracking().Where(f => f.Status == FindingStatus.Open).ToListAsync(ct);
    var problems = (await config.LoadAsync(ct)).Problems.Count;
    return Attention.Collect(tickets, refinements, runs, findings, problems, plans, tokens.List(), tokens.Today);
  }

  /// <summary>The page where an item is dealt with.</summary>
  public static string PageOf(AttentionItem item) => item.Kind switch
  {
    AttentionKind.FixConfiguration or AttentionKind.RenewToken => "health",
    AttentionKind.Refine or AttentionKind.ApproveSpec => item.RefinementId is { } id ? $"refinement/new/{id}" : $"refinement/{item.TicketKey}",
    AttentionKind.WritePlan or AttentionKind.ReviewPlan or AttentionKind.PlanRun => $"plan/{item.TicketKey}",
    AttentionKind.ChooseTicket => "refinement",
    AttentionKind.CheckBudget => "implementation",
    AttentionKind.ReadReport => item.RunId is { } run ? $"implementation/{run}" : "implementation",
    AttentionKind.DecideFindings => "review",
    _ => "",
  };
}
