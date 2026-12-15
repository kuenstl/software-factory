using Factory.Core.Configuration;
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

    group.MapGet("/", async (PlanningService planning, TicketQueries tickets, PlanWritings writings, CancellationToken ct) =>
    {
      var summaries = (await tickets.ListAsync(ct)).ToDictionary(t => t.Ticket.Key, t => t.Ticket.Summary);
      return (await planning.ListAsync(ct)).Select(view =>
      {
        var checks = view.Plan is null ? [] : PlanReview.Checks(view.Plan, view.Rules);
        return new PlanRowDto(
          view.Refinement.TicketKey, summaries.GetValueOrDefault(view.Refinement.TicketKey, ""), view.Plan?.Id, view.Plan?.State,
          view.Plan?.Tasks.Count ?? 0, checks.Count(c => c.Met), 5, view.Plan?.ApprovedBy, PlanWritingDto.From(writings.Of(view.Refinement.TicketKey)));
      }).ToList();
    });

    group.MapGet("/{key}", async (string key, TicketQueries tickets, IssueLinks links, PlanningService planning, PlanWritings writings, FactoryConfigSource config, CancellationToken ct) =>
    {
      var ticket = await tickets.FindAsync(key, ct) ?? throw new KeyNotFoundException($"Ticket {key} is not synced from Jira");
      var view = await planning.FindAsync(key, ct);
      var factory = (await config.LoadAsync(ct)).RequireValid();
      var choices = RunTypeChooser.Planned(factory).Select(RunTypeChoiceDto.From).ToList();
      if (view is null)
      {
        return new PlanViewDto(TicketDto.From(ticket, links), false, [], "", null, choices);
      }

      return new PlanViewDto(
        TicketDto.From(ticket, links), true, view.Rules, view.Refinement.Spec,
        view.Plan is null ? null : await DtoAsync(view.Plan, planning, config, ct), choices, view.Requirements,
        PlanWritingDto.From(writings.Of(key)), writings.FailureOf(key));
    });

    // ?again=true replaces a draft with a new research and plan (REQ-034 AC8).
    // The write runs to its end when the page closes (REQ-034 AC12, ADR-0076): only Cancel or the backend stopping ends it early.
    group.MapPost("/{key}/write", async (string key, bool? again, HttpContext context, PlanningService planning, FactoryConfigSource config, IHostApplicationLifetime lifetime) =>
    {
      var stopping = lifetime.ApplicationStopping;
      var plan = await planning.WriteAsync(key, FactoryApi.UserOf(context), again ?? false, stopping);
      return await DtoAsync(plan, planning, config, stopping);
    });

    group.MapPost("/{key}/write/cancel", (string key, PlanWritings writings) =>
      writings.Cancel(key) ? Results.NoContent() : Results.Problem($"No plan of {key} is being written.", statusCode: StatusCodes.Status409Conflict));

    group.MapPut("/{id:int}", async (int id, PlanEditRequest request, HttpContext context, PlanningService planning, FactoryConfigSource config, CancellationToken ct) =>
    {
      var edit = new PlanEdit(
        request.Tasks.Select(t => new PlanTask { Title = t.Title, Files = [.. t.Files], Rules = [.. t.Rules], Check = t.Check, Size = t.Size }).ToList(),
        request.Risks, request.Rollback, request.OutOfScope, request.OpenQuestions);
      return await DtoAsync(await planning.UpdateAsync(id, edit, FactoryApi.UserOf(context), ct), planning, config, ct);
    });

    // REQ-034 AC7: the refinement is approved, so an open question is answered on the plan. The number is 1-based.
    group.MapPost("/{id:int}/questions/{number:int}/answer", async (int id, int number, PlanAnswerRequest request, HttpContext context, PlanningService planning, FactoryConfigSource config, CancellationToken ct) =>
      await DtoAsync(await planning.AnswerAsync(id, number - 1, request.Answer, FactoryApi.UserOf(context), ct), planning, config, ct));

    // The task number is 1-based, as the page shows it ("Task 2").
    group.MapPost("/{id:int}/tasks/{number:int}/split", async (int id, int number, HttpContext context, PlanningService planning, FactoryConfigSource config, CancellationToken ct) =>
      await DtoAsync(await planning.SplitAsync(id, number - 1, FactoryApi.UserOf(context), ct), planning, config, ct));

    group.MapPut("/{id:int}/run-type", async (int id, PlanRunTypeRequest request, HttpContext context, PlanningService planning, FactoryConfigSource config, CancellationToken ct) =>
      await DtoAsync(await planning.SetRunTypeAsync(id, request.RunType, FactoryApi.UserOf(context), ct), planning, config, ct));

    // Approving starts the plan's run at once (REQ-003 AC1, ADR-0051); a refused start leaves the plan approved.
    group.MapPost("/{id:int}/approve", async (int id, HttpContext context, PlanApprovalService approval, PlanningService planning, FactoryConfigSource config, CancellationToken ct) =>
    {
      var started = await approval.ApproveAndStartAsync(id, FactoryApi.UserOf(context), ct);
      return new PlanStartDto(await DtoAsync(started.Plan, planning, config, ct), started.Start.Problems);
    });

    // REQ-034 AC18 (ADR-ky3x): the plan is a draft again, e.g. to add and answer an open question; refused while its run is running.
    group.MapPost("/{id:int}/unapprove", async (int id, HttpContext context, PlanningService planning, FactoryConfigSource config, CancellationToken ct) =>
      await DtoAsync(await planning.UnapproveAsync(id, FactoryApi.UserOf(context), ct), planning, config, ct));

    // Starts the run of an approved plan again: after a refused start, or to run it once more.
    group.MapPost("/{id:int}/start", async (int id, HttpContext context, PlanApprovalService approval, PlanningService planning, FactoryConfigSource config, CancellationToken ct) =>
    {
      var started = await approval.StartAsync(id, FactoryApi.UserOf(context), ct);
      return new PlanStartDto(await DtoAsync(started.Plan, planning, config, ct), started.Start.Problems);
    });
  }

  private static async Task<PlanDto> DtoAsync(ImplementationPlan plan, PlanningService planning, FactoryConfigSource config, CancellationToken ct)
  {
    var rules = await planning.RulesOfAsync(plan, ct);
    var factory = (await config.LoadAsync(ct)).RequireValid();
    var runType = string.IsNullOrEmpty(plan.RunType) ? await planning.ChosenRunTypeAsync(plan, factory, ct) : plan.RunType;
    return PlanDto.From(plan, rules, factory.RiskZones, runType, await planning.LatestRunOfAsync(plan.Id, ct), await planning.SubIssuesOfAsync(plan, ct));
  }
}
