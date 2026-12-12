using System.Net;
using System.Net.Http.Json;
using Factory.Core.Audit;
using Factory.Core.Planning;
using Factory.Tests.Acceptance.Steps;
using Factory.Tests.Support;
using Factory.Web.Api;
using Factory.Web.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Factory.Tests.Web;

/// <summary>REQ-034 AC12, ADR-0072: a plan write shows its step, can be cancelled, and outlives the page that started it.</summary>
public sealed class PlanWritingsTests : IDisposable
{
  private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);
  private readonly GatedPlanningAgent _agent = new();
  private readonly DemoHarness _demo;

  public PlanWritingsTests() =>
    _demo = new DemoHarness(new DemoApp { ExtraServices = s => s.AddSingleton<IPlanningAgent>(_agent) });

  public void Dispose() => _demo.Dispose();

  private PlanningService Service => _demo.Service<PlanningService>();

  private PlanWritings Writings => _demo.Service<PlanWritings>();

  [Fact]
  public async Task WriteAsync_WhileTheAgentWorks_ShouldReportEachStepThenNone()
  {
    await _demo.ApproveSpecAsync("ACME-101");

    var write = Service.WriteAsync("ACME-101", DemoHarness.User);
    await _agent.StepStartedAsync();
    var research = Writings.Of("ACME-101");
    _agent.Continue();
    await _agent.StepStartedAsync();
    var plan = Writings.Of("ACME-101");
    _agent.Continue();
    await write.WaitAsync(Patience);

    Assert.Equal(new PlanWritingState(PlanWritingStep.Research, FixedTimeProvider.DefaultNow, DemoHarness.User, false), research);
    Assert.Equal(PlanWritingStep.Plan, plan?.Step);
    Assert.Null(Writings.Of("ACME-101"));
    Assert.Null(Writings.FailureOf("ACME-101"));
  }

  [Fact]
  public async Task Cancel_WhileResearching_ShouldRefuseTheWriteLeaveNoPlanAndAuditIt()
  {
    await _demo.ApproveSpecAsync("ACME-101");
    var write = Service.WriteAsync("ACME-101", DemoHarness.User);
    await _agent.StepStartedAsync();

    Assert.True(Writings.Cancel("ACME-101"));

    var refused = await Assert.ThrowsAsync<PlanRefusedException>(() => write.WaitAsync(Patience));
    Assert.Equal("Writing the plan was cancelled; no plan was written.", refused.Message);
    Assert.Null((await Service.FindAsync("ACME-101"))!.Plan);
    Assert.Null(Writings.Of("ACME-101"));
    Assert.Null(Writings.FailureOf("ACME-101"));
    var audit = await _demo.Service<IAuditLog>().ListAsync(50);
    Assert.Contains(audit, e => e.Action == "plan.cancel" && e.Target == "ACME-101" && e.Actor == DemoHarness.User);
  }

  [Fact]
  public async Task Cancel_WhileWritingAgain_ShouldKeepTheDraftAsItWas()
  {
    await _demo.ApproveSpecAsync("ACME-101");
    var first = Service.WriteAsync("ACME-101", DemoHarness.User);
    await _agent.RunThroughAsync();
    var draft = await first.WaitAsync(Patience);

    var again = Service.WriteAsync("ACME-101", DemoHarness.User, again: true);
    await _agent.StepStartedAsync();
    _agent.Continue();
    await _agent.StepStartedAsync();
    Assert.True(Writings.Of("ACME-101")!.Again);
    Writings.Cancel("ACME-101");

    var refused = await Assert.ThrowsAsync<PlanRefusedException>(() => again.WaitAsync(Patience));
    Assert.Equal("Writing the plan again was cancelled; the draft is unchanged.", refused.Message);
    var kept = (await Service.FindAsync("ACME-101"))!.Plan!;
    Assert.Equal((draft.Id, draft.Tasks.Count, draft.CreatedAt), (kept.Id, kept.Tasks.Count, kept.CreatedAt));
  }

  [Fact]
  public async Task WriteAsync_WhenTheAgentFails_ShouldKeepTheReasonUntilTheNextWrite()
  {
    await _demo.ApproveSpecAsync("ACME-101");
    _agent.ResearchFailure = new HttpRequestException("model overloaded");
    var failing = Service.WriteAsync("ACME-101", DemoHarness.User);
    await _agent.StepStartedAsync();
    _agent.Continue();
    await Assert.ThrowsAsync<HttpRequestException>(() => failing.WaitAsync(Patience));

    Assert.Equal("The planning agent stopped with an error; the backend log has the details. Write the plan again to retry.", Writings.FailureOf("ACME-101"));

    _agent.ResearchFailure = null;
    var retry = Service.WriteAsync("ACME-101", DemoHarness.User);
    await _agent.StepStartedAsync();
    Assert.Null(Writings.FailureOf("ACME-101"));
    _agent.Continue();
    await _agent.StepStartedAsync();
    _agent.Continue();
    await retry.WaitAsync(Patience);
  }

  [Fact]
  public void Cancel_WhenNoPlanIsBeingWritten_ShouldBeFalse() => Assert.False(Writings.Cancel("ACME-101"));

  [Fact]
  public async Task Begin_WhenTheStepChanges_ShouldAnnounceThePlansArea()
  {
    var feed = new ChangeFeed();
    var writings = new PlanWritings(feed, new FixedTimeProvider());
    using var subscription = feed.Subscribe();
    await using var reader = subscription.ReadAllAsync().GetAsyncEnumerator();

    using (var writing = writings.Begin("ACME-101", "dev", again: false, CancellationToken.None))
    {
      Assert.True(await reader.MoveNextAsync().AsTask().WaitAsync(Patience));
      Assert.Equal(["plans"], reader.Current);
      writing.Step(PlanWritingStep.Research);
      Assert.True(await reader.MoveNextAsync().AsTask().WaitAsync(Patience));
      Assert.Equal(["plans"], reader.Current);
    }

    Assert.True(await reader.MoveNextAsync().AsTask().WaitAsync(Patience));
    Assert.Equal(["plans"], reader.Current);
  }

  [Fact]
  public void Begin_WhenTheTicketIsAlreadyBeingWritten_ShouldFollowNoStepOfItsOwnAndShareTheCancel()
  {
    var writings = new PlanWritings(new ChangeFeed(), new FixedTimeProvider());
    using var first = writings.Begin("ACME-101", "dev", again: false, CancellationToken.None);
    first.Step(PlanWritingStep.Plan);

    using (var second = writings.Begin("ACME-101", "dev", again: true, CancellationToken.None))
    {
      second.Step(PlanWritingStep.Research);
      Assert.Equal((PlanWritingStep.Plan, false), (writings.Of("ACME-101")!.Step, writings.Of("ACME-101")!.Again));
      writings.Cancel("ACME-101");
      Assert.True(second.Token.IsCancellationRequested);
    }

    Assert.NotNull(writings.Of("ACME-101"));
  }

  [Fact]
  public async Task PlanView_WhileThePlanIsWritten_ShouldCarryTheStepAndCancelThroughTheApi()
  {
    await _demo.ApproveSpecAsync("ACME-101");
    var write = SendAsync(HttpMethod.Post, "/api/plans/ACME-101/write");
    await _agent.StepStartedAsync();

    var view = await GetAsync<PlanViewDto>("/api/plans/ACME-101");
    Assert.Equal((PlanWritingStep.Research, DemoHarness.User, false), (view.Writing!.Step, view.Writing.StartedBy, view.Writing.Again));
    Assert.Null(view.Plan);

    var cancel = await SendAsync(HttpMethod.Post, "/api/plans/ACME-101/write/cancel");
    Assert.Equal(HttpStatusCode.NoContent, cancel.StatusCode);
    var refused = await write.WaitAsync(Patience);
    Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
    Assert.Contains("Writing the plan was cancelled; no plan was written.", await refused.Content.ReadAsStringAsync());
    Assert.Null((await GetAsync<PlanViewDto>("/api/plans/ACME-101")).Writing);
    Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(HttpMethod.Post, "/api/plans/ACME-101/write/cancel")).StatusCode);
  }

  [Fact]
  public async Task Write_WhenThePageThatStartedItCloses_ShouldStillWriteThePlan()
  {
    await _demo.ApproveSpecAsync("ACME-101");
    using var closed = new CancellationTokenSource();
    var write = SendAsync(HttpMethod.Post, "/api/plans/ACME-101/write", closed.Token);
    await _agent.StepStartedAsync();

    await closed.CancelAsync();
    _agent.Continue();
    await _agent.StepStartedAsync();
    _agent.Continue();

    // Waits for the write in progress (one write at a time), then returns the draft it saved.
    var plan = await Service.WriteAsync("ACME-101", DemoHarness.User).WaitAsync(Patience);
    Assert.Equal(2, plan.Tasks.Count);
    Assert.Contains(await _demo.Service<IAuditLog>().ListAsync(50), e => e.Action == "plan.write" && e.Target == "ACME-101");
    await Assert.ThrowsAnyAsync<OperationCanceledException>(() => write);
  }

  private async Task<T> GetAsync<T>(string path) => (await _demo.App.CreateClient().GetFromJsonAsync<T>(path, WebApiSteps.Json))!;

  private Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, CancellationToken ct = default)
  {
    var request = new HttpRequestMessage(method, path);
    request.Headers.Add(FactoryApi.RequestHeader, "1");
    return _demo.App.CreateClient().SendAsync(request, ct);
  }
}
