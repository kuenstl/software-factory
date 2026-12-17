using Factory.Core.Evidence;
using Factory.Core.Execution;
using Factory.Core.Runs;
using Factory.Web.Hosting;

namespace Factory.Web.Api;

/// <summary>Starting runs (REQ-003), the latest runs and one run (REQ-006), the station times (REQ-023) and the metrics (REQ-035).</summary>
internal static class RunEndpoints
{
  public static void MapRunEndpoints(this RouteGroupBuilder api)
  {
    api.MapGet("/runs/planner", async (
      RunPlanningService planning, FactoryConfigSource config, TicketQueries tickets, RunQueries runs, IEnumerable<IExecutor> executors, CancellationToken ct) =>
    {
      var loaded = (await config.LoadAsync(ct)).RequireValid();
      var night = await planning.TonightAsync(ct);
      return new PlannerDto(
        night,
        BudgetDto.From(await planning.BudgetAsync(night, ct)),
        loaded.RunTypes.Values.Select(RunTypeDto.From).ToList(),
        executors.Select(e => e.Name).ToList(),
        (await tickets.WithApprovedPlanAsync(ct)).Select(TicketDto.From).ToList(),
        (await runs.OfNightAsync(night, ct)).Select(RunDto.From).ToList());
    });

    api.MapPost("/runs", async (PlanRunsRequest request, HttpContext context, RunPlanningService planning, TimeProvider time, CancellationToken ct) =>
    {
      var night = await planning.TonightAsync(ct);
      var outcome = await planning.PlanAsync(new PlanRequest(
        request.TicketKeys, request.RunType, request.PromptVersions, request.Executor, night, FactoryApi.UserOf(context), time.GetUtcNow()), ct);
      return new PlanRunsResponse(outcome.Accepted, outcome.Problems, outcome.Runs.Select(RunDto.From).ToList());
    });

    // One button per report run (REQ-024 AC4): triage, tech-debt scan, retrospective.
    api.MapPost("/runs/report", async (ReportRunRequest request, HttpContext context, RunPlanningService planning, CancellationToken ct) =>
    {
      var outcome = await planning.StartReportAsync(request.RunType, request.TicketKey, FactoryApi.UserOf(context), ct);
      return new PlanRunsResponse(outcome.Accepted, outcome.Problems, outcome.Runs.Select(RunDto.From).ToList());
    });

    // A failed or cancelled run, again (REQ-003 AC11): the same ticket, run type, prompt version and executor.
    api.MapPost("/runs/{id:int}/again", async (int id, HttpContext context, RunPlanningService planning, CancellationToken ct) =>
    {
      var outcome = await planning.RunAgainAsync(id, FactoryApi.UserOf(context), ct);
      return new PlanRunsResponse(outcome.Accepted, outcome.Problems, outcome.Runs.Select(RunDto.From).ToList());
    });

    // A planned or running run, stopped by a person (REQ-006 AC13).
    api.MapPost("/runs/{id:int}/stop", async (int id, HttpContext context, NightRunner runner, CancellationToken ct) =>
    {
      await runner.StopAsync(id, FactoryApi.UserOf(context), ct);
      return Results.NoContent();
    });

    // A failed, rejected, cancelled or blocked run's report, read: it leaves the overview (REQ-016 AC7).
    api.MapPost("/runs/{id:int}/read", async (int id, HttpContext context, RunPlanningService planning, CancellationToken ct) =>
    {
      await planning.MarkReportReadAsync(id, FactoryApi.UserOf(context), ct);
      return Results.NoContent();
    });

    api.MapGet("/runs", async (int? from, RunQueries runs, CancellationToken ct) => RunListDto.From(await runs.LatestAsync(from, ct)));

    // One run: what it did and why it stopped (REQ-006 AC9), and while it runs what it is doing (AC11).
    api.MapGet("/runs/{id:int}", async (int id, RunQueries runs, TrajectoryStore trajectories, RunProgress progress, RunWaits waits, CancellationToken ct) =>
    {
      var row = await runs.OneAsync(id, ct);
      return RunDetailDto.From(row, trajectories.ReadTail(row.Result?.TrajectoryPath), progress.Of(id), waits.Of(id));
    });

    // The run's evidence bundle (REQ-j3p3 AC6): signed in only, like every /api route, never cached, every download audited.
    // It writes the audit log, so it needs the request header like a write: a link or image on another site cannot record a download.
    api.MapGet("/runs/{id:int}/evidence", async (int id, HttpContext context, EvidenceWriter evidence, CancellationToken ct) =>
    {
      var zip = await evidence.DownloadAsync(id, FactoryApi.UserOf(context), ct) ?? throw new KeyNotFoundException($"Run {id} has no evidence bundle");
      context.Response.Headers.CacheControl = "no-store";
      return Results.File(zip, "application/zip", EvidenceStore.FileNameOf(id));
    }).AddEndpointFilter(FactoryApi.RequireHeader);

    // The check of a stored evidence bundle (REQ-j3p3 AC7); changes nothing but the audit log on a mismatch.
    api.MapGet("/runs/{id:int}/evidence/check", async (int id, HttpContext context, EvidenceWriter evidence, TimeProvider time, CancellationToken ct) =>
    {
      var check = await evidence.CheckAsync(id, FactoryApi.UserOf(context), ct) ?? throw new KeyNotFoundException($"Run {id} has no evidence bundle");
      return new EvidenceCheckDto(check.Intact, check.Mismatches, time.GetUtcNow());
    }).AddEndpointFilter(FactoryApi.RequireHeader);

    api.MapGet("/stations", async (RunQueries runs, CancellationToken ct) => StationReportDto.From(await runs.StationTimesAsync(ct)));

    api.MapGet("/metrics", async (RunQueries runs, CancellationToken ct) => MetricsDto.From(await runs.MetricsAsync(ct)));
  }
}
