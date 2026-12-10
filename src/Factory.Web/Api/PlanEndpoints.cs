using Factory.Core.Domain;
using Factory.Core.Planning;
using Factory.Web.Hosting;

namespace Factory.Web.Api;

/// <summary>Station 2: the plans of approved specs and their review (REQ-034, ADR-0040).</summary>
internal static class PlanEndpoints
{
  public static void MapPlanEndpoints(this RouteGroupBuilder api)
  {
    var group = api.MapGroup("/plans");

    group.MapGet("/", async (PlanningService planning, TicketQueries tickets, CancellationToken ct) =>
    {
      var summaries = (await tickets.ListAsync(ct)).ToDictionary(t => t.Ticket.Key, t => t.Ticket.Summary);
      return (await planning.ListAsync(ct)).Select(view =>
      {
        var checks = view.Plan is null ? [] : PlanReview.Checks(view.Plan, view.Rules);
        return new PlanRowDto(
          view.Refinement.TicketKey, summaries.GetValueOrDefault(view.Refinement.TicketKey, ""), view.Plan?.Id, view.Plan?.State,
          view.Plan?.Tasks.Count ?? 0, checks.Count(c => c.Met), 5, view.Plan?.ApprovedBy);
      }).ToList();
    });

    group.MapGet("/{key}", async (string key, TicketQueries tickets, PlanningService planning, FactoryConfigSource config, CancellationToken ct) =>
    {
      var ticket = await tickets.FindAsync(key, ct) ?? throw new KeyNotFoundException($"Ticket {key} is not synced from Jira");
      var view = await planning.FindAsync(key, ct);
      if (view is null)
      {
        return new PlanViewDto(TicketDto.From(ticket), false, [], "", [], null);
      }

      var zones = (await config.LoadAsync(ct)).RequireValid().RiskZones;
      return new PlanViewDto(
        TicketDto.From(ticket), true, view.Rules, view.Refinement.Spec, view.Refinement.ImpactFiles,
        view.Plan is null ? null : PlanDto.From(view.Plan, view.Rules, zones));
    });

    // ?again=true replaces a draft with a new research and plan (REQ-034 AC8).
    group.MapPost("/{key}/write", async (string key, bool? again, HttpContext context, PlanningService planning, FactoryConfigSource config, CancellationToken ct) =>
    {
      var plan = await planning.WriteAsync(key, FactoryApi.UserOf(context), again ?? false, ct);
      return await DtoAsync(plan, planning, config, ct);
    });

    group.MapPut("/{id:int}", async (int id, PlanEditRequest request, HttpContext context, PlanningService planning, FactoryConfigSource config, CancellationToken ct) =>
    {
      var edit = new PlanEdit(
        request.Tasks.Select(t => new PlanTask { Title = t.Title, Files = [.. t.Files], Rules = [.. t.Rules], Check = t.Check, Size = t.Size }).ToList(),
        request.Risks, request.Rollback, request.OutOfScope, request.OpenQuestions);
      return await DtoAsync(await planning.UpdateAsync(id, edit, FactoryApi.UserOf(context), ct), planning, config, ct);
    });

    // The task number is 1-based, as the page shows it ("Task 2").
    group.MapPost("/{id:int}/tasks/{number:int}/split", async (int id, int number, HttpContext context, PlanningService planning, FactoryConfigSource config, CancellationToken ct) =>
      await DtoAsync(await planning.SplitAsync(id, number - 1, FactoryApi.UserOf(context), ct), planning, config, ct));

    group.MapPost("/{id:int}/approve", async (int id, HttpContext context, PlanningService planning, FactoryConfigSource config, CancellationToken ct) =>
      await DtoAsync(await planning.ApproveAsync(id, FactoryApi.UserOf(context), ct), planning, config, ct));
  }

  private static async Task<PlanDto> DtoAsync(ImplementationPlan plan, PlanningService planning, FactoryConfigSource config, CancellationToken ct)
  {
    var rules = await planning.RulesOfAsync(plan, ct);
    return PlanDto.From(plan, rules, (await config.LoadAsync(ct)).RequireValid().RiskZones);
  }
}
