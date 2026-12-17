using System.Net;
using System.Net.Http.Json;
using Factory.Core.Bundles;
using Factory.Core.Domain;
using Factory.Core.Execution;
using Factory.Executors.Fake;
using Factory.Persistence;
using Factory.Tests.Support;
using Factory.Web.Api;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Reqnroll;

namespace Factory.Tests.Acceptance.Steps;

/// <summary>
/// Step bindings of DemoMode.feature (REQ-001) and NeedsYou.feature (REQ-016); the pages' data is
/// read from the API, as the UI reads it. Reqnroll creates one instance
/// per scenario and disposes it afterwards, so scenarios share no state.
/// </summary>
[Binding]
public sealed class DemoModeSteps(DemoContext demo)
{
  private OverviewDto? _overview;
  private AttentionDto? _item;
  private MeDto? _me;
  private IReadOnlyList<AuditEntryDto>? _audit;
  private int _status;
  private ContextBundle? _bundle;
  private ExecutionResult? _result;

  [Given("the factory runs in demo mode")]
  public void GivenTheFactoryRunsInDemoMode() => demo.App = new DemoApp();

  [Given("the factory runs in demo mode with an agent that counts its reads of the code")]
  public void GivenDemoModeWithACountingAgent() => demo.App = new DemoApp
  {
    ExtraServices = services => services.AddSingleton<Core.Refinement.IRefinementAgent>(new CountingRefinementAgent()),
  };

  // REQ-002 AC35: the background loop waits an hour, so only "the factory looks for drafts to check" starts a check.
  [Given("the factory runs in demo mode with the automatic check against today's code")]
  public void GivenDemoModeWithTheAutomaticCheck() => demo.App = new DemoApp
  {
    Settings = { ["Factory:Scenarios:AutoCheck"] = "true", ["Factory:Scenarios:AutoCheckQuietSeconds"] = "3600" },
  };

  // REQ-038 AC10, ADR-xj9m.
  [Given("the factory runs in demo mode with hidden scenarios turned off")]
  public void GivenDemoModeWithHiddenScenariosOff() => demo.App = new DemoApp { Settings = { ["Factory:Scenarios:Hidden"] = "false" } };

  // REQ-038 AC10, ADR-xj9m: off unless the machine turns them on.
  [Given("the factory runs in demo mode without a hidden-scenario setting")]
  public void GivenDemoModeWithoutAHiddenScenarioSetting() => demo.App = new DemoApp { HiddenScenarios = null };

  [Given("the factory runs in demo mode with the real check against today's code")]
  public void GivenDemoModeWithTheRealCheck() => demo.App = new DemoApp { RealScenarioCheck = true };

  [Given("the factory runs in demo mode with the real check against today's code and without a Reqnroll project")]
  public void GivenDemoModeWithoutAReqnrollProject() => demo.App = new DemoApp
  {
    RealScenarioCheck = true,
    // REQ-qj87 AC2: the configured project does not exist, so the factory generates its own.
    Settings = { ["Factory:Scenarios:Project"] = "tests/NoSuchProject", ["Factory:Scenarios:Steps"] = "tests/NoSuchProject/Steps" },
  };

  [Given("the factory runs in demo mode with the real check against today's code and a step writer that writes nothing")]
  public void GivenDemoModeWithAStepWriterThatWritesNothing() => demo.App = new DemoApp
  {
    RealScenarioCheck = true,
    // ADR-0081 still holds for a step the writer could not write (REQ-qj87 AC5).
    ExtraServices = services => services.AddSingleton<Core.Refinement.IStepWriter>(new NoStepWriter()),
  };

  private sealed class NoStepWriter : Core.Refinement.IStepWriter
  {
    public Task<Core.Refinement.StepProposal> WriteAsync(Core.Refinement.StepPrompt prompt, CancellationToken ct = default) =>
      Task.FromResult(Core.Refinement.StepProposal.None);
  }

  [Given("the factory runs in demo mode with the real check against today's code and a step writer whose first steps do not build")]
  public void GivenDemoModeWithAStepWriterThatNeedsARepair() => demo.App = new DemoApp
  {
    RealScenarioCheck = true,
    // REQ-qj87 AC15: the first file has a compiler error the seam does not explain; the repair is the demo writer's own.
    ExtraServices = services => services.AddSingleton<Core.Refinement.IStepWriter>(new DemoWriterWith(first => first + "\ninternal static class Broken { public static int M() => missing; }\n")),
  };

