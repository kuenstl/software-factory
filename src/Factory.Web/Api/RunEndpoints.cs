using Factory.Core.Execution;
using Factory.Core.Runs;
using Factory.Web.Hosting;

namespace Factory.Web.Api;

/// <summary>The run planner (REQ-003), the morning report (REQ-006) and the station times (REQ-023).</summary>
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
        loaded.Budgets.Night.Start,
        loaded.Budgets.Night.End,
        BudgetDto.From(await planning.BudgetAsync(night, ct)),
        loaded.RunTypes.Values.Select(RunTypeDto.From).ToList(),
        executors.Select(e => e.Name).ToList(),
        (await tickets.ApprovedAsync(ct)).Select(TicketDto.From).ToList(),
        (await runs.OfNightAsync(night, ct)).Select(RunDto.From).ToList());
    });

    api.MapPost("/runs", async (PlanRunsRequest request, HttpContext context, RunPlanningService planning, TimeProvider time, CancellationToken ct) =>
    {
      var night = await planning.TonightAsync(ct);
      var outcome = await planning.PlanAsync(new PlanRequest(
        request.TicketKeys, request.RunType, request.PromptVersions, request.Executor, request.StartNow, night, FactoryApi.UserOf(context), time.GetUtcNow()), ct);
      return new PlanRunsResponse(outcome.Accepted, outcome.Problems, outcome.Runs.Select(RunDto.From).ToList());
    });

    api.MapGet("/morning-report", async (string? night, RunQueries runs, CancellationToken ct) =>
    {
      if (night is not null && !DateOnly.TryParseExact(night, "yyyy-MM-dd", out _))
      {
        return Results.Problem("night must be a date like 2026-12-07", statusCode: StatusCodes.Status400BadRequest);
      }

      var report = await runs.MorningReportAsync(night is null ? null : DateOnly.ParseExact(night, "yyyy-MM-dd"), ct);
      return Results.Ok(MorningReportDto.From(report));
    });

    api.MapGet("/stations", async (RunQueries runs, CancellationToken ct) => StationReportDto.From(await runs.StationTimesAsync(ct)));
  }
}
