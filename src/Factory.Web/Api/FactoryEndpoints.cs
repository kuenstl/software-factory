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
      IOptions<FactoryOptions> options, IEnumerable<IExecutor> executors, IIssueTracker issues, ISourceControl sourceControl, IBuildServer buildServer,
      FactoryConfigSource config, TicketSync sync, IssueProject project, ISecretProvider secrets, CancellationToken ct) =>
    {
      var o = options.Value;
      var loaded = await config.LoadAsync(ct);
      return new HealthDto(
        o.Mode.ToString(),
        project.TrackerName,
        project.System == IssueTrackerSystem.GitHub
          ? $"{issues.GetType().Name} (issues of {o.Repository} as {project.Key}-<number>)"
          : $"{issues.GetType().Name} (project {project.Key})",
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
        secrets is GhCliSecretProvider gh ? gh.LastSource ?? "gh (not asked yet)" : null);
    });

    api.MapGet("/audit", async (int? limit, IAuditLog audit, CancellationToken ct) =>
      (await audit.ListAsync(Math.Clamp(limit ?? 200, 1, 1000), ct)).Select(AuditEntryDto.From).ToList());
  }
}