  [Given(@"^the factory runs in demo mode with the real check against today's code and a step writer whose (first|every) steps? leaves? a step unbound$")]
  public void GivenDemoModeWithAStepWriterThatLeavesAStepUnbound(string which) => demo.App = new DemoApp
  {
    RealScenarioCheck = true,
    // REQ-qj87 AC17, AC18: a near miss, as a real writer made it; the build still fails only for the seam.
    ExtraServices = services => services.AddSingleton<Core.Refinement.IStepWriter>(new DemoWriterWith(
      code => code.Replace(@"status\ screen", @"status\ page", StringComparison.Ordinal),
      always: which == "every")),
  };

  [Given("the factory runs in demo mode with the real check against today's code and a step writer whose steps cause a warning")]
  public void GivenDemoModeWithAStepWriterThatCausesAWarning() => demo.App = new DemoApp
  {
    RealScenarioCheck = true,
    // REQ-qj87 AC13: the demo repository treats warnings as errors; an unused variable is CS0219.
    ExtraServices = services => services.AddSingleton<Core.Refinement.IStepWriter>(new DemoWriterWith(
      code => code.Replace("#pragma warning disable", "", StringComparison.Ordinal) + "\ninternal static class Warns { public static void M() { var unused = 1; } }\n",
      always: true)),
  };

  [Given(@"^the factory runs in demo mode with the real check against today's code and a step writer whose (first|every) seam names test code$")]
  public void GivenDemoModeWithAStepWriterWhoseSeamNamesTestCode(string which) => demo.App = new DemoApp
  {
    RealScenarioCheck = true,
    // REQ-qj87 AC20: as in THERMOSTATDEMO-45, the writer asks the agent for state the repository's binding keeps private.
    ExtraServices = services => services.AddSingleton<Core.Refinement.IStepWriter>(new DemoWriterWith(
      (_, proposal) => proposal with { Seam = [.. proposal.Seam, "Thermostat ThermostatSteps.CurrentThermostat { get; }"] },
      always: which == "every")),
  };

  [Given(@"^the factory runs in demo mode with the real check against today's code and a step writer that rewrites ([\w./-]+)$")]
  public void GivenDemoModeWithAStepWriterThatRewritesAFile(string path) => demo.App = new DemoApp
  {
    RealScenarioCheck = true,
    // REQ-qj87 AC21: the repository's binding, changed and returned whole; it must still build with the generated steps.
    ExtraServices = services => services.AddSingleton<Core.Refinement.IStepWriter>(new DemoWriterWith(
      (prompt, proposal) => proposal with
      {
        Files = [new Core.Refinement.StepFile(path, File.ReadAllText(Path.Combine(prompt.Repository, path)) + "\n// Shares its state with the generated steps.\n")],
      },
      always: true)),
  };

  /// <summary>The demo step writer with its first answer changed, or every answer with <paramref name="always"/>.</summary>
  [Given(@"^the factory runs in demo mode with a step writer that rewrites ([\w./-]+) and a planning agent that records its prompts$")]
  public void GivenDemoModeWithARewritingStepWriterAndARecordingPlanner(string path) => demo.App = new DemoApp
  {
    // REQ-qj87 AC24: as in THERMOSTATDEMO-54, the step writer takes over a binding the plan would otherwise list.
    ExtraServices = services =>
    {
      services.AddSingleton<Core.Refinement.IStepWriter>(new DemoWriterWith(
        (prompt, proposal) => proposal with
        {
          Files = [new Core.Refinement.StepFile(path, File.ReadAllText(Path.Combine(prompt.Repository, path)) + "\n// Shares its state with the generated steps.\n")],
        },
        always: true));
      services.AddSingleton<Core.Planning.IPlanningAgent>(new RecordingPlanningAgent());
    },
  };

  private sealed class DemoWriterWith(Func<Core.Refinement.StepPrompt, Core.Refinement.StepProposal, Core.Refinement.StepProposal> change, bool always = false) : Core.Refinement.IStepWriter
  {
    private readonly DemoStepWriter _demo = new();
    private bool _changed;

    /// <summary>Changes only the steps file of the answer.</summary>
    public DemoWriterWith(Func<string, string> change, bool always = false)
      : this((_, proposal) => proposal with { Steps = change(proposal.Steps) }, always)
    {
    }

    public async Task<Core.Refinement.StepProposal> WriteAsync(Core.Refinement.StepPrompt prompt, CancellationToken ct = default)
    {
      var proposal = await _demo.WriteAsync(prompt, ct);
      if (_changed && !always)
      {
        return proposal;
      }

      _changed = true;
      return change(prompt, proposal);
    }
  }

