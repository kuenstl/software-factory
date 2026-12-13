using System.Net;
using System.Net.Http.Json;
using Factory.Core.Domain;
using Factory.Core.Runs;
using Factory.Executors.Fake;
using Factory.Tests.Acceptance.Steps;
using Factory.Tests.Support;
using Factory.Web.Api;

namespace Factory.Tests.Web;

/// <summary>REQ-019: the JSON API in demo mode. One app per test class.</summary>
public sealed class WebApiTests(DemoApp app) : IClassFixture<DemoApp>
{
  [Fact]
  public async Task Me_WhenSignedIn_ShouldNameTheDemoUserAndTheMode()
  {
    var me = await GetAsync<MeDto>("/api/me");

    Assert.Equal(new MeDto("demo.developer", "Demo"), me);
  }

  [Fact]
  public async Task Overview_WhenRead_ShouldWriteEnumsByName()
  {
    var json = await app.CreateClient().GetStringAsync("/api/overview");

    Assert.Contains("\"kind\":\"ChooseTicket\"", json);
  }

  [Fact]
  public async Task Overview_WhenRead_ShouldListEveryTicketWithItsRefinementState()
  {
    var overview = await GetAsync<OverviewDto>("/api/overview");

    Assert.Equal(["ACME-101", "ACME-102", "ACME-103", "ACME-104"], overview.Tickets.Select(t => t.Key).Take(4));
    Assert.Equal(4, overview.Stages.Count);
  }

  [Fact]
  public async Task UnknownApiPath_WhenRequested_ShouldBeNotFound()
  {
    var response = await app.CreateClient().GetAsync("/api/does-not-exist");

    Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
  }

  [Fact]
  public async Task Write_WhenTheRequestHeaderIsMissing_ShouldBeRefused()
  {
    var response = await app.CreateClient().PostAsync("/api/review/pull-requests/1/post", null);

    Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
  }

  [Fact]
  public async Task RefinementView_WhenTheTicketIsUnknown_ShouldBeNotFound()
  {
    var response = await app.CreateClient().GetAsync("/api/refinements/ACME-999");

    Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
  }

  [Fact]
  public async Task Approve_WhenTheRefinementIsStillAConversation_ShouldBeAConflict()
  {
    var started = await SendAsync(HttpMethod.Post, "/api/refinements/ACME-103/start");
    var refinement = (await started.Content.ReadFromJsonAsync<RefinementDto>(WebApiSteps.Json))!;

    var response = await SendAsync(HttpMethod.Post, $"/api/refinements/{refinement.Id}/approve");

    Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    Assert.Contains("Only a draft can be approved.", await response.Content.ReadAsStringAsync());
  }

  [Fact]
  public async Task HideExample_WhenSentThroughTheApi_ShouldReturnTheRulesAndFeatureFiles()
  {
    var started = await SendAsync(HttpMethod.Post, "/api/refinements/ACME-102/start");
    var refinement = (await started.Content.ReadFromJsonAsync<RefinementDto>(WebApiSteps.Json))!;
    while (refinement.Step != RefinementStep.Done)
    {
      var replied = await SendAsync(HttpMethod.Post, $"/api/refinements/{refinement.Id}/reply", new ReplyRequest(refinement.Suggestion));
      var reply = (await replied.Content.ReadFromJsonAsync<ReplyResponse>(WebApiSteps.Json))!;
      Assert.True(reply.Accepted, reply.Problem);
      refinement = reply.Refinement;
    }

    var response = await SendAsync(HttpMethod.Put, $"/api/refinements/{refinement.Id}/rules/0/examples/0", new HideExampleRequest(true));
    var hidden = (await response.Content.ReadFromJsonAsync<RefinementDto>(WebApiSteps.Json))!;

    Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    Assert.Equal(("unwanted behaviour", true, true), (hidden.Rules[0].Pattern, hidden.Rules[0].Examples[0].Hidden, hidden.Rules[0].Examples[1].Hidden));
    Assert.Equal(2, hidden.VisibleScenarios.Count);
    Assert.Single(hidden.HiddenScenarios);
    Assert.Contains(hidden.DefinitionOfReady, c => c.Label == "Every rule keeps a visible example" && !c.Met);
  }

  [Fact]
  public async Task Reply_WhenTheAnswerIsMissing_ShouldBeABadRequest()
  {
    var started = await SendAsync(HttpMethod.Post, "/api/refinements/ACME-102/start");
    var refinement = (await started.Content.ReadFromJsonAsync<RefinementDto>(WebApiSteps.Json))!;

    var response = await SendAsync(HttpMethod.Post, $"/api/refinements/{refinement.Id}/reply", new { });

    Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
  }

