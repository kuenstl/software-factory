using Factory.Core.Domain;
using Factory.Core.Refinement;
using Factory.Core.Verification;
using Factory.Tests.Support;
using Factory.Web.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Factory.Tests.Refinements;

/// <summary>
/// REQ-qj87 AC13, AC15: the check against today's code gives steps that do not build back to the step writer with the
/// compiler's errors, and turns warnings off in every steps file it stores.
/// </summary>
public sealed class StepRepairTests : IDisposable
{
  private const string Broken = "// BROKEN\nclass S { void M() { x } }";
  private const string Builds = "class S { }";
  private const string Error = "CS1002: ; expected";

  private readonly ScriptedStepWriter _writer = new();
  private readonly DemoHarness _app;

  public StepRepairTests() => _app = new DemoHarness(new DemoApp
  {
    ExtraServices = services =>
    {
      services.AddSingleton<IStepWriter>(_writer);
      services.AddSingleton<IScenarioBaseline, BuildingBaseline>();
    },
  });

  public void Dispose() => _app.Dispose();

  private RefinementService Service => _app.Service<RefinementService>();

  private async Task<Refinement> DraftAsync()
  {
    var refinement = await Service.StartAsync("ACME-101", DemoHarness.User);
    while (refinement.Step != RefinementStep.Done)
    {
      (refinement, _) = await Service.ReplyAsync(refinement.Id, refinement.Suggestion);
    }

    return refinement;
  }

  [Fact]
  public async Task CheckScenariosAsync_WhenTheFirstStepsDoNotBuild_ShouldRepairThemOnceAndNeedTheSeam()
  {
    _writer.Answers.Enqueue(Broken);
    _writer.Answers.Enqueue(Builds);
    var draft = await DraftAsync();

    var checkedDraft = await Service.CheckScenariosAsync(draft.Id, DemoHarness.User);

    Assert.Equal(1, checkedDraft.AcceptanceSteps!.Repairs);
    Assert.All(checkedDraft.ScenarioCheck!.Outcomes, o => Assert.True(o.NeedsSeam, o.Message));
    Assert.Contains(ScenarioChecks.Ready(checkedDraft), c => c.Label == ScenarioChecks.SomeScenarioRuns && c.Met);
    var repair = _writer.Prompts[1].Repair!;
    Assert.Equal(Error, repair.BuildErrors);
    Assert.Equal(["void Thermostat.Boost(TimeOnly at)"], repair.PreviousSeam);
    Assert.Contains("BROKEN", repair.PreviousSteps, StringComparison.Ordinal);
    Assert.Null(_writer.Prompts[0].Repair);
  }

  [Fact]
  public async Task CheckScenariosAsync_WhenRepairsDoNotHelp_ShouldStopAfterTheMaximumAndBlockApproval()
  {
    for (var i = 0; i <= RefinementService.MaxStepRepairs + 1; i++)
    {
      _writer.Answers.Enqueue(Broken);
    }

    var draft = await DraftAsync();

    var checkedDraft = await Service.CheckScenariosAsync(draft.Id, DemoHarness.User);

    Assert.Equal(RefinementService.MaxStepRepairs + 1, _writer.Prompts.Count);
    Assert.Equal(RefinementService.MaxStepRepairs, checkedDraft.AcceptanceSteps!.Repairs);
    Assert.All(checkedDraft.ScenarioCheck!.Outcomes, o => Assert.StartsWith(ScenarioOutcome.DidNotBuild + Error, o.Message, StringComparison.Ordinal));
    Assert.Contains(ScenarioChecks.Ready(checkedDraft), c => c.Label == ScenarioChecks.SomeScenarioRuns && !c.Met);
  }

  [Fact]
  public async Task CheckScenariosAsync_WhenTheStepsOnlyNeedTheSeam_ShouldNotRepair()
  {
    _writer.Answers.Enqueue(Builds);
    var draft = await DraftAsync();

    var checkedDraft = await Service.CheckScenariosAsync(draft.Id, DemoHarness.User);

    Assert.Single(_writer.Prompts);
    Assert.Equal(0, checkedDraft.AcceptanceSteps!.Repairs);
  }

  [Fact]
  public async Task CheckScenariosAsync_WhenStepsAreStored_ShouldNotRepairThemWithoutWriteAgain()
  {
    _writer.Answers.Enqueue(Broken);
    _writer.Answers.Enqueue(Broken);
    _writer.Answers.Enqueue(Broken);
    var draft = await DraftAsync();
    await Service.CheckScenariosAsync(draft.Id, DemoHarness.User);
    var asked = _writer.Prompts.Count;

    await Service.CheckScenariosAsync(draft.Id, DemoHarness.User);

    Assert.Equal(asked, _writer.Prompts.Count);
  }

  [Fact]
  public async Task CheckScenariosAsync_WhenStepsAreWritten_ShouldTurnWarningsOff()
  {
    _writer.Answers.Enqueue(Builds);
    var draft = await DraftAsync();

    var checkedDraft = await Service.CheckScenariosAsync(draft.Id, DemoHarness.User);

    Assert.StartsWith("#pragma warning disable\n", Assert.Single(checkedDraft.AcceptanceSteps!.Files).Content, StringComparison.Ordinal);
  }

  [Theory]
  [InlineData("class S { }", "#pragma warning disable\nclass S { }")]
  [InlineData("// x\n#pragma warning disable\nclass S { }", "// x\n#pragma warning disable\nclass S { }")]
  [InlineData("#pragma warning disable CS8618\nclass S { }", "#pragma warning disable\n#pragma warning disable CS8618\nclass S { }")]
  public void WithoutWarnings_WhenGivenSteps_ShouldTurnEveryWarningOffOnce(string steps, string expected) =>
    Assert.Equal(expected, RefinementService.WithoutWarnings(steps));

  /// <summary>Answers with the queued files, the seam <c>Boost</c>; records every prompt.</summary>
  private sealed class ScriptedStepWriter : IStepWriter
  {
    public Queue<string> Answers { get; } = new();

    public List<StepPrompt> Prompts { get; } = [];

    public Task<StepProposal> WriteAsync(StepPrompt prompt, CancellationToken ct = default)
    {
      Prompts.Add(prompt);
      return Task.FromResult(new StepProposal(Answers.Count > 0 ? Answers.Dequeue() : Builds, ["void Thermostat.Boost(TimeOnly at)"], []));
    }
  }

  /// <summary>Steps marked BROKEN do not build; others build but for the seam, as new behaviour does.</summary>
  private sealed class BuildingBaseline : IScenarioBaseline
  {
    public Task<IReadOnlyList<ScenarioOutcome>> RunAsync(string sourceRepository, string commit, AcceptanceSuite suite, string directory, CancellationToken ct = default)
    {
      var broken = suite.Files.Any(f => f.Content.Contains("BROKEN", StringComparison.Ordinal));
      return Task.FromResult<IReadOnlyList<ScenarioOutcome>>(suite.Features.Select(f => broken
        ? new ScenarioOutcome(f.FileName, f.FileName, false, ScenarioOutcome.DidNotBuild + Error, Ran: false)
        : new ScenarioOutcome(f.FileName, f.FileName, false, "needs the code seam: Boost", Ran: false, NeedsSeam: true)).ToList());
    }
  }
}
