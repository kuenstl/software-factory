using Factory.Core.Domain;
using Factory.Core.Refinement;
using Factory.Core.Verification;
using Factory.Executors.Verification;
using Factory.Tests.Support;
using Factory.Web.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Factory.Tests.Refinements;

/// <summary>
/// REQ-qj87 AC13, AC15, AC18: the check against today's code gives steps that do not build back to the step writer with
/// the compiler's errors, and steps that leave a hidden step unbound with those steps; it turns warnings off in every
/// steps file it stores.
/// </summary>
public sealed class StepRepairTests : IDisposable
{
  private const string Broken = "// BROKEN\nclass S { void M() { x } }";
  private const string Builds = "class S { }";
  private const string Error = "CS1002: ; expected";
  private const string Unbound = "// UNBOUND\nclass S { }";
  private const string UnboundStep = "a thermostat with a set target of 20 °C";
  private const string TestSeam = "Thermostat ThermostatSteps.CurrentThermostat { get; }";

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
  public async Task CheckScenariosAsync_WhenTheFirstStepsLeaveAStepUnbound_ShouldGiveTheWriterThatStepOnce()
  {
    _writer.Answers.Enqueue(Unbound);
    _writer.Answers.Enqueue(Builds);
    var draft = await DraftAsync();

    var checkedDraft = await Service.CheckScenariosAsync(draft.Id, DemoHarness.User);

    Assert.Equal(1, checkedDraft.AcceptanceSteps!.Repairs);
    var repair = _writer.Prompts[1].Repair!;
    Assert.Equal([UnboundStep], repair.UnboundSteps!);
    Assert.Equal("", repair.BuildErrors);
    Assert.Contains("UNBOUND", repair.PreviousSteps, StringComparison.Ordinal);
    Assert.All(checkedDraft.ScenarioCheck!.Outcomes, o => Assert.True(o.NeedsSeam && !o.Unbound, o.Message));
    Assert.Contains(ScenarioChecks.Ready(checkedDraft), c => c.Label == ScenarioChecks.EveryStepBound && c.Met);
  }

  [Fact]
  public async Task CheckScenariosAsync_WhenTheWriterWroteNoStepsAndOneIsUnbound_ShouldAskForItWithoutAPreviousFile()
  {
    _writer.Answers.Enqueue("");
    _writer.Answers.Enqueue(Builds);
    var draft = await DraftAsync();

    await Service.CheckScenariosAsync(draft.Id, DemoHarness.User);

    var repair = _writer.Prompts[1].Repair!;
    Assert.Equal("", repair.PreviousSteps);
    Assert.Equal([UnboundStep], repair.UnboundSteps!);
  }