  [Fact]
  public async Task Planner_WhenRead_ShouldOfferTheRunTypesAndExecutors()
  {
    var planner = await GetAsync<PlannerDto>("/api/runs/planner");

    Assert.NotEmpty(planner.RunTypes);
    Assert.Contains(FakeExecutor.ExecutorName, planner.Executors);
  }

  [Fact]
  public async Task PlanRuns_WhenNoTicketIsApproved_ShouldReturnTheProblems()
  {
    var response = await SendAsync(HttpMethod.Post, "/api/runs", new PlanRunsRequest(["ACME-104"], "implement-ticket", ["v1"], FakeExecutor.ExecutorName));
    var outcome = (await response.Content.ReadFromJsonAsync<PlanRunsResponse>(WebApiSteps.Json))!;

    Assert.False(outcome.Accepted);
    Assert.NotEmpty(outcome.Problems);
  }

  [Fact]
  public async Task Runs_WhenNoRunWasStarted_ShouldBeEmpty()
  {
    var report = await GetAsync<RunListDto>("/api/runs");

    Assert.Equal((0, RunList.Latest), (report.Rows.Count, report.Limit));
  }

  [Fact]
  public async Task Metrics_WhenNoRunHasEnded_ShouldRateNothing()
  {
    // REQ-035 AC7, AC8: without a base a rate is empty, never 0 %.
    var metrics = await GetAsync<MetricsDto>("/api/metrics");

    Assert.Equal(0, metrics.EndedRuns);
    Assert.Equal(new RatioDto(0, 0), metrics.Autonomy.WithoutHelp);
    Assert.Null(metrics.LeadTime.MedianLead);
    Assert.Null(metrics.LeadTime.FlowEfficiency);
    Assert.Equal(["Patch guard", "Tests", "Hidden scenarios", "AI review"], metrics.Gates.Select(g => g.Name));
    Assert.Empty(metrics.Experiments);
  }

  [Fact]
  public async Task Stations_WhenRead_ShouldListEveryStationInOrder()
  {
    // REQ-023: the Svelte page reads the station times from the API.
    var report = await GetAsync<StationReportDto>("/api/stations");

    Assert.Equal(Enum.GetValues<Factory.Core.Runs.Station>(), report.StationOrder);
    Assert.All(report.Flows, f => Assert.NotEmpty(f.Lead));
  }

  [Fact]
  public async Task ReviewBoard_WhenRead_ShouldBeAList()
  {
    var response = await app.CreateClient().GetAsync("/api/review");

    Assert.Equal(HttpStatusCode.OK, response.StatusCode);
  }

  [Fact]
  public async Task Health_WhenRead_ShouldShowTheDemoWiringAndAValidConfiguration()
  {
    var health = await GetAsync<HealthDto>("/api/health");

    Assert.Equal(("Demo", true), (health.Mode, health.ConfigValid));
    Assert.StartsWith("InMemory", health.Jira);
  }

  [Fact]
  public async Task Audit_WhenAppStarted_ShouldRecordTheTicketSync()
  {
    var entries = (await GetAsync<AuditLogDto>("/api/audit")).Entries;

    Assert.Contains(entries, e => e.Action == "tickets.sync");
  }

  [Fact]
  public async Task Discard_WhenANewFeatureIsDiscarded_ShouldBeNoContentAndNoLongerListed()
  {
    var started = await SendAsync(HttpMethod.Post, "/api/refinements/new", new { idea = "Keep pipes from freezing." });
    var refinement = (await started.Content.ReadFromJsonAsync<RefinementDto>(WebApiSteps.Json))!;

    var response = await SendAsync(HttpMethod.Delete, $"/api/refinements/{refinement.Id}");
    var listed = await GetAsync<List<NewFeatureRowDto>>("/api/refinements/new");
    var again = await SendAsync(HttpMethod.Delete, $"/api/refinements/{refinement.Id}");

    Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    Assert.DoesNotContain(listed, f => f.Id == refinement.Id);
    Assert.Equal(HttpStatusCode.NotFound, again.StatusCode);
  }

