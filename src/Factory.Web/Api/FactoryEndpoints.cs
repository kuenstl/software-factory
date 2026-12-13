using Factory.Connectors.GitHub;
using Factory.Core;
using Factory.Core.Audit;
using Factory.Core.Execution;
using Factory.Core.Ports;
using Factory.Core.Secrets;
using Factory.Web.Hosting;
using Microsoft.Extensions.Options;

namespace Factory.Web.Api;

/// <summary>Health and settings (REQ-008, REQ-010) and the audit log (REQ-009).</summary>
internal static class FactoryEndpoints
{
  public static void MapFactoryEndpoints(this RouteGroupBuilder api)
  {
    api.MapGet("/health", async (
      IOptions<FactoryOptions> options, IEnumerable<IExecutor> executors, IIssueTracker jira, ISourceControl sourceControl, IBuildServer buildServer,
      FactoryConfigSource config, TicketSync sync, ISecretProvider secrets, TokenExpirySource tokens, CancellationToken ct) =>
    {
      var o = options.Value;
      var loaded = await config.LoadAsync(ct);
      var today = tokens.Today;
      return new HealthDto(
        o.Mode.ToString(),
        o.Hosting.ToString(),
        o.IssueTracker.ToString(),
        $"{jira.GetType().Name} (project {o.TrackerProject})",
        $"{sourceControl.GetType().Name} ({o.Repository})",
        buildServer.GetType().Name,
        executors.Select(e => e.Name).ToList(),
        config.Directory,
        loaded.Config?.Version,
        loaded.IsValid,
        loaded.Problems.Select(p => p.ToString()).ToList(),
        loaded.Config?.RunTypes.Keys.ToList() ?? [],
        loaded.Config?.Budgets.Night,
        sync.Last,
        secrets is GhCliSecretProvider gh ? gh.LastSource ?? "gh (not asked yet)" : null,
        tokens.List().Select(t => TokenDto.From(t, today)).ToList(),
        loaded.Config is { } c
          ? [RunBudgetDto.From("default", c.Budgets.DefaultRunBudget), .. c.RunTypes.Values.Select(r => RunBudgetDto.From(r.Name, r.Budget))]
          : []);
    });

    // Replaces a token the page lists (REQ-008 AC5, ADR-sx4c); the value is never returned or audited.
    api.MapPut("/health/tokens/{name}", async (string name, TokenRequest request, HttpContext context, TokenReplacement tokens, CancellationToken ct) =>
    {
      try
      {
        await tokens.ReplaceAsync(FactoryApi.UserOf(context), name, request.Value, request.ExpiresOn, ct);
        return Results.NoContent();
      }
      catch (ArgumentException e)
      {
        return Results.Problem(e.Message, statusCode: StatusCodes.Status400BadRequest);
      }
    });

    // Runs on request, not with /health: a system that does not answer must not slow the page (REQ-008 AC1).
    api.MapGet("/health/connections", async (ConnectionChecks checks, TimeProvider time, CancellationToken ct) =>
      new ConnectionsDto(time.GetUtcNow(), await checks.RunAsync(ct)));

    // The latest page, or with ?from=<entry id> every entry from that one on (REQ-009 AC2).
    api.MapGet("/audit", async (int? limit, long? from, IAuditLog audit, CancellationToken ct) =>
    {
      var pageSize = Math.Clamp(limit ?? 200, 1, 1000);
      return AuditLogDto.From(await audit.PageAsync(from, pageSize, ct), pageSize);
    });
  }
}
