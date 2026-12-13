using System.Net;
using System.Net.Http.Json;
using Factory.Core.Domain;
using Factory.Core.Refinement;
using Factory.Core.Verification;
using Factory.Tests.Acceptance.Steps;
using Factory.Tests.Support;
using Factory.Web.Api;
using Factory.Web.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Factory.Tests.Web;

/// <summary>
/// REQ-002 AC35 (ADR-mj3n): the check against today's code reports its step, can be cancelled, outlives the page,
/// keeps why it failed, and starts on its own once per version of the hidden scenarios.
/// </summary>
public sealed class AutomaticScenarioChecksTests : IDisposable
{
  private readonly IScenarioBaseline _baseline;
  private readonly DemoApp _app;

  public AutomaticScenarioChecksTests() : this(new GatedScenarioBaseline())
  {
  }

  private AutomaticScenarioChecksTests(IScenarioBaseline baseline)
  {
    _baseline = baseline;
    _app = new DemoApp
    {
      // The background loop waits an hour; the tests start each pass with ScanAsync.
      Settings = { ["Factory:Scenarios:AutoCheck"] = "true", ["Factory:Scenarios:AutoCheckQuietSeconds"] = "3600" },
      ExtraServices = s => s.AddSingleton(_baseline),
    };
  }

  public void Dispose()
  {
    (_baseline as GatedScenarioBaseline)?.Release.TrySetResult();
    _app.Dispose();
  }

  private GatedScenarioBaseline Gate => (GatedScenarioBaseline)_baseline;

  private RefinementService Service => _app.Services.GetRequiredService<RefinementService>();

  private ScenarioCheckRuns Runs => _app.Services.GetRequiredService<ScenarioCheckRuns>();

  private AutomaticScenarioChecks Automatic => _app.Services.GetRequiredService<AutomaticScenarioChecks>();

  private async Task<Refinement> DraftAsync(string key = "ACME-101")
  {
    var refinement = await Service.StartAsync(key, "dev");
    while (refinement.Step != RefinementStep.Done)
    {
      (refinement, _) = await Service.ReplyAsync(refinement.Id, refinement.Suggestion);
    }

    return refinement;
  }

  [Fact]
  public async Task CheckScenariosAsync_WhenTheScenariosRun_ShouldReportStepTwoWithTheCommit()
  {
    var draft = await DraftAsync();

    var check = Service.CheckScenariosAsync(draft.Id, "dev");
    await Gate.Started.Task;
    var running = Runs.Of(draft.Id)!;
    Gate.Release.SetResult();
    await check;

    Assert.Equal((ScenarioCheckStep.Scenarios, false, "dev"), (running.Step, running.Automatic, running.StartedBy));
    Assert.False(string.IsNullOrEmpty(running.Commit));
    Assert.Null(Runs.Of(draft.Id));
  }

  [Fact]
  public async Task CheckScenariosAsync_WhenCancelled_ShouldStoreNothing()
  {
    var draft = await DraftAsync();
    var check = Service.CheckScenariosAsync(draft.Id, "dev");
    await Gate.Started.Task;

    Runs.Cancel(draft.Id);

    var refused = await Assert.ThrowsAsync<RefinementRefusedException>(() => check);
    Assert.Equal("The check was cancelled; nothing was stored.", refused.Message);
    Assert.Null((await Service.FindByIdAsync(draft.Id))!.ScenarioCheck);
    Assert.Equal((null, null), (Runs.Of(draft.Id), Runs.FailureOf(draft.Id)));
  }

  [Fact]
  public async Task CheckScenariosAsync_WhenACheckOfTheDraftRuns_ShouldRefuseASecond()
  {
    var draft = await DraftAsync();
    var check = Service.CheckScenariosAsync(draft.Id, "dev");
    await Gate.Started.Task;

    var refused = await Assert.ThrowsAsync<RefinementRefusedException>(() => Service.CheckScenariosAsync(draft.Id, "dev"));

    Assert.StartsWith("The hidden scenarios are already being checked", refused.Message);
    Gate.Release.SetResult();
    await check;
  }