  [Fact]
  public async Task NewFeature_WhenStartedAndGivenContext_ShouldBeListedAndShowTheContextWithoutItsContent()
  {
    var started = await SendAsync(HttpMethod.Post, "/api/refinements/new", new { idea = "Keep pipes from freezing." });
    var refinement = (await started.Content.ReadFromJsonAsync<RefinementDto>(WebApiSteps.Json))!;

    var added = await SendAsync(HttpMethod.Post, $"/api/refinements/{refinement.Id}/context", new { kind = "File", reference = "notes.md", content = "Pipes freeze at 0 °C." });
    var json = await added.Content.ReadAsStringAsync();
    var view = await GetAsync<RefinementViewDto>($"/api/refinements/new/{refinement.Id}");
    var listed = await GetAsync<List<NewFeatureRowDto>>("/api/refinements/new");

    Assert.Equal(HttpStatusCode.OK, added.StatusCode);
    Assert.DoesNotContain("Pipes freeze", json);
    // REQ-037 AC14: no name until the idea is accepted; the list shows the first message meanwhile.
    Assert.Equal(("", "", "Not in Jira yet", true, ""), (view.Ticket.Key, view.Ticket.Summary, view.Ticket.JiraStatus, view.Refinement!.NewFeature, view.Refinement.FeatureName));
    Assert.Equal(("File notes.md", 21), (view.Refinement.Context[0].Label, view.Refinement.Context[0].Characters));
    Assert.Contains(listed, f => f.Id == refinement.Id && f.Summary == "Keep pipes from freezing.");
  }

  [Fact]
  public async Task NewFeature_WhenTheIdeaIsAcceptedAndTheDraftRenamesIt_ShouldShowTheName()
  {
    var started = await SendAsync(HttpMethod.Post, "/api/refinements/new", new { idea = "Keep pipes from freezing." });
    var refinement = (await started.Content.ReadFromJsonAsync<RefinementDto>(WebApiSteps.Json))!;
    while (refinement.Step != RefinementStep.Done)
    {
      var replied = await SendAsync(HttpMethod.Post, $"/api/refinements/{refinement.Id}/reply", new { answer = refinement.Suggestion });
      refinement = (await replied.Content.ReadFromJsonAsync<ReplyResponse>(WebApiSteps.Json))!.Refinement;
    }

    var named = refinement.FeatureName;
    var subTasks = refinement.SubTasks.Select(t => new { summary = t.Summary, description = t.Description });
    var renamed = await SendAsync(HttpMethod.Put, $"/api/refinements/{refinement.Id}/draft", new { spec = refinement.Spec, subTasks, name = "Frost guard" });
    var refused = await SendAsync(HttpMethod.Put, $"/api/refinements/{refinement.Id}/draft", new { spec = refinement.Spec, subTasks, name = " " });

    Assert.Equal("Keep pipes from freezing", named);
    Assert.Equal("Frost guard", (await renamed.Content.ReadFromJsonAsync<RefinementDto>(WebApiSteps.Json))!.FeatureName);
    Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
  }

  [Fact]
  public async Task NewFeature_WhenTheDraftChoosesAnIssueType_ShouldOfferTheTypesAndKeepTheChoice()
  {
    // REQ-jby9 AC4: the demo Jira offers Story, Bug and Task.
    var started = await SendAsync(HttpMethod.Post, "/api/refinements/new", new { idea = "Keep pipes from freezing." });
    var refinement = (await started.Content.ReadFromJsonAsync<RefinementDto>(WebApiSteps.Json))!;
    while (refinement.Step != RefinementStep.Done)
    {
      var replied = await SendAsync(HttpMethod.Post, $"/api/refinements/{refinement.Id}/reply", new { answer = refinement.Suggestion });
      refinement = (await replied.Content.ReadFromJsonAsync<ReplyResponse>(WebApiSteps.Json))!.Refinement;
    }

    var subTasks = refinement.SubTasks.Select(t => new { summary = t.Summary, description = t.Description });
    var chosen = await SendAsync(HttpMethod.Put, $"/api/refinements/{refinement.Id}/draft", new { spec = refinement.Spec, subTasks, issueType = "Bug" });
    var refused = await SendAsync(HttpMethod.Put, $"/api/refinements/{refinement.Id}/draft", new { spec = refinement.Spec, subTasks, issueType = "Epic" });
    var view = await GetAsync<RefinementViewDto>($"/api/refinements/new/{refinement.Id}");

    Assert.Equal("Bug", (await chosen.Content.ReadFromJsonAsync<RefinementDto>(WebApiSteps.Json))!.FeatureIssueType);
    Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
    Assert.Equal(("Story, Bug, Task", "Bug"), (string.Join(", ", view.FeatureIssueTypes!), view.Refinement!.FeatureIssueType));
  }

