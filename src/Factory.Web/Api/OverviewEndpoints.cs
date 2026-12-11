using Factory.Core;
using Factory.Core.Domain;
using Factory.Core.Ports;
using Factory.Web.Hosting;
using Microsoft.Extensions.Options;

namespace Factory.Web.Api;

/// <summary>Who is signed in, and the "Needs you" overview (REQ-016).</summary>
internal static class OverviewEndpoints
{
  public static void MapOverviewEndpoints(this RouteGroupBuilder api)
  {
    api.MapGet("/me", (HttpContext context, IOptions<FactoryOptions> options, IssueProject project) =>
      new MeDto(FactoryApi.UserOf(context), options.Value.Mode.ToString(), project.TrackerName));

    api.MapGet("/overview", async (AttentionSource attention, TicketQueries tickets, CancellationToken ct) =>
    {
      var items = await attention.LoadAsync(ct);
      var counts = Attention.CountByStage(items);
      var stages = Enum.GetValues<Stage>()
        .Select(s => new StageCountDto((int)s, Attention.Label(s).Numeral, Attention.Label(s).Name, counts.GetValueOrDefault(s)))
        .ToList();
      var rows = await tickets.ListAsync(ct);
      return new OverviewDto(items.Select(AttentionDto.From).ToList(), stages, rows.Select(TicketRowDto.From).ToList());
    });
  }
}
