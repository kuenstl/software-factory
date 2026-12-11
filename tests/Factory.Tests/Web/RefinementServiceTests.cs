using Factory.Core.Domain;
using Factory.Core.Ports;
using Factory.Core.Refinement;
using Factory.Executors.Fake;
using Factory.Tests.Support;
using Factory.Web.Api;
using Factory.Web.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Factory.Tests.Web;

/// <summary>REQ-002: the refinement service refuses edits that would break the conversation or the approval.</summary>
public sealed class RefinementServiceTests : IDisposable
{
  private readonly DemoHarness _app = new();

  public void Dispose() => _app.Dispose();

  private RefinementService Service => _app.Service<RefinementService>();

  private async Task<Refinement> DraftAsync(string key)
  {
    var refinement = await Service.StartAsync(key, DemoHarness.User);
    while (refinement.Step != RefinementStep.Done)
    {
      (refinement, _) = await Service.ReplyAsync(refinement.Id, refinement.Suggestion);
    }

    return refinement;
  }

  [Fact]
  public async Task StartAsync_WhenARefinementIsRunning_ShouldReturnIt()
  {
    var first = await Service.StartAsync("ACME-101", DemoHarness.User);

    var second = await Service.StartAsync("ACME-101", DemoHarness.User);

    Assert.Equal(first.Id, second.Id);
  }

  [Fact]
  public async Task UpdateDraftAsync_WhenStillGrilling_ShouldRefuse()
  {
    var refinement = await Service.StartAsync("ACME-101", DemoHarness.User);

    var refused = await Assert.ThrowsAsync<RefinementRefusedException>(() => Service.UpdateDraftAsync(refinement.Id, "spec", []));

    Assert.Equal("Only a draft can be edited.", refused.Message);
  }

  [Fact]
  public async Task SetHiddenAsync_WhenAnExampleIsShown_ShouldSaveTheFeatureFiles()
  {
    var draft = await DraftAsync("ACME-101");

    await Service.SetHiddenAsync(draft.Id, 0, 1, false);

    var stored = (await Service.FindByIdAsync(draft.Id))!;
    Assert.Empty(stored.Answers.Rules[0].Hidden);
    Assert.DoesNotContain(stored.HiddenScenarios, h => h.Content.Contains("05:59", StringComparison.Ordinal));
    Assert.Contains("When it is 05:59", stored.VisibleScenarios[0].Content);
  }

  [Fact]
  public async Task SetHiddenAsync_WhenStillGrilling_ShouldRefuse()
  {
    var refinement = await Service.StartAsync("ACME-101", DemoHarness.User);

    var refused = await Assert.ThrowsAsync<RefinementRefusedException>(() => Service.SetHiddenAsync(refinement.Id, 0, 0, true));

    Assert.Equal("Only a draft can be edited.", refused.Message);
  }

  [Fact]
  public async Task SetHiddenAsync_WhenTheExampleDoesNotExist_ShouldBeNotFound()
  {
    var draft = await DraftAsync("ACME-101");

    await Assert.ThrowsAsync<KeyNotFoundException>(() => Service.SetHiddenAsync(draft.Id, 0, 5, true));
  }

  [Fact]
  public async Task UpdateDraftAsync_WhenASubTaskIsMissing_ShouldRefuse()
  {
    var draft = await DraftAsync("ACME-101");

    var refused = await Assert.ThrowsAsync<RefinementRefusedException>(() => Service.UpdateDraftAsync(draft.Id, draft.Spec, draft.SubTasks.Take(1).ToList()));

    Assert.StartsWith("There is one sub-task per rule", refused.Message);
  }

  [Fact]
  public async Task RestartAsync_WhenADraftExists_ShouldStartAgainWithoutTheDraft()
  {
    var draft = await DraftAsync("ACME-101");

    var restarted = await Service.RestartAsync(draft.Id, DemoHarness.User);

    Assert.Equal((RefinementState.Grilling, RefinementStep.Idea), (restarted.State, restarted.Step));
  }

  [Fact]
  public async Task CheckScenariosAsync_WhenNotADraft_ShouldRefuse()
  {
    var refinement = await Service.StartAsync("ACME-101", DemoHarness.User);

    var refused = await Assert.ThrowsAsync<RefinementRefusedException>(() => Service.CheckScenariosAsync(refinement.Id, DemoHarness.User));

    Assert.StartsWith("Only a draft with hidden scenarios", refused.Message);
  }

  [Fact]
  public void ScenarioCheckDto_WhenOutcomesAreMapped_ShouldNameFailsUnboundAndPasses()
  {
    var refinement = new Refinement
    {
      ScenarioCheck = new ScenarioCheck
      {
        Commit = "abc",
        ScenariosHash = ScenarioChecks.Hash([]),
        Outcomes = [new() { Ran = true, Passed = false }, new() { Ran = false }, new() { Ran = true, Passed = true }],
      },
    };

    var dto = ScenarioCheckDto.From(refinement)!;

    Assert.True(dto.Current);
    Assert.Equal(["fails", "unbound", "passes"], dto.Outcomes.Select(o => o.Result));
    Assert.Null(ScenarioCheckDto.From(new Refinement()));
  }

  [Fact]
  public async Task SendBackAsync_WhenNotADraft_ShouldRefuse()
  {
    var refinement = await Service.StartAsync("ACME-101", DemoHarness.User);

    var refused = await Assert.ThrowsAsync<RefinementRefusedException>(() => Service.SendBackAsync(refinement.Id, "why", DemoHarness.User));

    Assert.Equal("Only a draft can be sent back.", refused.Message);
  }