  [Fact]
  public async Task Context_WhenRefusedOrRemoved_ShouldAnswerConflictThenOk()
  {
    var started = await SendAsync(HttpMethod.Post, "/api/refinements/ACME-105/start");
    var refinement = (await started.Content.ReadFromJsonAsync<RefinementDto>(WebApiSteps.Json))!;

    var refused = await SendAsync(HttpMethod.Post, $"/api/refinements/{refinement.Id}/context", new { kind = "JiraIssue", reference = "ACME-999" });
    await SendAsync(HttpMethod.Post, $"/api/refinements/{refinement.Id}/context", new { kind = "GitHubIssue", reference = "acme/thermostat-app#12" });
    var removed = await SendAsync(HttpMethod.Delete, $"/api/refinements/{refinement.Id}/context?kind=GitHubIssue&reference={Uri.EscapeDataString("acme/thermostat-app#12")}");

    Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
    Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
    Assert.Empty((await removed.Content.ReadFromJsonAsync<RefinementDto>(WebApiSteps.Json))!.Context);
  }

  [Fact]
  public async Task Context_WhenAPdfIsSentInBase64_ShouldAddItsText()
  {
    var started = await SendAsync(HttpMethod.Post, "/api/refinements/ACME-106/start");
    var refinement = (await started.Content.ReadFromJsonAsync<RefinementDto>(WebApiSteps.Json))!;
    var data = Convert.ToBase64String(TestDocuments.Pdf("Scan the code every night"));

    var added = await SendAsync(HttpMethod.Post, $"/api/refinements/{refinement.Id}/context", new { kind = "File", reference = "scan-plan.pdf", data });
    var broken = await SendAsync(HttpMethod.Post, $"/api/refinements/{refinement.Id}/context", new { kind = "File", reference = "x.pdf", data = "%%%" });

    Assert.Equal(HttpStatusCode.OK, added.StatusCode);
    Assert.Equal("File scan-plan.pdf", (await added.Content.ReadFromJsonAsync<RefinementDto>(WebApiSteps.Json))!.Context.Single().Label);
    Assert.Equal(HttpStatusCode.Conflict, broken.StatusCode);
  }

  [Fact]
  public async Task Reply_WhenFilesAreAttached_ShouldAddThemWithTheAnswerAndRefuseABrokenOne()
  {
    var started = await SendAsync(HttpMethod.Post, "/api/refinements/ACME-107/start");
    var refinement = (await started.Content.ReadFromJsonAsync<RefinementDto>(WebApiSteps.Json))!;
    var data = Convert.ToBase64String(TestDocuments.Pdf("Lock after 30 seconds"));

    var broken = await SendAsync(HttpMethod.Post, $"/api/refinements/{refinement.Id}/reply", new { answer = refinement.Suggestion, files = new[] { new { name = "x.pdf", data = "%%%" } } });
    var replied = await SendAsync(HttpMethod.Post, $"/api/refinements/{refinement.Id}/reply",
      new { answer = refinement.Suggestion, files = new object[] { new { name = "notes.md", content = "Keep it short." }, new { name = "lock.pdf", data } } });

    Assert.Equal(HttpStatusCode.Conflict, broken.StatusCode);
    var reply = (await replied.Content.ReadFromJsonAsync<ReplyResponse>(WebApiSteps.Json))!;
    Assert.True(reply.Accepted, reply.Problem);
    Assert.Equal(["File notes.md", "File lock.pdf"], reply.Refinement.Context.Select(c => c.Label));
  }

  [Fact]
  public async Task NewFeatureView_WhenTheIdIsATicketsRefinement_ShouldBeNotFound()
  {
    var started = await SendAsync(HttpMethod.Post, "/api/refinements/ACME-104/start");
    var refinement = (await started.Content.ReadFromJsonAsync<RefinementDto>(WebApiSteps.Json))!;

    var response = await app.CreateClient().GetAsync($"/api/refinements/new/{refinement.Id}");

    Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
  }

  private async Task<T> GetAsync<T>(string path) => (await app.CreateClient().GetFromJsonAsync<T>(path, WebApiSteps.Json))!;

  private Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body = null)
  {
    var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body, options: WebApiSteps.Json) };
    request.Headers.Add(FactoryApi.RequestHeader, "1");
    return app.CreateClient().SendAsync(request);
  }
}

/// <summary>REQ-019 AC4: a broken factory/ is a refusal with its problems, not a server error.</summary>
public sealed class BrokenConfigurationApiTests : IDisposable
{
  private readonly FactoryConfigCopy _copy = new();
  private readonly DemoApp _app;

  public BrokenConfigurationApiTests()
  {
    _copy.BreakFirstZoneTier();
    _app = new DemoApp { ConfigDirectory = _copy.Directory };
  }

  [Fact]
  public async Task Planner_WhenTheConfigurationIsInvalid_ShouldBeAConflictListingTheProblem()
  {
    var response = await _app.CreateClient().GetAsync("/api/runs/planner");

    Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    Assert.Contains("risk-zones.yaml", await response.Content.ReadAsStringAsync());
  }

  public void Dispose()
  {
    _app.Dispose();
    _copy.Dispose();
  }
}
