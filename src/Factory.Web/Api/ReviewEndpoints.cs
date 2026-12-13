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

    // REQ-s7r2: whether the pull request is behind main and still merges; reads only.
    group.MapGet("/pull-requests/{id:int}/main", async (int id, ReviewService reviews, CancellationToken ct) =>
      await reviews.CheckMainAsync(id, ct) is { } check
        ? Results.Ok(MainCheckDto.From(check))
        : Results.Problem($"Pull request #{id} is not an open factory pull request", statusCode: StatusCodes.Status404NotFound));

    group.MapPost("/pull-requests/{id:int}/review", async (int id, HttpContext context, ReviewService reviews, CancellationToken ct) =>
    {
      await reviews.ReviewAsync(id, FactoryApi.UserOf(context), ct);
      return Results.NoContent();
    });

    group.MapPost("/pull-requests/{id:int}/post", async (int id, HttpContext context, ReviewService reviews, CancellationToken ct) =>
      new PostedResponse(await reviews.PostAcceptedAsync(id, FactoryApi.UserOf(context), ct)));

    // A review fix (REQ-nj7d AC2, AC8): one run that addresses the accepted findings on the pull request's branch.
    group.MapPost("/pull-requests/{id:int}/fix", async (int id, HttpContext context, ReviewService reviews, RunPlanningService planning, CancellationToken ct) =>
    {
      var entry = await reviews.LoadEntryAsync(id, ct);
      if (entry is null)
      {
        return Results.Problem($"Pull request #{id} is not an open factory pull request", statusCode: StatusCodes.Status404NotFound);
      }

      var outcome = await planning.StartReviewFixAsync(entry, FactoryApi.UserOf(context), ct);
      return outcome.Accepted
        ? Results.Accepted(value: new PlanRunsResponse(true, [], outcome.Runs.Select(RunDto.From).ToList()))
        : Results.Problem(string.Join(" ", outcome.Problems), statusCode: StatusCodes.Status409Conflict, title: "The review fix cannot start");
    });

    group.MapPost("/findings/{id:int}/decision", async (int id, DecisionRequest request, HttpContext context, ReviewService reviews, CancellationToken ct) =>
    {
      await reviews.DecideAsync(id, request.Accept, FactoryApi.UserOf(context), ct);
      return Results.NoContent();
    });
  }
}