  [Fact]
  public async Task CheckScenariosAsync_WhenRepairsLeaveAStepUnbound_ShouldStopAfterTheMaximumAndBlockApproval()
  {
    for (var i = 0; i <= RefinementService.MaxStepRepairs + 1; i++)
    {
      _writer.Answers.Enqueue(Unbound);
    }

    var draft = await DraftAsync();

    var checkedDraft = await Service.CheckScenariosAsync(draft.Id, DemoHarness.User);

    Assert.Equal(RefinementService.MaxStepRepairs + 1, _writer.Prompts.Count);
    Assert.Contains(ScenarioChecks.Ready(checkedDraft), c => c.Label == ScenarioChecks.EveryStepBound && !c.Met);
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

  [Fact]
  public async Task CheckScenariosAsync_WhenTheFirstSeamNamesTestCode_ShouldGiveThoseEntriesBackOnce()
  {
    // REQ-qj87 AC20: THERMOSTATDEMO-45's seam asked the agent for a member of the repository's step class.
    _writer.Seams.Enqueue([TestSeam, "void Thermostat.Boost(TimeOnly at)"]);
    var draft = await DraftAsync();

    var checkedDraft = await Service.CheckScenariosAsync(draft.Id, DemoHarness.User);

    Assert.Equal(1, checkedDraft.AcceptanceSteps!.Repairs);
    Assert.Equal([TestSeam], _writer.Prompts[1].Repair!.TestSeam!);
    Assert.Equal(["void Thermostat.Boost(TimeOnly at)"], checkedDraft.AcceptanceSteps.Seam);
    Assert.All(checkedDraft.ScenarioCheck!.Outcomes, o => Assert.True(o.NeedsSeam, o.Message));
    Assert.DoesNotContain("ThermostatSteps", checkedDraft.Spec, StringComparison.Ordinal);
  }

  [Fact]
  public async Task CheckScenariosAsync_WhenTheSeamKeepsNamingTestCode_ShouldSaySoAndBlockApproval()
  {
    for (var i = 0; i <= RefinementService.MaxStepRepairs; i++)
    {
      _writer.Seams.Enqueue([TestSeam]);
    }

    var draft = await DraftAsync();

    var checkedDraft = await Service.CheckScenariosAsync(draft.Id, DemoHarness.User);

    Assert.Equal(RefinementService.MaxStepRepairs + 1, _writer.Prompts.Count);
    Assert.All(checkedDraft.ScenarioCheck!.Outcomes, o => Assert.Equal((false, false, ScenarioOutcome.SeamInTestCode + TestSeam), (o.Ran, o.NeedsSeam, o.Message)));
    Assert.Contains(ScenarioChecks.Ready(checkedDraft), c => c.Label == ScenarioChecks.SomeScenarioRuns && !c.Met);
  }

  [Fact]
  public async Task CheckScenariosAsync_WhenTheWriterReturnsOtherStepFiles_ShouldStoreOnlyThoseInTheStepFolder()
  {
    // REQ-qj87 AC21: the repository's binding, rewritten to share its state, is stored; a product file is not.
    _writer.Files =
    [
      new StepFile("tests/Acme.Thermostat.Tests/Steps/ThermostatSteps.cs", "class ThermostatSteps { }"),
      new StepFile("src/Acme.Thermostat/Thermostat.cs", "class Thermostat { }"),
    ];
    var draft = await DraftAsync();

    var checkedDraft = await Service.CheckScenariosAsync(draft.Id, DemoHarness.User);

    var steps = checkedDraft.AcceptanceSteps!;
    Assert.Equal(["tests/Acme.Thermostat.Tests/Steps/Generated/ACME101Steps.cs", "tests/Acme.Thermostat.Tests/Steps/ThermostatSteps.cs"], steps.Files.Select(f => f.Path));
    Assert.Contains(steps.Unwritten, u => u.Step == "(the file src/Acme.Thermostat/Thermostat.cs)");
    Assert.Contains(AcceptanceSuites.GuardedPaths(checkedDraft, new Core.ScenarioOptions(), "ACME-101"), p => p == "tests/Acme.Thermostat.Tests/Steps/ThermostatSteps.cs");
  }

  [Fact]
  public async Task CheckScenariosAsync_WhenRepairingStepsWithOtherFiles_ShouldGiveThoseFilesBack()
  {
    _writer.Files = [new StepFile("tests/Acme.Thermostat.Tests/Steps/ThermostatContext.cs", "class ThermostatContext { }")];
    _writer.Answers.Enqueue(Broken);
    _writer.Answers.Enqueue(Builds);
    var draft = await DraftAsync();

    await Service.CheckScenariosAsync(draft.Id, DemoHarness.User);

    var repair = _writer.Prompts[1].Repair!;
    Assert.Contains("BROKEN", repair.PreviousSteps, StringComparison.Ordinal);
    Assert.Equal("tests/Acme.Thermostat.Tests/Steps/ThermostatContext.cs", Assert.Single(repair.PreviousFiles!).Path);
  }

  [Theory]
  [InlineData("class S { }", "#pragma warning disable\nclass S { }")]
  [InlineData("// x\n#pragma warning disable\nclass S { }", "// x\n#pragma warning disable\nclass S { }")]
  [InlineData("#pragma warning disable CS8618\nclass S { }", "#pragma warning disable\n#pragma warning disable CS8618\nclass S { }")]
  public void WithoutWarnings_WhenGivenSteps_ShouldTurnEveryWarningOffOnce(string steps, string expected) =>
    Assert.Equal(expected, RefinementService.WithoutWarnings(steps));

  /// <summary>
  /// Answers with the queued files and the queued seams (the seam <c>Boost</c> when none is queued) and the other step
  /// files of <see cref="Files"/>; records every prompt.
  /// </summary>
  private sealed class ScriptedStepWriter : IStepWriter
  {
    public Queue<string> Answers { get; } = new();

    public Queue<IReadOnlyList<string>> Seams { get; } = new();

    public IReadOnlyList<StepFile> Files { get; set; } = [];

    public List<StepPrompt> Prompts { get; } = [];

    public Task<StepProposal> WriteAsync(StepPrompt prompt, CancellationToken ct = default)
    {
      Prompts.Add(prompt);
      var seam = Seams.Count > 0 ? Seams.Dequeue() : ["void Thermostat.Boost(TimeOnly at)"];
      return Task.FromResult(new StepProposal(Answers.Count > 0 ? Answers.Dequeue() : Builds, seam, [], Files: Files));
    }
  }

  /// <summary>
  /// Steps marked BROKEN do not build; steps marked UNBOUND, or none, leave <see cref="UnboundStep"/> without a
  /// definition; others build but for the seam, as new behaviour does.
  /// </summary>
  private sealed class BuildingBaseline : IScenarioBaseline
  {
    public Task<IReadOnlyList<ScenarioOutcome>> RunAsync(string sourceRepository, string commit, AcceptanceSuite suite, string directory, CancellationToken ct = default)
    {
      var broken = suite.Files.Any(f => f.Content.Contains("BROKEN", StringComparison.Ordinal));
      var unbound = suite.Files.Count == 0 || suite.Files.Any(f => f.Content.Contains("UNBOUND", StringComparison.Ordinal));
      return Task.FromResult<IReadOnlyList<ScenarioOutcome>>(suite.Features.Select(f => broken
        ? new ScenarioOutcome(f.FileName, f.FileName, false, ScenarioOutcome.DidNotBuild + Error, Ran: false)
        : unbound
          ? new ScenarioOutcome(f.FileName, f.FileName, false, ReqnrollScenarioRunner.NoBinding + UnboundStep, Ran: false, Unbound: true, NeedsSeam: true)
          : new ScenarioOutcome(f.FileName, f.FileName, false, "needs the code seam: Boost", Ran: false, NeedsSeam: true)).ToList());
    }
  }
}
