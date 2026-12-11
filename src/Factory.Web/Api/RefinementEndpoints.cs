using Factory.Core.Domain;
using Factory.Web.Hosting;

namespace Factory.Web.Api;

/// <summary>The refinement chat and its draft (REQ-002). Approval writes to Jira through the OutboundWriter.</summary>
internal static class RefinementEndpoints
{
  public static void MapRefinementEndpoints(this RouteGroupBuilder api)
  {
    var group = api.MapGroup("/refinements");

    group.MapGet("/", async (TicketQueries tickets, CancellationToken ct) =>
      (await tickets.ListAsync(ct)).Select(TicketRowDto.From).ToList());

    group.MapGet("/{key}", async (string key, TicketQueries tickets, RefinementService refinements, CancellationToken ct) =>
    {
      var ticket = await tickets.FindAsync(key, ct) ?? throw new KeyNotFoundException($"Ticket {key} is not synced from Jira");
      var refinement = await refinements.FindAsync(key, ct);
      return new RefinementViewDto(TicketDto.From(ticket), refinement is null ? null : RefinementDto.From(refinement));
    });

    group.MapPost("/{key}/start", async (string key, HttpContext context, RefinementService refinements, CancellationToken ct) =>
      RefinementDto.From(await refinements.StartAsync(key, FactoryApi.UserOf(context), ct)));

    group.MapPost("/{id:int}/reply", async (int id, ReplyRequest request, RefinementService refinements, CancellationToken ct) =>
    {
      if (request.Answer is null)
      {
        return Results.Problem("An answer is required.", statusCode: StatusCodes.Status400BadRequest);
      }

      var (refinement, outcome) = await refinements.ReplyAsync(id, request.Answer, ct);
      return Results.Ok(new ReplyResponse(RefinementDto.From(refinement), outcome.Accepted, outcome.Problem));
    });

    group.MapPost("/{id:int}/move-on", async (int id, RefinementService refinements, CancellationToken ct) =>
    {
      var (refinement, outcome) = await refinements.MoveOnAsync(id, ct);
      return Results.Ok(new ReplyResponse(RefinementDto.From(refinement), outcome.Accepted, outcome.Problem));
    });

    group.MapPut("/{id:int}/open-questions/{index:int}", async (int id, int index, OpenQuestionAnswer request, RefinementService refinements, CancellationToken ct) =>
      RefinementDto.From(await refinements.ResolveOpenQuestionAsync(id, index, request.Answer ?? "", ct)));

    group.MapPost("/{id:int}/restart", async (int id, HttpContext context, RefinementService refinements, CancellationToken ct) =>
      RefinementDto.From(await refinements.RestartAsync(id, FactoryApi.UserOf(context), ct)));

    group.MapPut("/{id:int}/draft", async (int id, DraftRequest request, RefinementService refinements, CancellationToken ct) =>
    {
      var subTasks = request.SubTasks.Select(s => new SubTask { Summary = s.Summary, Description = s.Description }).ToList();
      return RefinementDto.From(await refinements.UpdateDraftAsync(id, request.Spec, request.ImpactFiles, subTasks, ct));
    });

    group.MapPost("/{id:int}/approve", async (int id, HttpContext context, RefinementService refinements, CancellationToken ct) =>
      RefinementDto.From(await refinements.ApproveAsync(id, FactoryApi.UserOf(context), ct)));
  }
}
