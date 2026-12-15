using Factory.Connectors.Fakes;
using Factory.Core.Domain;
using Factory.Core.Ports;
using Factory.Core.Refinement;
using Factory.Core.Runs;
using Factory.Executors.Fake;
using Factory.Persistence;
using Factory.Tests.Support;
using Factory.Web.Api;
using Factory.Web.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Factory.Tests.Web;

/// <summary>REQ-038 AC10, ADR-xj9m: <c>Factory:Scenarios:Hidden=false</c> turns the hidden scenarios off.</summary>
public sealed class HiddenScenariosOffTests : IDisposable
{
  private readonly DemoApp _app = new()
  {
    Settings = { ["Factory:Scenarios:Hidden"] = "false", ["Factory:Scenarios:AutoCheck"] = "true" },
  };

  public void Dispose() => _app.Dispose();

  private RefinementService Service => _app.Services.GetRequiredService<RefinementService>();

  private async Task<Refinement> DraftAsync()
  {
    var refinement = await Service.StartAsync("ACME-101", "dev");
    while (refinement.Step != RefinementStep.Done)
    {
      (refinement, _) = await Service.ReplyAsync(refinement.Id, refinement.Suggestion);
    }

    return refinement;
  }

  [Fact]
  public void Hidden_WhenNotSet_ShouldBeOff() => Assert.False(new Factory.Core.ScenarioOptions().Hidden);

  [Fact]
  public async Task ReplyAsync_WhenHiddenScenariosAreOff_ShouldDraftWithoutHiddenScenarios()
  {
    var draft = await DraftAsync();

    Assert.Empty(draft.HiddenScenarios);
    Assert.All(draft.Answers.Rules, rule => Assert.Empty(rule.Hidden));
    Assert.DoesNotContain(RefinementDraft.DefinitionOfReady(draft), c => ScenarioChecks.Labels.Contains(c.Label));
  }

  [Fact]
  public async Task SetHiddenAsync_WhenHiddenScenariosAreOff_ShouldRefuseToHide()
  {
    var draft = await DraftAsync();

    var refused = await Assert.ThrowsAsync<RefinementRefusedException>(() => Service.SetHiddenAsync(draft.Id, 0, 0, true));

    Assert.Equal(RefinementDraft.HiddenOff, refused.Message);
  }

  [Fact]
  public async Task CheckScenariosAsync_WhenHiddenScenariosAreOff_ShouldRefuse()
  {
    var draft = await DraftAsync();

    var refused = await Assert.ThrowsAsync<RefinementRefusedException>(() => Service.CheckScenariosAsync(draft.Id, "dev"));

    Assert.Equal(RefinementDraft.HiddenOff, refused.Message);
  }

  [Fact]
  public void Enabled_WhenHiddenScenariosAreOff_ShouldNotCheckOnItsOwn()
  {
    Assert.False(_app.Services.GetRequiredService<AutomaticScenarioChecks>().Enabled);
  }

  [Fact]
  public async Task ApproveAsync_WhenADraftStillHasHiddenScenarios_ShouldShowThemAndApprove()
  {
    var draft = await DraftAsync();
    await using (var db = await _app.Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync())
    {
      // A draft built while hidden scenarios were on.
      var stored = await db.Refinements.SingleAsync(r => r.Id == draft.Id);
      RefinementDraft.SetHidden(stored, await db.Tickets.SingleAsync(t => t.Key == "ACME-101"), 0, stored.Answers.Rules[0].Examples.Count - 1, true);
      await db.SaveChangesAsync();
      Assert.NotEmpty(stored.HiddenScenarios);
    }

    var approved = await Service.ApproveAsync(draft.Id, "dev");

    Assert.Equal(RefinementState.Approved, approved.State);
    Assert.Empty(approved.HiddenScenarios);
  }

  [Fact]
  public async Task TickAsync_WhenHiddenScenariosAreOff_ShouldOpenAPullRequestWithoutTheScenarioCommit()
  {
    var draft = await DraftAsync();
    await Service.ApproveAsync(draft.Id, "dev");
    await PlanSteps.ApprovePlanAsync(_app.Services, "ACME-101");
    var planning = _app.Services.GetRequiredService<RunPlanningService>();
    await planning.PlanAsync(new PlanRequest(["ACME-101"], "implement-ticket", ["v2"], FakeExecutor.ExecutorName, await planning.TonightAsync(), "dev", _app.Time.GetUtcNow()));

    await _app.Services.GetRequiredService<NightRunner>().TickAsync();

    await using var db = await _app.Services.GetRequiredService<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync();
    var run = await db.Runs.Include(r => r.Result).SingleAsync();
    Assert.Equal(RunStatus.Succeeded, run.Status);
    Assert.NotNull(run.Result!.PullRequestId);
    Assert.Equal(0, run.Result.ScenariosTotal ?? 0);
    var bitbucket = Assert.IsType<InMemoryBitbucket>(_app.Services.GetRequiredService<ISourceControl>());
    Assert.Null(bitbucket.FilesOf(run.Result.Branch!));
  }

  [Theory]
  [InlineData(true, "fail-to-pass")]
  [InlineData(false, "pass-to-pass")]
  public void HiddenOffNote_WhenARunTypeAsksForHiddenScenarios_ShouldSayTheTestsAloneGraded(bool failToPass, string named)
  {
    var note = NightRunner.HiddenOffNote(failToPass);

    Assert.Contains(named, note);
    Assert.Contains("the tests alone graded the run", note);
  }

  [Fact]
  public void WithHiddenOff_WhenTheCheckIsMissing_ShouldDropItFromTheDefinitionOfReady()
  {
    var checks = RefinementDraft.WithHiddenOff([new ReadyCheck("At least one rule", true), new ReadyCheck(ScenarioChecks.Checked, false), new ReadyCheck(RefinementDraft.KeepsVisibleExample, false)]);

    Assert.Equal([new ReadyCheck("At least one rule", true), new ReadyCheck(RefinementDraft.KeepsVisibleExample, true)], checks);
  }
}