  [Given("the factory runs in demo mode where no hidden scenario runs on today's code")]
  public void GivenDemoModeWhereNothingRuns() => demo.App = new DemoApp
  {
    ExtraServices = services => services.AddSingleton<Core.Verification.IScenarioBaseline, NotRunScenarioBaseline>(),
  };

  [Given("the factory runs in demo mode with a broken factory configuration")]
  public void GivenDemoModeWithABrokenConfiguration()
  {
    demo.Config = new FactoryConfigCopy();
    demo.Config.BreakFirstZoneTier();
    demo.App = new DemoApp { ConfigDirectory = demo.Config.Directory };
  }

  [Given(@"^the factory runs in demo mode where ([\w-]+) runs at autonomy ([\w-]+)$")]
  public void GivenDemoModeWithAutonomy(string runType, string autonomy)
  {
    demo.Config = new FactoryConfigCopy();
    demo.Config.Replace("run-types.yaml", $"  {runType}:\n", $"  {runType}:\n    autonomy: {autonomy}\n");
    if (autonomy == "report")
    {
      // A report verifies nothing, so it cannot ask for mutation testing (REQ-bgg8 AC7) or critic rounds (REQ-mj26 AC1);
      // no run type of the scenario needs them.
      demo.Config.Replace("run-types.yaml", "    mutationTesting: true\n    mutationThreshold: 60\n", "");
      demo.Config.Replace("run-types.yaml", "    criticRounds: 2\n", "");
    }

    demo.App = new DemoApp { ConfigDirectory = demo.Config.Directory };
  }

  [Given(@"^the factory runs in demo mode where ([\w-]+) asks for the model ""(.+)""$")]
  public void GivenDemoModeWithAModel(string runType, string model)
  {
    demo.Config = new FactoryConfigCopy();
    demo.Config.Replace("run-types.yaml", $"  {runType}:\n", $"  {runType}:\n    model: {model}\n");
    demo.App = new DemoApp { ConfigDirectory = demo.Config.Directory };
  }

  [Then(@"^""([^""]+)"" is listed for ([^""]+?) in stage (I|II|III|IV)$")]
  public void ThenIsListedFor(string action, string subject, string numeral)
  {
    _item = Assert.Single(Overview.Items, i => i.Subject == subject && i.StageNumeral == numeral);
    Assert.Equal(action, _item.Action);
  }

  [Given(@"^(\d+) runs of ([\w-]+) ended over budget today$")]
  public async Task GivenRunsEndedOverBudgetToday(int count, string runType)
  {
    var services = demo.RequireApp().Services;
    var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
    await using var db = await services.GetRequiredService<IDbContextFactory<FactoryDbContext>>().CreateDbContextAsync();
    for (var i = 0; i < count; i++)
    {
      // Read already, so only the pattern is listed, not each report (REQ-016 AC7).
      db.Runs.Add(new Run
      {
        TicketKey = "ACME-101",
        RunType = runType,
        PromptVersion = "v2",
        Executor = "fake",
        Status = RunStatus.Failed,
        Night = DateOnly.FromDateTime(now.DateTime),
        FinishedAt = now,
        ReportReadAt = now,
        Result = new RunResult { Status = ExecutionStatus.BudgetExceeded, Summary = "Stopped over the token budget." },
      });
    }

    await db.SaveChangesAsync();
  }

  [Then(@"^""([^""]+)"" is listed for ([\w-]+) under Factory$")]
  public void ThenIsListedUnderFactory(string action, string subject)
  {
    _item = Assert.Single(Overview.Items, i => i.Subject == subject && i.Stage is null);
    Assert.Equal((action, AttentionKind.CheckBudget, "implementation"), (_item.Action, _item.Kind, _item.Page));
  }

  [Then("no budget warning is listed")]
  public void ThenNoBudgetWarningIsListed() => Assert.DoesNotContain(Overview.Items, i => i.Kind == AttentionKind.CheckBudget);

  [Then("its detail is {string}")]
  public void ThenItsDetailIs(string detail) =>
    Assert.Equal(detail, (_item ?? throw new InvalidOperationException("Find an item first.")).Detail);

  [Then(@"^nothing is listed in stage (I|II|III|IV)$")]
  public void ThenNothingIsListedInStage(string numeral) => Assert.DoesNotContain(Overview.Items, i => i.StageNumeral == numeral);

