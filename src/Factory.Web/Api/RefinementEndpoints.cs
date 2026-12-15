using Factory.Core;
using Factory.Core.Domain;
using Factory.Core.Ports;
using Factory.Core.Refinement;
using Factory.Web.Hosting;
using Microsoft.Extensions.Options;

namespace Factory.Web.Api;

/// <summary>The refinement chat and its draft (REQ-002). Approval writes to Jira through the OutboundWriter.</summary>
internal static class RefinementEndpoints
{
  /// <summary>
  /// A write that names an activity key in <see cref="AgentActivities.Header"/> reports what its agent does
  /// under that key while it runs (REQ-002 AC29, ADR-0082). A missing or malformed key follows nothing.
  /// </summary>
  private static async ValueTask<object?> FollowActivity(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
  {
    var http = context.HttpContext;
    var key = http.Request.Headers[AgentActivities.Header].ToString();
    if (HttpMethods.IsGet(http.Request.Method) || !AgentActivities.IsKey(key))
    {
      return await next(context);
    }

    using var followed = http.RequestServices.GetRequiredService<AgentActivities>().Follow(key);
    return await next(context);
  }

  /// <summary>
  /// Adds the check against today's code in progress and the last failure to every refinement an endpoint returns
  /// (REQ-002 AC35, ADR-mj3n): they live in <see cref="ScenarioCheckRuns"/>, not in the refinement.
  /// </summary>
  private static async ValueTask<object?> WithCheck(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
  {
    var result = await next(context);
    var services = context.HttpContext.RequestServices;
    var runs = services.GetRequiredService<ScenarioCheckRuns>();
    var options = services.GetRequiredService<IOptions<FactoryOptions>>().Value;
    var auto = options.Scenarios.AutoCheckIn(options.Mode);
    RefinementDto With(RefinementDto r) => r with
    {
      Checking = ScenarioCheckRunDto.From(runs.Of(r.Id)),
      CheckFailure = runs.FailureOf(r.Id),
      AutoCheck = auto,
      HiddenScenariosOn = options.Scenarios.Hidden,
      // REQ-038 AC10: with hidden scenarios off, approval shows every example and needs no check against today's code.
      DefinitionOfReady = options.Scenarios.Hidden ? r.DefinitionOfReady
        : RefinementDraft.WithHiddenOff(r.DefinitionOfReady.Select(c => new ReadyCheck(c.Label, c.Met))).Select(c => new ReadyCheckDto(c.Label, c.Met)).ToList(),
    };
    return result switch
    {
      RefinementDto r => With(r),
      RefinementViewDto { Refinement: { } r } view => view with { Refinement = With(r) },
      _ => result,
    };
  }

  public static void MapRefinementEndpoints(this RouteGroupBuilder api)
  {
    var group = api.MapGroup("/refinements").AddEndpointFilter(FollowActivity).AddEndpointFilter(WithCheck);

    // REQ-002 AC29 (ADR-0082): what the agent is doing for the write request that named this key.
    // Before "/{key}" for readability; its two segments would not match it anyway.
    group.MapGet("/activity/{key}", (string key, AgentActivities activities) =>
      AgentActivities.IsKey(key) && activities.Of(key) is { } state ? Results.Ok(AgentActivityDto.From(state)) : Results.NoContent());

    group.MapGet("/", async (TicketQueries tickets, CancellationToken ct) =>
      (await tickets.ListAsync(ct)).Select(TicketRowDto.From).ToList());

    // New features (REQ-037 AC7): before "/{key}", which they would otherwise match.
    group.MapGet("/new", async (RefinementService refinements, CancellationToken ct) =>
      (await refinements.ListNewFeaturesAsync(ct)).Select(NewFeatureRowDto.From).ToList());

    group.MapPost("/new", async (NewFeatureRequest request, HttpContext context, RefinementService refinements, CancellationToken ct) =>
      RefinementDto.From(await refinements.StartNewFeatureAsync(request.Idea ?? "", FactoryApi.UserOf(context), ct)));

    group.MapGet("/new/{id:int}", async (int id, RefinementService refinements, IssueLinks links, IIssueTracker tracker, CancellationToken ct) =>
    {
      var refinement = await refinements.FindByIdAsync(id, ct);
      if (refinement is null || !refinement.NewFeature)
      {
        throw new KeyNotFoundException($"New feature {id} does not exist");
      }

      var ticket = new TicketDto(refinement.TicketKey, refinement.FeatureSummary, refinement.FeatureDescription, [], refinement.TicketKey.Length == 0 ? "Not in Jira yet" : "Created", Url: links.For(refinement.TicketKey)?.AbsoluteUri);
      return new RefinementViewDto(ticket, RefinementDto.From(refinement), tracker.FeatureIssueTypes);
    });

    group.MapGet("/{key}", async (string key, TicketQueries tickets, IssueLinks links, RefinementService refinements, CancellationToken ct) =>
    {
      var ticket = await tickets.FindAsync(key, ct) ?? throw new KeyNotFoundException($"Ticket {key} is not synced from Jira");
      var refinement = await refinements.FindAsync(key, ct);
      return new RefinementViewDto(TicketDto.From(ticket, links), refinement is null ? null : RefinementDto.From(refinement));
    });

    group.MapPost("/{key}/start", async (string key, HttpContext context, RefinementService refinements, CancellationToken ct) =>
      RefinementDto.From(await refinements.StartAsync(key, FactoryApi.UserOf(context), ct)));

    group.MapPost("/{id:int}/reply", async (int id, ReplyRequest request, RefinementService refinements, HttpContext context, CancellationToken ct) =>
    {
      if (request.Answer is null)
      {
        return Results.Problem("An answer is required.", statusCode: StatusCodes.Status400BadRequest);
      }

      var files = (request.Files ?? []).Select(f => new AttachedFile(f.Name ?? "", f.Content, f.Data is { } data ? Base64(data) : null)).ToList();
      var (refinement, outcome) = await refinements.ReplyAsync(id, request.Answer, FactoryApi.UserOf(context), files, ct);
      return Results.Ok(new ReplyResponse(RefinementDto.From(refinement), outcome.Accepted, outcome.Problem));
    });

    group.MapPost("/{id:int}/move-on", async (int id, RefinementService refinements, CancellationToken ct) =>
    {
      var (refinement, outcome) = await refinements.MoveOnAsync(id, ct);
      return Results.Ok(new ReplyResponse(RefinementDto.From(refinement), outcome.Accepted, outcome.Problem));
    });

    group.MapPut("/{id:int}/open-questions/{index:int}", async (int id, int index, OpenQuestionAnswer request, RefinementService refinements, CancellationToken ct) =>
      RefinementDto.From(await refinements.ResolveOpenQuestionAsync(id, index, request.Answer ?? "", ct)));

    group.MapPost("/{id:int}/send-back", async (int id, SendBackRequest request, HttpContext context, RefinementService refinements, CancellationToken ct) =>
      RefinementDto.From(await refinements.SendBackAsync(id, request.Reason ?? "", FactoryApi.UserOf(context), ct)));

    // The check runs to its end when the page closes (REQ-002 AC35, ADR-mj3n): only Cancel, a newer draft or the backend stopping ends it early.
    group.MapPost("/{id:int}/scenario-check", async (int id, HttpContext context, RefinementService refinements, IHostApplicationLifetime lifetime) =>
      RefinementDto.From(await refinements.CheckScenariosAsync(id, FactoryApi.UserOf(context), lifetime.ApplicationStopping)));

    group.MapPost("/{id:int}/scenario-check/cancel", (int id, ScenarioCheckRuns runs) =>
      runs.Cancel(id) ? Results.NoContent() : Results.Problem("No check of this draft is running.", statusCode: StatusCodes.Status409Conflict));

    // Write again (REQ-qj87 AC3): the step writer runs afresh, then the check against today's code.
    group.MapPost("/{id:int}/steps/rewrite", async (int id, HttpContext context, RefinementService refinements, IHostApplicationLifetime lifetime) =>
      RefinementDto.From(await refinements.CheckScenariosAsync(id, FactoryApi.UserOf(context), lifetime.ApplicationStopping, writeStepsAgain: true)));

    group.MapPost("/{id:int}/restart", async (int id, HttpContext context, RefinementService refinements, CancellationToken ct) =>
      RefinementDto.From(await refinements.RestartAsync(id, FactoryApi.UserOf(context), ct)));

    // Discard (REQ-002 AC34, ADR-gzq6): deletes a refinement nothing was written to the tracker for.
    group.MapDelete("/{id:int}", async (int id, HttpContext context, RefinementService refinements, CancellationToken ct) =>
    {
      await refinements.DiscardAsync(id, FactoryApi.UserOf(context), ct);
      return Results.NoContent();
    });

    group.MapPut("/{id:int}/draft", async (int id, DraftRequest request, RefinementService refinements, CancellationToken ct) =>
    {
      var subTasks = request.SubTasks.Select(s => new SubTask { Summary = s.Summary, Description = s.Description }).ToList();
      return RefinementDto.From(await refinements.UpdateDraftAsync(id, request.Spec, subTasks, request.Refactoring, ct, request.Name, request.IssueType));
    });

    // Visible or hidden (REQ-038 AC4); rule and example count from 0.
    group.MapPut("/{id:int}/rules/{rule:int}/examples/{example:int}", async (int id, int rule, int example, HideExampleRequest request, RefinementService refinements, CancellationToken ct) =>
      RefinementDto.From(await refinements.SetHiddenAsync(id, rule, example, request.Hidden, ct)));

    // Context for the agent (REQ-037 AC1, AC2).
    group.MapPost("/{id:int}/context", async (int id, AddContextRequest request, HttpContext context, RefinementService refinements, CancellationToken ct) =>
    {
      var user = FactoryApi.UserOf(context);
      var reference = request.Reference ?? "";
      var refinement = request.Kind switch
      {
        ContextKind.JiraIssue => await refinements.AddJiraContextAsync(id, reference, user, ct),
        ContextKind.GitHubIssue => await refinements.AddGitHubContextAsync(id, reference, user, ct),
        _ when request.Data is { } data => await refinements.AddDocumentContextAsync(id, reference, Base64(data), user, ct),
        _ => await refinements.AddFileContextAsync(id, reference, request.Content ?? "", user, ct),
      };
      return RefinementDto.From(refinement);
    });

    // Issues named in a text, where no answer is asked for, as in a draft (REQ-037 AC12).
    group.MapPost("/{id:int}/context/named", async (int id, NamedContextRequest request, HttpContext context, RefinementService refinements, CancellationToken ct) =>
      RefinementDto.From(await refinements.AddMentionedContextAsync(id, request.Text ?? "", FactoryApi.UserOf(context), ct)));

    group.MapDelete("/{id:int}/context", async (int id, ContextKind kind, string reference, HttpContext context, RefinementService refinements, CancellationToken ct) =>
      RefinementDto.From(await refinements.RemoveContextAsync(id, kind, reference, FactoryApi.UserOf(context), ct)));

    // REQ-002 AC36 (ADR-r836): the spec is a draft again, e.g. to send it back to the chat; refused while its plan is approved.
    group.MapPost("/{id:int}/unapprove", async (int id, HttpContext context, RefinementService refinements, CancellationToken ct) =>
      RefinementDto.From(await refinements.UnapproveAsync(id, FactoryApi.UserOf(context), ct)));

    group.MapPost("/{id:int}/approve", async (int id, HttpContext context, RefinementService refinements, CancellationToken ct) =>
      RefinementDto.From(await refinements.ApproveAsync(id, FactoryApi.UserOf(context), ct)));
  }

  private static byte[] Base64(string data)
  {
    try
    {
      return Convert.FromBase64String(data);
    }
    catch (FormatException)
    {
      throw new RefinementRefusedException("The file did not arrive intact; add it again.");
    }
  }
}
