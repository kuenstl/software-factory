using Factory.Core.Domain;
using Factory.Core.Ports;
using Factory.Core.Refinement;
using Factory.Executors.Fake;
using Factory.Persistence;
using Factory.Tests.Support;
using Factory.Web.Api;
using Factory.Web.Hosting;
using Microsoft.EntityFrameworkCore;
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
  public void ScenarioCheckDto_WhenOutcomesAreMapped_ShouldNameFailsUnboundNotRunAndPasses()
  {
    var refinement = new Refinement
    {
      ScenarioCheck = new ScenarioCheck
      {
        Commit = "abc",
        ScenariosHash = ScenarioChecks.Hash([]),
        Outcomes = [new() { Ran = true, Passed = false }, new() { Ran = false, Unbound = true }, new() { Ran = false }, new() { Ran = true, Passed = true }],
      },
    };

    var dto = ScenarioCheckDto.From(refinement)!;

    Assert.True(dto.Current);
    Assert.Equal(["fails", "unbound", "not-run", "passes"], dto.Outcomes.Select(o => o.Result));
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

  // REQ-002 AC25, ADR-0073: the agent reads the code before its first question.
  [Fact]
  public async Task StartAsync_WhenADemoTicketIsRefined_ShouldListWhatIsThereAndWhatIsToChange()
  {
    var refinement = await Service.StartAsync("ACME-107", DemoHarness.User);

    Assert.Contains(refinement.Answers.Existing, l => l.Contains("NaN", StringComparison.Ordinal));
    Assert.Contains(refinement.Answers.Changes, l => l.Contains("0 hours", StringComparison.Ordinal));
    Assert.False(refinement.Answers.ResearchFailed);
  }

  [Fact]
  public async Task StartAsync_WhenTheResearchFails_ShouldStartWithoutTheLists()
  {
    using var app = new DemoApp { ExtraServices = s => s.AddSingleton<IRefinementAgent>(new ResearchingAgent(fail: true)) };
    var service = app.Services.GetRequiredService<RefinementService>();

    var refinement = await service.StartAsync("ACME-101", "dev");

    Assert.Equal((RefinementStep.Idea, true, 0, 0), (refinement.Step, refinement.Answers.ResearchFailed, refinement.Answers.Existing.Count, refinement.Answers.Changes.Count));
    Assert.Single(refinement.Messages);
  }

  [Fact]
  public async Task StartAsync_WhenTheAgentListsTooMuch_ShouldKeepEightCleanLines()
  {
    var lines = Enumerable.Range(1, 12).Select(i => $"- line {i}").Prepend(" ").ToList();
    using var app = new DemoApp { ExtraServices = s => s.AddSingleton<IRefinementAgent>(new ResearchingAgent(existing: lines)) };
    var service = app.Services.GetRequiredService<RefinementService>();

    var refinement = await service.StartAsync("ACME-101", "dev");

    Assert.Equal(Enumerable.Range(1, RefinementService.MaxResearchLines).Select(i => $"line {i}"), refinement.Answers.Existing);
  }

  [Fact]
  public async Task ReplyAsync_WhenTheCodeWasRead_ShouldGiveTheAgentTheListsWithEveryQuestion()
  {
    var agent = new ResearchingAgent(existing: ["Targets can be set"]);
    using var app = new DemoApp { ExtraServices = s => s.AddSingleton<IRefinementAgent>(agent) };
    var service = app.Services.GetRequiredService<RefinementService>();
    var started = await service.StartAsync("ACME-102", "dev");

    await service.ReplyAsync(started.Id, started.Suggestion);

    Assert.Equal(1, agent.Researched);
    Assert.All(agent.Asked, p => Assert.Equal(["Targets can be set"], p.Answers.Existing));
  }

  [Fact]
  public async Task ReplyAsync_WhenTheChatReachesTheRules_ShouldReadTheCodeAgainWithTheIdeaAndTheWhy()
  {
    var agent = new ResearchingAgent(existing: ["Targets can be set"]);
    using var app = new DemoApp { ExtraServices = s => s.AddSingleton<IRefinementAgent>(agent) };
    var service = app.Services.GetRequiredService<RefinementService>();
    var refinement = await service.StartAsync("ACME-102", "dev");
    (refinement, _) = await service.ReplyAsync(refinement.Id, refinement.Suggestion);

    (refinement, _) = await service.ReplyAsync(refinement.Id, "Installers stop unsafe settings.");

    Assert.Equal(RefinementStep.Rules, refinement.Step);
    Assert.Equal([RefinementStep.Idea, RefinementStep.Rules], agent.Researches.Select(p => p.Step));
    Assert.Equal("Installers stop unsafe settings.", agent.Researches[^1].Answers.Why);
    Assert.Equal(RefinementStep.Rules, refinement.Answers.ResearchedAt);
  }

  [Fact]
  public async Task ReplyAsync_WhenFeedbackStaysOnTheRules_ShouldNotReadTheCodeAgain()
  {
    var agent = new ResearchingAgent(existing: ["Targets can be set"]);
    using var app = new DemoApp { ExtraServices = s => s.AddSingleton<IRefinementAgent>(agent) };
    var service = app.Services.GetRequiredService<RefinementService>();
    var refinement = await service.StartAsync("ACME-102", "dev");
    (refinement, _) = await service.ReplyAsync(refinement.Id, refinement.Suggestion);
    (refinement, _) = await service.ReplyAsync(refinement.Id, refinement.Suggestion);

    (refinement, _) = await service.ReplyAsync(refinement.Id, "also reject targets while the child lock is on");

    Assert.Equal(RefinementStep.Rules, refinement.Step);
    Assert.Equal(2, agent.Researched);
  }

  [Fact]
  public async Task ReplyAsync_WhenTheSecondReadFails_ShouldKeepTheListsOfTheFirst()
  {
    var agent = new ResearchingAgent(existing: ["Targets can be set"], failAt: RefinementStep.Rules);
    using var app = new DemoApp { ExtraServices = s => s.AddSingleton<IRefinementAgent>(agent) };
    var service = app.Services.GetRequiredService<RefinementService>();
    var refinement = await service.StartAsync("ACME-102", "dev");
    (refinement, _) = await service.ReplyAsync(refinement.Id, refinement.Suggestion);

    (refinement, _) = await service.ReplyAsync(refinement.Id, refinement.Suggestion);

    Assert.Equal((RefinementStep.Rules, true, RefinementStep.Idea), (refinement.Step, refinement.Answers.ResearchFailed, refinement.Answers.ResearchedAt));
    Assert.Equal(["Targets can be set"], refinement.Answers.Existing);
  }

  [Fact]
  public async Task SendBackAsync_WhenTheDraftIsSentBack_ShouldReadTheCodeAgainWithTheReason()
  {
    var agent = new ResearchingAgent(existing: ["Targets can be set"]);
    using var app = new DemoApp { ExtraServices = s => s.AddSingleton<IRefinementAgent>(agent) };
    var service = app.Services.GetRequiredService<RefinementService>();
    var draft = await DraftAsync(service, await service.StartAsync("ACME-102", "dev"));
    var before = agent.Researched;

    var sent = await service.SendBackAsync(draft.Id, "Too strict", "dev");

    Assert.Equal(before + 1, agent.Researched);
    Assert.Equal(["Too strict"], agent.Researches[^1].Answers.SentBack);
    Assert.Equal(["Targets can be set"], sent.Answers.Existing);
  }

  [Fact]
  public async Task ReplyAsync_WhenANewFeatureReachesTheRules_ShouldListTheIdeaAsTheChangeInDemoMode()
  {
    var refinement = await Service.StartNewFeatureAsync("Keep pipes from freezing.", DemoHarness.User);
    Assert.Empty(refinement.Answers.Changes);

    while (refinement.Step != RefinementStep.Rules)
    {
      (refinement, _) = await Service.ReplyAsync(refinement.Id, refinement.Suggestion.Length > 0 ? refinement.Suggestion : "Residents keep their pipes safe.");
    }

    Assert.Equal(["Keep pipes from freezing."], refinement.Answers.Changes);
  }

  private static async Task<Refinement> DraftAsync(RefinementService service, Refinement refinement)
  {
    while (refinement.Step != RefinementStep.Done)
    {
      (refinement, _) = refinement.Answers.Round.Count > 0
        ? await service.MoveOnAsync(refinement.Id)
        : await service.ReplyAsync(refinement.Id, refinement.Suggestion.Length > 0 ? refinement.Suggestion : "Residents stay safe.");
    }

    return refinement;
  }

  [Fact]
  public async Task RestartAsync_WhenNothingItReadChanged_ShouldTakeTheFirstReadAgain()
  {
    var agent = new ResearchingAgent(existing: ["Targets can be set"]);
    using var app = new DemoApp { ExtraServices = s => s.AddSingleton<IRefinementAgent>(agent) };
    var service = app.Services.GetRequiredService<RefinementService>();
    var started = await service.StartAsync("ACME-102", "dev");

    var restarted = await service.RestartAsync(started.Id, "dev");

    Assert.Equal(1, agent.Researched);
    Assert.Equal(["Targets can be set"], restarted.Answers.Existing);
    Assert.Equal((RefinementStep.Idea, false), (restarted.Answers.ResearchedAt, restarted.Answers.ResearchFailed));
  }

  [Fact]
  public async Task RestartAsync_WhenTheBaseBranchMovedOn_ShouldReadTheCodeAgain()
  {
    var agent = new ResearchingAgent(existing: ["Targets can be set"]);
    var mirror = new MovingMirror();
    using var app = new DemoApp { ExtraServices = s => s.AddSingleton<IRefinementAgent>(agent).AddSingleton<ISourceMirror>(mirror) };
    var service = app.Services.GetRequiredService<RefinementService>();
    var started = await service.StartAsync("ACME-102", "dev");
    mirror.Commit = "b2";

    await service.RestartAsync(started.Id, "dev");

    Assert.Equal(2, agent.Researched);
  }

  [Fact]
  public async Task RestartAsync_WhenTheFirstReadFailed_ShouldReadTheCodeAgain()
  {
    var agent = new ResearchingAgent(fail: true);
    using var app = new DemoApp { ExtraServices = s => s.AddSingleton<IRefinementAgent>(agent) };
    var service = app.Services.GetRequiredService<RefinementService>();
    var started = await service.StartAsync("ACME-102", "dev");

    var restarted = await service.RestartAsync(started.Id, "dev");

    Assert.Equal((2, true), (agent.Researched, restarted.Answers.ResearchFailed));
  }

  [Fact]
  public async Task RestartAsync_WhenTheRulesWereReadSince_ShouldTakeTheListsOfTheFirstRead()
  {
    var agent = new ResearchingAgent(existing: ["Targets can be set"]);
    using var app = new DemoApp { ExtraServices = s => s.AddSingleton<IRefinementAgent>(agent) };
    var service = app.Services.GetRequiredService<RefinementService>();
    var refinement = await service.StartAsync("ACME-102", "dev");
    agent.Existing = ["Read for the rules"];
    while (refinement.Step != RefinementStep.Rules)
    {
      (refinement, _) = await service.ReplyAsync(refinement.Id, refinement.Suggestion);
    }

    var restarted = await service.RestartAsync(refinement.Id, "dev");

    Assert.Equal(2, agent.Researched);
    Assert.Equal(["Targets can be set"], restarted.Answers.Existing);
  }

  [Fact]
  public void FirstReadKey_WhenTheCommitTicketOrContextDiffer_ShouldDiffer()
  {
    var ticket = new Ticket { Summary = "Boost", Description = "Heat for 30 minutes." };
    var file = new ContextItem { Kind = ContextKind.File, Reference = "notes.md", Content = "a" };
    var key = RefinementService.FirstReadKey("c1", ticket, [file]);

    Assert.Equal(key, RefinementService.FirstReadKey("c1", ticket, [new ContextItem { Kind = ContextKind.File, Reference = "notes.md", Content = "a" }]));
    Assert.NotEqual(key, RefinementService.FirstReadKey("c2", ticket, [file]));
    Assert.NotEqual(key, RefinementService.FirstReadKey("c1", new Ticket { Summary = "Boost", Description = "Heat for 60 minutes." }, [file]));
    Assert.NotEqual(key, RefinementService.FirstReadKey("c1", ticket, [new ContextItem { Kind = ContextKind.File, Reference = "notes.md", Content = "b" }]));
    Assert.NotEqual(key, RefinementService.FirstReadKey("c1", ticket, []));
  }

  [Fact]
  public async Task DiscardAsync_WhenADraftIsDiscarded_ShouldDeleteItAndWriteNothingToJira()
  {
    var draft = await DraftAsync("ACME-101");
    var comments = (await _app.Service<IIssueTracker>().GetIssueAsync("ACME-101"))!.Comments.Count;

    await Service.DiscardAsync(draft.Id, DemoHarness.User);

    Assert.Null(await Service.FindByIdAsync(draft.Id));
    Assert.Equal(comments, (await _app.Service<IIssueTracker>().GetIssueAsync("ACME-101"))!.Comments.Count);
  }

  [Fact]
  public async Task DiscardAsync_WhenAnApprovalAlreadyWroteToJira_ShouldRefuse()
  {
    var draft = await DraftAsync("ACME-101");
    await using (var db = await _app.Service<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync())
    {
      (await db.Refinements.SingleAsync(r => r.Id == draft.Id)).SpecCommentId = "10001";
      await db.SaveChangesAsync();
    }

    var refused = await Assert.ThrowsAsync<RefinementRefusedException>(() => Service.DiscardAsync(draft.Id, DemoHarness.User));

    Assert.StartsWith("An approval already wrote to Jira", refused.Message);
    Assert.NotNull(await Service.FindByIdAsync(draft.Id));
  }

  [Fact]
  public async Task DiscardAsync_WhenTheRefinementDoesNotExist_ShouldThrowNotFound() =>
    await Assert.ThrowsAsync<KeyNotFoundException>(() => Service.DiscardAsync(404, DemoHarness.User));

  /// <summary>A mirror whose base branch head the test moves on (REQ-002 AC33).</summary>
  private sealed class MovingMirror : ISourceMirror
  {
    public string Commit { get; set; } = "a1";

    public Task<SourceSnapshot> RefreshAsync(string branch, CancellationToken ct = default) => Task.FromResult(new SourceSnapshot("", Commit));
  }

  [Fact]
  public void RefinementDto_WhenMapped_ShouldCarryTheResearch()
  {
    var refinement = new Refinement { Answers = new RefinementAnswers { Existing = ["a"], Changes = ["b"], ResearchFailed = false } };

    var dto = RefinementDto.From(refinement);

    Assert.Equal(["a"], dto.CodeResearch.Existing);
    Assert.Equal(["b"], dto.CodeResearch.Changes);
    Assert.False(dto.CodeResearch.Failed);
  }

  private sealed class ResearchingAgent(bool fail = false, IReadOnlyList<string>? existing = null, RefinementStep? failAt = null) : IRefinementAgent
  {
    /// <summary>What the next reads find; the lists given at the start until a test changes them.</summary>
    public IReadOnlyList<string> Existing { get; set; } = existing ?? [];

    private readonly DemoRefinementAgent _demo = new();

    public List<RefinementPrompt> Asked { get; } = [];

    public int Researched { get; private set; }

    public Task<AgentTurn> NextAsync(RefinementPrompt prompt, CancellationToken ct = default)
    {
      Asked.Add(prompt);
      return _demo.NextAsync(prompt, ct);
    }

    public List<RefinementPrompt> Researches { get; } = [];

    public Task<CodeResearch> ResearchAsync(RefinementPrompt prompt, CancellationToken ct = default)
    {
      Researched++;
      Researches.Add(prompt);
      return fail || failAt == prompt.Step
        ? throw new InvalidOperationException("The agent runtime is not signed in")
        : Task.FromResult(new CodeResearch(Existing, []));
    }
  }
}