  [Fact]
  public async Task SendBackAsync_WhenTheDraftIsSentBack_ShouldStoreTheReason()
  {
    var draft = await DraftAsync("ACME-101");

    await Service.SendBackAsync(draft.Id, "A holiday rule is missing.", DemoHarness.User);

    var stored = (await Service.FindByIdAsync(draft.Id))!;
    Assert.Equal(RefinementStep.Rules, stored.Step);
    Assert.Equal(["A holiday rule is missing."], stored.Answers.SentBack);
  }

  [Fact]
  public async Task MoveOnAsync_WhenTheDemoAgentGrills_ShouldAskForTheRulesNext()
  {
    var refinement = await Service.StartAsync("ACME-101", DemoHarness.User);
    while (refinement.Answers.Round.Count == 0)
    {
      (refinement, _) = await Service.ReplyAsync(refinement.Id, refinement.Suggestion);
    }

    (refinement, var outcome) = await Service.MoveOnAsync(refinement.Id);

    Assert.True(outcome.Accepted);
    Assert.Equal(2, refinement.Answers.Clarifications.Count(c => c.IsOpen));
    Assert.Contains("these are the rules I propose", refinement.Messages[^1].Text);
  }

  [Fact]
  public async Task MoveOnAsync_WhenNoRoundIsOpen_ShouldRefuseAndAskNothing()
  {
    var refinement = await Service.StartAsync("ACME-102", DemoHarness.User);

    var (after, outcome) = await Service.MoveOnAsync(refinement.Id);

    Assert.False(outcome.Accepted);
    Assert.Equal(refinement.Messages.Count, after.Messages.Count);
  }

  [Fact]
  public async Task ResolveOpenQuestionAsync_WhenStillGrilling_ShouldRefuse()
  {
    var refinement = await Service.StartAsync("ACME-101", DemoHarness.User);

    var refused = await Assert.ThrowsAsync<RefinementRefusedException>(() => Service.ResolveOpenQuestionAsync(refinement.Id, 0, "Yes"));

    Assert.Equal("Only a draft's open questions can be answered.", refused.Message);
  }

  [Theory]
  [InlineData(5, "Yes")]
  [InlineData(0, "  ")]
  public async Task ResolveOpenQuestionAsync_WhenTheQuestionOrAnswerIsMissing_ShouldRefuse(int index, string answer)
  {
    var draft = await DraftAsync("ACME-101");

    var refused = await Assert.ThrowsAsync<RefinementRefusedException>(() => Service.ResolveOpenQuestionAsync(draft.Id, index, answer));

    Assert.StartsWith("Write an answer to an open question", refused.Message);
  }

  [Fact]
  public async Task ResolveOpenQuestionAsync_WhenTheQuestionIsAlreadyAnswered_ShouldRefuse()
  {
    var refinement = await Service.StartAsync("ACME-101", DemoHarness.User);
    while (refinement.Step != RefinementStep.Done)
    {
      (refinement, _) = await Service.ReplyAsync(refinement.Id, refinement.Suggestion);
    }

    Assert.False(refinement.Answers.Clarifications[0].IsOpen);

    var refused = await Assert.ThrowsAsync<RefinementRefusedException>(() => Service.ResolveOpenQuestionAsync(refinement.Id, 0, "No"));

    Assert.StartsWith("Write an answer to an open question", refused.Message);
  }

  [Fact]
  public async Task StartAndReplyAsync_ShouldRefreshAndHoldTheMirrorAroundEveryAgentTurn()
  {
    var log = new List<string>();
    using var temp = new TempDirectory();
    Git.CopyDemoRepo(Path.Combine(temp.Path, "source"));
    var mirror = new LoggingMirror(new DemoSourceMirror(Path.Combine(temp.Path, "source"), Path.Combine(temp.Path, "mirror")), log);
    using var app = new DemoHarness(new DemoApp
    {
      ExtraServices = s =>
      {
        s.AddSingleton<ISourceMirror>(mirror);
        s.AddSingleton<IRefinementAgent>(new LoggingAgent(new DemoRefinementAgent(), log));
      },
    });
    var service = app.Service<RefinementService>();

    var refinement = await service.StartAsync("ACME-101", DemoHarness.User);
    app.App.Time.Advance(RefinementMirror.FreshFor);
    (refinement, _) = await service.ReplyAsync(refinement.Id, refinement.Suggestion);
    app.App.Time.Advance(RefinementMirror.FreshFor);
    await service.ReplyAsync(refinement.Id, refinement.Suggestion);

    string[] turn = ["refresh main", "hold", "turn", "release"];
    Assert.Equal([.. turn, .. turn, .. turn], log);
  }

  private sealed class LoggingMirror(ISourceMirror inner, List<string> log) : ISourceMirror
  {
    public Task<SourceSnapshot> RefreshAsync(string branch, CancellationToken ct = default)
    {
      log.Add($"refresh {branch}");
      return inner.RefreshAsync(branch, ct);
    }

    public async Task<IAsyncDisposable> HoldAsync(CancellationToken ct = default)
    {
      log.Add("hold");
      return new LoggedHold(await inner.HoldAsync(ct), log);
    }

    private sealed class LoggedHold(IAsyncDisposable inner, List<string> log) : IAsyncDisposable
    {
      public ValueTask DisposeAsync()
      {
        log.Add("release");
        return inner.DisposeAsync();
      }
    }
  }

  private sealed class LoggingAgent(IRefinementAgent inner, List<string> log) : IRefinementAgent
  {
    public Task<AgentTurn> NextAsync(RefinementPrompt prompt, CancellationToken ct = default)
    {
      log.Add("turn");
      return inner.NextAsync(prompt, ct);
    }
  }
}