  [Fact]
  public async Task SendBackAsync_WhenACheckRuns_ShouldCancelIt()
  {
    var draft = await DraftAsync();
    var check = Service.CheckScenariosAsync(draft.Id, "dev");
    await Gate.Started.Task;

    await Service.SendBackAsync(draft.Id, "The second rule is wrong", "dev");

    await Assert.ThrowsAsync<RefinementRefusedException>(() => check);
    Assert.Null((await Service.FindByIdAsync(draft.Id))!.ScenarioCheck);
  }

  [Fact]
  public async Task ScanAsync_WhenADraftHasNoCurrentCheck_ShouldCheckItOnceAsTheFactory()
  {
    var draft = await DraftAsync();
    Gate.Release.SetResult();

    var first = await Automatic.ScanAsync();
    await Task.WhenAll(first);
    var second = await Automatic.ScanAsync();

    _ = Assert.Single(first);
    Assert.Empty(second);
    Assert.NotNull((await Service.FindByIdAsync(draft.Id))!.ScenarioCheck);
  }

  [Fact]
  public async Task ScanAsync_WhenTheCheckWasCancelled_ShouldNotRepeatItForTheSameScenarios()
  {
    var draft = await DraftAsync();
    var first = await Automatic.ScanAsync();
    await Gate.Started.Task;
    Runs.Cancel(draft.Id);
    await Task.WhenAll(first);

    var second = await Automatic.ScanAsync();

    Assert.Empty(second);
    Assert.Null((await Service.FindByIdAsync(draft.Id))!.ScenarioCheck);
  }

  [Fact]
  public async Task ScanAsync_WhenTheHiddenScenariosChangedDuringACheck_ShouldCancelItAndCheckTheNewOnesNext()
  {
    var draft = await DraftAsync();
    var first = await Automatic.ScanAsync();
    await Gate.Started.Task;
    await Service.SetHiddenAsync(draft.Id, 0, draft.Answers.Rules[0].Hidden[0], hidden: false);

    var cancelling = await Automatic.ScanAsync();
    await Task.WhenAll(first);
    Gate.Release.SetResult();
    var next = await Automatic.ScanAsync();
    await Task.WhenAll(next);

    Assert.Empty(cancelling);
    _ = Assert.Single(next);
    Assert.True(ScenarioChecks.Current((await Service.FindByIdAsync(draft.Id))!) is not null);
  }

  [Fact]
  public async Task ScanAsync_WhenTheCheckFails_ShouldKeepWhyAndNotRepeatIt()
  {
    using var tests = new AutomaticScenarioChecksTests(new ThrowingScenarioBaseline());
    var draft = await tests.DraftAsync();

    await Task.WhenAll(await tests.Automatic.ScanAsync());
    var again = await tests.Automatic.ScanAsync();

    Assert.Empty(again);
    Assert.Equal("The check stopped with an error; the backend log has the details. Check again to retry.", tests.Runs.FailureOf(draft.Id));
  }

  [Fact]
  public async Task GetRefinement_WhenACheckRuns_ShouldCarryItsStepAndTheAutomaticCheck()
  {
    var draft = await DraftAsync();
    var check = Service.CheckScenariosAsync(draft.Id, "dev");
    await Gate.Started.Task;

    var view = (await _app.CreateClient().GetFromJsonAsync<RefinementViewDto>("/api/refinements/ACME-101", WebApiSteps.Json))!;

    Gate.Release.SetResult();
    await check;
    Assert.Equal((ScenarioCheckStep.Scenarios, true), (view.Refinement!.Checking!.Step, view.Refinement.AutoCheck));
  }

  [Fact]
  public async Task CancelEndpoint_WhenNoCheckRuns_ShouldBeAConflict()
  {
    var draft = await DraftAsync();
    using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/refinements/{draft.Id}/scenario-check/cancel");
    request.Headers.Add(FactoryApi.RequestHeader, "1");

    var response = await _app.CreateClient().SendAsync(request);

    Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
  }
}
