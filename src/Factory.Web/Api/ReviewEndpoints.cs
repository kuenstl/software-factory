using Factory.Web.Hosting;

namespace Factory.Web.Api;

/// <summary>The risk-based review board (REQ-007). Posting writes to Bitbucket through the OutboundWriter.</summary>
internal static class ReviewEndpoints
{
  public static void MapReviewEndpoints(this RouteGroupBuilder api)
  {
    var group = api.MapGroup("/review");

    group.MapGet("/", async (ReviewService reviews, CancellationToken ct) =>
      (await reviews.LoadBoardAsync(ct)).Select(BoardEntryDto.From).ToList());

    group.MapPost("/pull-requests/{id:int}/review", async (int id, HttpContext context, ReviewService reviews, CancellationToken ct) =>
    {
      await reviews.ReviewAsync(id, FactoryApi.UserOf(context), ct);
      return Results.NoContent();
    });

    group.MapPost("/pull-requests/{id:int}/post", async (int id, HttpContext context, ReviewService reviews, CancellationToken ct) =>
      new PostedResponse(await reviews.PostAcceptedAsync(id, FactoryApi.UserOf(context), ct)));

    group.MapPost("/findings/{id:int}/decision", async (int id, DecisionRequest request, HttpContext context, ReviewService reviews, CancellationToken ct) =>
    {
      await reviews.DecideAsync(id, request.Accept, FactoryApi.UserOf(context), ct);
      return Results.NoContent();
    });
  }
}
