using System.Net;
using System.Net.Http.Json;
using Factory.Core.Domain;
using Factory.Tests.Acceptance.Steps;
using Factory.Tests.Support;
using Factory.Web.Api;
using Factory.Web.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Factory.Tests.Web;

/// <summary>REQ-034, REQ-019: the plan API in demo mode.</summary>
public sealed class PlanApiTests : IDisposable
{
  private readonly DemoHarness _demo = new();

  public void Dispose() => _demo.Dispose();

  [Fact]
  public async Task PlanView_WhenTheSpecIsNotApproved_ShouldSaySoWithoutAPlan()
  {
    var view = await GetAsync<PlanViewDto>("/api/plans/ACME-103");

    Assert.Equal((false, null), (view.SpecApproved, view.Plan));
  }

  [Fact]
  public async Task PlanView_WhenTheTicketIsUnknown_ShouldBeNotFound() =>
    Assert.Equal(HttpStatusCode.NotFound, (await _demo.App.CreateClient().GetAsync("/api/plans/ACME-999")).StatusCode);

  [Fact]
  public async Task Plan_WhenWrittenSplitAndApprovedThroughTheApi_ShouldPassTheChecksAndBeListed()
  {
    await _demo.ApproveSpecAsync("ACME-104");

    var written = await ReadAsync<PlanDto>(await SendAsync(HttpMethod.Post, "/api/plans/ACME-104/write"));
    Assert.False(written.Checks.Single(c => c.Number == 3).Met);
    Assert.Equal(RiskTier.High, Assert.Single(written.Tasks).Risk);

    var refused = await SendAsync(HttpMethod.Post, $"/api/plans/{written.Id}/approve");
    Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
    Assert.Contains("3. Each task fits one context window and one commit", await refused.Content.ReadAsStringAsync());

    var split = await ReadAsync<PlanDto>(await SendAsync(HttpMethod.Post, $"/api/plans/{written.Id}/tasks/1/split"));
    Assert.All(split.Checks, c => Assert.True(c.Met));

    // Approving starts the plan's run (REQ-003 AC1, ADR-0051).
    var started = await ReadAsync<PlanStartDto>(await SendAsync(HttpMethod.Post, $"/api/plans/{written.Id}/approve"));
    var approved = started.Plan;
    Assert.Equal((PlanState.Approved, DemoHarness.User), (approved.State, approved.ApprovedBy));
    Assert.Empty(started.Problems);
    Assert.Equal(("implement-ticket", "ACME-104"), (approved.Run!.RunType, approved.Run.TicketKey));

    var row = Assert.Single(await GetAsync<List<PlanRowDto>>("/api/plans"));
    Assert.Equal(("ACME-104", PlanState.Approved, 5, 5), (row.TicketKey, row.State, row.ChecksMet, row.Checks));
    var planner = await GetAsync<PlannerDto>("/api/runs/planner");
    Assert.Equal("ACME-104", Assert.Single(planner.ApprovedPlans).Key);
  }

  // REQ-034 AC12: a write in progress is not lost when its page is left; the list says it is being written.
  [Fact]
  public async Task PlanList_WhenAPlanIsBeingWritten_ShouldShowItsStep()
  {
    await _demo.ApproveSpecAsync("ACME-104");
    using var writing = _demo.App.Services.GetRequiredService<PlanWritings>().Begin("ACME-104", DemoHarness.User, again: false, CancellationToken.None);
    writing.Step(PlanWritingStep.Research);

    var row = Assert.Single(await GetAsync<List<PlanRowDto>>("/api/plans"));

    Assert.Equal(("ACME-104", (PlanState?)null, PlanWritingStep.Research), (row.TicketKey, row.State, row.Writing?.Step));
  }

  [Fact]
  public async Task Plan_WhenATasksFileIsInARiskZone_ShouldNameTheFileAndTheZonesReason()
  {
    await _demo.ApproveSpecAsync("ACME-101");

    var written = await ReadAsync<PlanDto>(await SendAsync(HttpMethod.Post, "/api/plans/ACME-101/write"));

    // REQ-034 AC13: Thermostat.cs is production code (medium); the test file is only low.
    var task = written.Tasks[0];
    Assert.Equal((RiskTier.Medium, "src/Acme.Thermostat/Thermostat.cs", "Production code."), (task.Risk, task.RiskFile, task.RiskReason));
  }

  [Fact]
  public async Task Edit_WhenSentThroughTheApi_ShouldSaveTheDraft()
  {
    await _demo.ApproveSpecAsync("ACME-101");
    var written = await ReadAsync<PlanDto>(await SendAsync(HttpMethod.Post, "/api/plans/ACME-101/write"));
    var tasks = written.Tasks.Select(t => new PlanTaskDraft(t.Title, t.Files, t.Rules, t.Check, t.Size)).Take(1).ToList();

    var again = await ReadAsync<PlanDto>(await SendAsync(HttpMethod.Post, "/api/plans/ACME-101/write?again=true"));
    Assert.Equal(written.Id, again.Id);

    var edited = await ReadAsync<PlanDto>(await SendAsync(HttpMethod.Put, $"/api/plans/{written.Id}", new PlanEditRequest(tasks, "r", "b", "o", [])));

    Assert.Single(edited.Tasks);
    Assert.Equal(["Rule 2 \"The set target applies by day\" has no task"], edited.Checks.Single(c => c.Number == 1).Problems);
  }

  private async Task<T> GetAsync<T>(string path) => (await _demo.App.CreateClient().GetFromJsonAsync<T>(path, WebApiSteps.Json))!;

  private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
  {
    Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
    return (await response.Content.ReadFromJsonAsync<T>(WebApiSteps.Json))!;
  }

  private Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body = null)
  {
    var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body, options: WebApiSteps.Json) };
    request.Headers.Add(FactoryApi.RequestHeader, "1");
    return _demo.App.CreateClient().SendAsync(request);
  }
}