  [Then(@"^the navigation shows (\d+) items? for I Refine$")]
  public void ThenTheNavigationShowsTheCount(int count) =>
    Assert.Equal(count, Overview.Stages.Single(s => (s.Numeral, s.Name) == ("I", "Refine")).Count);

  [Then("the first item is {string} with {int} problem")]
  public void ThenTheFirstItemIs(string action, int problems)
  {
    var first = Overview.Items[0];
    Assert.Equal((action, $"{problems} problem"), (first.Action, first.Detail));
  }

  [Then(@"^the ticket list shows (ACME-\d+) ""(.+)"" as not refined$")]
  public void ThenTheTicketListShows(string key, string summary)
  {
    var row = Assert.Single(Overview.Tickets, t => t.Key == key);
    Assert.Equal((summary, (RefinementState?)null), (row.Summary, row.Refinement));
  }

  [When("I open the overview page")]
  public async Task WhenIOpenTheOverviewPage()
  {
    _overview = await GetAsync<OverviewDto>("/api/overview");
    _me = await GetAsync<MeDto>("/api/me");
  }

  [When("another machine opens the overview page")]
  public async Task WhenAnotherMachineOpensTheOverviewPage()
  {
    var context = await demo.RequireApp().Server.SendAsync(c =>
    {
      c.Request.Method = "GET";
      c.Request.Path = "/api/overview";
      c.Connection.RemoteIpAddress = IPAddress.Parse("10.1.2.3");
    });
    _status = context.Response.StatusCode;
  }

  [Then("it is not signed in")]
  public void ThenItIsNotSignedIn() => Assert.Equal((int)HttpStatusCode.Unauthorized, _status);

  [When("I open the audit log page")]
  public async Task WhenIOpenTheAuditLogPage() => _audit = (await GetAsync<AuditLogDto>("/api/audit")).Entries;

  [Then(@"^I see the tickets (.+)$")]
  public void ThenISeeTheTickets(string keys) =>
    Assert.Equal(keys.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries), Overview.Tickets.Select(t => t.Key));

  [Then("I am signed in as {string}")]
  public void ThenIAmSignedInAs(string user) => Assert.Equal(user, _me!.User);

  [Then("the page shows that demo mode is active")]
  public void ThenThePageShowsThatDemoModeIsActive() => Assert.Equal("Demo", _me!.Mode);

  [Then(@"^the navigation has the stages (.+) and (.+)$")]
  public void ThenTheNavigationHasTheStages(string list, string last) =>
    Assert.Equal(list.Split(", ").Append(last), Overview.Stages.Select(s => $"{s.Numeral} {s.Name}"));

  [Then("I see an entry {string} by {string}")]
  public void ThenISeeAnEntryBy(string action, string actor) =>
    Assert.Contains(_audit!, e => (e.Action, e.Actor) == (action, actor));

  [Given("a context bundle for the demo ticket {word}")]
  public void GivenAContextBundleForTheDemoTicket(string key) => _bundle = TestBundles.For(key);

  [When("the FakeExecutor runs it")]
  public async Task WhenTheFakeExecutorRunsIt() =>
    _result = await new FakeExecutor().ExecuteAsync(_bundle!, new WorkspaceInfo("unused", "main", "base"), CancellationToken.None);

  [Then("the run succeeds")]
  public void ThenTheRunSucceeds() => Assert.Equal(ExecutionStatus.Succeeded, _result!.Status);

  [Then("the patch applies cleanly to the demo repository")]
  public async Task ThenThePatchAppliesCleanly()
  {
    using var temp = new TempDirectory();
    Git.CopyDemoRepo(temp.Path);
    var patchFile = Path.Combine(temp.Path, "change.diff");
    await File.WriteAllTextAsync(patchFile, _result!.Patch);

    var (exitCode, output) = await Git.RunAsync(temp.Path, "apply", "--check", patchFile);

    Assert.True(exitCode == 0, output);
  }

  [Then("the run is blocked with an open question")]
  public void ThenTheRunIsBlockedWithAnOpenQuestion()
  {
    Assert.Equal(ExecutionStatus.Blocked, _result!.Status);
    Assert.NotEmpty(_result.Report.OpenQuestions);
  }

  [Then("there is no patch")]
  public void ThenThereIsNoPatch() => Assert.Equal("", _result!.Patch);

  private OverviewDto Overview => _overview ?? throw new InvalidOperationException("Open the overview page first.");

  private async Task<T> GetAsync<T>(string path) =>
    (await demo.RequireApp().CreateClient().GetFromJsonAsync<T>(path, WebApiSteps.Json))!;
}
