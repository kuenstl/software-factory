using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Factory.Connectors.Fakes;
using Factory.Core.Audit;
using Factory.Core.Bundles;
using Factory.Core.Domain;
using Factory.Core.Execution;
using Factory.Core.Outbound;
using Factory.Core.Ports;
using Factory.Core.Secrets;
using Factory.Executors.BuildAgent;
using Factory.Executors.Fake;
using Factory.Tests.Support;

namespace Factory.Tests.Executors;

/// <summary>REQ-014 AC2, AC3, AC7–AC9 for the BuildAgentExecutor, against the fake TeamCity.</summary>
public sealed class BuildAgentExecutorTests : IDisposable
{
  private const string Token = "copilot-secret-value";
  private readonly TempDirectory _temp = new();
  private readonly FixedTimeProvider _time = new();
  private readonly InMemoryTeamCity _teamCity = DemoData.CreateTeamCity();
  private readonly ListAudit _audit = new();
  private readonly BundleLinks _links;

  public BuildAgentExecutorTests() => _links = new BundleLinks(_time);

  public void Dispose() => _temp.Dispose();

  private sealed class ListAudit : IAuditLog
  {
    public List<AuditEntry> Entries { get; } = [];

    public Task RecordAsync(string actor, string action, string target, string details, CancellationToken ct = default)
    {
      lock (Entries)
      {
        Entries.Add(new AuditEntry { Actor = actor, Action = action, Target = target, Details = details });
      }

      return Task.CompletedTask;
    }

    public Task<IReadOnlyList<AuditEntry>> ListAsync(int max, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<AuditEntry>>(Entries);

    public Task<AuditPage> PageAsync(long? from, int pageSize, CancellationToken ct = default) => Task.FromResult(new AuditPage(Entries, null));
  }

  private sealed class OneSecret : ISecretProvider
  {
    public Task<string> GetSecretAsync(string name, CancellationToken ct = default) =>
      name == "copilot-token" ? Task.FromResult(Token) : throw new SecretNotFoundException(name);
  }

  private BuildAgentExecutor Executor(TimeSpan? poll = null, bool sendToken = true, ISecretProvider? secrets = null) => new(
    new OutboundWriter(DemoData.CreateJira(_time), DemoData.CreateBitbucket(_time), _teamCity, _audit),
    _teamCity, _links, secrets ?? new OneSecret(),
    new BuildAgentExecutorOptions { OrchestratorUrl = "https://factory.example.test", PollInterval = poll ?? TimeSpan.FromSeconds(15), QueueAllowance = TimeSpan.FromMinutes(5), SendCopilotToken = sendToken },
    _time,
    (delay, _) =>
    {
      _time.Advance(delay);
      _onWait?.Invoke();
      return Task.CompletedTask;
    });

  private Action? _onWait;

  private ContextBundle Bundle(string ticket = "ACME-101", string version = "v2")
  {
    var folder = Path.Combine(_temp.Path, "bundle-" + ticket + version);
    var bundle = TestBundles.For(ticket);
    bundle = bundle with { Directory = folder, Prompt = "Implement it.", Manifest = bundle.Manifest with { PromptVersion = version } };
    Directory.CreateDirectory(folder);
    File.WriteAllText(Path.Combine(folder, BundleFiles.Manifest), JsonSerializer.Serialize(bundle.Manifest, BundleFiles.Json));
    File.WriteAllText(Path.Combine(folder, BundleFiles.Task), bundle.Task);
    return bundle;
  }

  private static WorkspaceInfo Workspace => new("unused", "main", "abc123");

  /// <summary>An agent that publishes the given files once the build is read.</summary>
  private void AgentPublishes(params (string Path, string Text)[] files) =>
    _teamCity.Agent = (_, _, _, _) => Task.FromResult(new SimulatedBuildResult(true, files.ToDictionary(f => f.Path, f => Encoding.UTF8.GetBytes(f.Text))));

  private void DemoAgent()
  {
    var agent = new DemoTeamCityAgent(_links);
    _teamCity.Agent = async (_, parameters, passwords, ct) =>
    {
      var (ok, artifacts) = await agent.RunAsync(parameters, passwords.Keys.ToList(), ct);
      return new SimulatedBuildResult(ok, artifacts);
    };
  }

  [Theory]
  [InlineData("run-type-model", "run-type-model")]
  [InlineData(null, null)]
  public async Task ExecuteAsync_WhenTheBuildFinishes_ShouldReportTheModelTheCliWasAskedFor(string? runTypeModel, string? expected)
  {
    DemoAgent();
    var bundle = Bundle();
    bundle = bundle with { Manifest = bundle.Manifest with { Model = runTypeModel } };

    var result = await Executor().ExecuteAsync(bundle, Workspace, CancellationToken.None);

    Assert.Equal(expected, result.Model);
  }

  [Fact]
  public async Task ExecuteAsync_WhenTheDemoAgentRunsTheBuild_ShouldReturnItsPatchTestsAndReport()
  {
    DemoAgent();

    var result = await Executor().ExecuteAsync(Bundle(), Workspace, CancellationToken.None);

    Assert.Equal(ExecutionStatus.Succeeded, result.Status);
    Assert.Equal(FakeExecutor.LoadPatch("ACME-101", "v2"), result.Patch);
    Assert.True(result.Tests.Passed > 0);
    Assert.Contains("demo TeamCity agent", result.Report.Summary);
    Assert.Equal(10_600, Assert.Single(result.TokenUsage).Tokens);
    Assert.Contains(result.Trajectory, l => l.Contains("Queued build"));
  }

  [Fact]
  public async Task ExecuteAsync_WhileTheBuildRuns_ShouldReportItsPhasesAndTheOrchestratorsNotes()
  {
    DemoAgent();
    var progress = new RecordingProgress();

    var result = await Executor().ExecuteAsync(Bundle(), Workspace, progress, CancellationToken.None);

    Assert.Equal(BuildAgentExecutor.Phases.Queueing, progress.Phases[0]);
    Assert.Equal(BuildAgentExecutor.Phases.Reading, progress.Phases[^1]);
    Assert.Contains(progress.Lines, l => l.Contains("Queued build"));
    Assert.All(progress.Lines, l => Assert.Contains(l, result.Trajectory));
  }

  [Fact]
  public async Task ExecuteAsync_WhenTriggering_ShouldSendTheLinkAndOnlyTheCopilotTokenAsAPassword()
  {
    DemoAgent();

    await Executor().ExecuteAsync(Bundle(), Workspace, CancellationToken.None);

    var parameters = _teamCity.ParametersOf(1_001);
    Assert.Equal([BuildAgentExecutor.BundleUrlParameter, BuildAgentExecutor.RunIdParameter], parameters.Keys.Order());
    Assert.StartsWith("https://factory.example.test/factory/bundles/", parameters[BuildAgentExecutor.BundleUrlParameter]);
    Assert.DoesNotContain(parameters.Values, v => v.Contains(Token));
    Assert.Equal([BuildAgentExecutor.TokenParameter], _teamCity.PasswordNamesOf(1_001));
  }

  [Fact]
  public async Task ExecuteAsync_WhenTheBuildServerHoldsTheToken_ShouldSendNoPasswordAndReadNoSecret()
  {
    // REQ-033 AC3: on GitHub Actions the Copilot token is a repository secret, never a dispatch input.
    AgentPublishes((AgentFiles.AgentExitCode, "0\n"));

    // NoSecrets throws for every name: the run gets through only if the executor reads no secret.
    var result = await Executor(sendToken: false, secrets: new NoSecrets()).ExecuteAsync(Bundle(), Workspace, CancellationToken.None);

    Assert.Contains(result.Trajectory, l => l.Contains("Queued build"));
    Assert.Empty(_teamCity.PasswordNamesOf(1_001));
    Assert.Equal([BuildAgentExecutor.BundleUrlParameter, BuildAgentExecutor.RunIdParameter], _teamCity.ParametersOf(1_001).Keys.Order());
  }

  private sealed class NoSecrets : ISecretProvider
  {
    public Task<string> GetSecretAsync(string name, CancellationToken ct = default) => throw new SecretNotFoundException(name);
  }

  [Fact]
  public async Task ExecuteAsync_WhenTriggering_ShouldAuditTheBuildWithoutTheTokenValue()
  {
    DemoAgent();

    await Executor().ExecuteAsync(Bundle(), Workspace, CancellationToken.None);

    var entry = Assert.Single(_audit.Entries, e => e.Action == OutboundWriter.BuildTrigger);
    Assert.Equal(("factory", "build 1001; password parameters: env.COPILOT_GITHUB_TOKEN"), (entry.Actor, entry.Details));
    Assert.DoesNotContain(_audit.Entries, e => e.Details.Contains(Token));
  }

  [Fact]
  public async Task ExecuteAsync_WhenTheBuildDownloadedTheBundle_ShouldLeaveNoLinkOpen()
  {
    DemoAgent();

    await Executor().ExecuteAsync(Bundle(), Workspace, CancellationToken.None);

    Assert.Equal(0, _links.Open);
  }

  [Fact]
  public async Task ExecuteAsync_WhenTheBuildNeverFinishes_ShouldTimeOutAfterTheRunTimeoutAndTheQueueAllowance()
  {
    var result = await Executor().ExecuteAsync(Bundle(), Workspace, CancellationToken.None);

    Assert.Equal(ExecutionStatus.TimedOut, result.Status);
    // Queue allowance (5) + run timeout (30) + test timeout (15).
    Assert.True(_time.GetUtcNow() - FixedTimeProvider.DefaultNow >= TimeSpan.FromMinutes(50));
  }

  [Fact]
  public async Task ExecuteAsync_WhenTheBuildNeverFinishes_ShouldCancelTheBuildAndEndItsLink()
  {
    var result = await Executor().ExecuteAsync(Bundle(), Workspace, CancellationToken.None);

    const long firstBuild = 1_001; // the fake's first build id
    Assert.Equal((ExecutionStatus.TimedOut, true, 0), (result.Status, _teamCity.WasCancelled(firstBuild), _links.Open));
    Assert.Contains(_audit.Entries, e => e.Action == OutboundWriter.BuildCancel && e.Target == $"build {firstBuild}");
  }

  [Fact]
  public async Task ExecuteAsync_WhenTheOrchestratorStopsTheRun_ShouldCancelTheBuildAndRethrow()
  {
    using var stop = new CancellationTokenSource();
    _onWait = () =>
    {
      stop.Cancel();
      stop.Token.ThrowIfCancellationRequested();
    };

    await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Executor().ExecuteAsync(Bundle(), Workspace, stop.Token));

    Assert.Equal((true, 0), (_teamCity.WasCancelled(1_001), _links.Open));
  }

  [Fact]
  public async Task ExecuteAsync_WhenTheAgentWasStoppedByItsTimeout_ShouldReturnThePatchWithoutTests()
  {
    AgentPublishes((AgentFiles.AgentExitCode, "124"), (AgentFiles.Patch, "diff --git a/x b/x\n"));

    var result = await Executor().ExecuteAsync(Bundle(), Workspace, CancellationToken.None);

    Assert.Equal((ExecutionStatus.TimedOut, "diff --git a/x b/x\n", "Not run"), (result.Status, result.Patch, result.Tests.Output));
  }

  [Fact]
  public async Task ExecuteAsync_WhenTheTestsFail_ShouldFail()
  {
    AgentPublishes((AgentFiles.AgentExitCode, "0"), (AgentFiles.Patch, "diff"), (AgentFiles.TestOutput, "Failed!  - Failed:     2, Passed:     7, Skipped:     0, Total:     9"), (AgentFiles.TestExitCode, "1"));

    var result = await Executor().ExecuteAsync(Bundle(), Workspace, CancellationToken.None);

    Assert.Equal((ExecutionStatus.Failed, 2, 7), (result.Status, result.Tests.Failed, result.Tests.Passed));
  }

  [Fact]
  public async Task ExecuteAsync_WhenNothingChangedAndTheAgentAsked_ShouldBeBlocked()
  {
    AgentPublishes((AgentFiles.AgentExitCode, "0"), (AgentFiles.Patch, ""), (AgentFiles.RunReport, "## Summary\n\nStuck.\n\n## Open questions\n\n- Which band?\n\n## Steps taken\n\n- Read the spec\n"));

    var result = await Executor().ExecuteAsync(Bundle(), Workspace, CancellationToken.None);

    Assert.Equal(ExecutionStatus.Blocked, result.Status);
    Assert.Equal(["Which band?"], result.Report.OpenQuestions);
  }

  [Fact]
  public async Task ExecuteAsync_WhenAReportOnlyRunPublishesFindingsAndNoPatch_ShouldSucceed()
  {
    AgentPublishes((AgentFiles.AgentExitCode, "0"), (AgentFiles.Patch, ""), (AgentFiles.RunReport, "## Summary\n\nFound 1 item.\n\n## Open questions\n\n- src/A.cs: swallows errors\n"),
      (AgentFiles.TestOutput, "Passed!  - Failed:     0, Passed:     9, Skipped:     0, Total:     9"), (AgentFiles.TestExitCode, "0"));
    var bundle = Bundle();
    bundle = bundle with { Manifest = bundle.Manifest with { ReportOnly = true } };

    var result = await Executor().ExecuteAsync(bundle, Workspace, CancellationToken.None);

    Assert.Equal(ExecutionStatus.Succeeded, result.Status);
    Assert.Equal(["src/A.cs: swallows errors"], result.Report.OpenQuestions);
  }

  [Fact]
  public async Task ExecuteAsync_WhenTheBuildDidNotRunTheAgent_ShouldFailWithTheBuildStatus()
  {
    AgentPublishes(("build.log", "curl: (22) 404"));

    var result = await Executor().ExecuteAsync(Bundle(), Workspace, CancellationToken.None);

    Assert.Equal(ExecutionStatus.Failed, result.Status);
    Assert.Contains("without running the agent", result.Report.Summary);
  }

  [Fact]
  public async Task ExecuteAsync_WhenTheAgentUsedMoreTokensThanTheBudget_ShouldBeBudgetExceededWithThePatch()
  {
    AgentPublishes((AgentFiles.AgentExitCode, "0"), (AgentFiles.Patch, "diff"), (AgentFiles.Usage, """{"models":[{"inputTokens":150000,"outputTokens":60000}]}"""));

    var result = await Executor().ExecuteAsync(Bundle(), Workspace, CancellationToken.None);

    Assert.Equal((ExecutionStatus.BudgetExceeded, "diff"), (result.Status, result.Patch));
  }

  [Fact]
  public void Zip_WhenBuilt_ShouldHoldBundleScriptAndArgumentsButNoSecret()
  {
    using var zip = new ZipArchive(new MemoryStream(BuildAgentExecutor.Zip(Bundle(), Workspace, model: null)));
    var names = zip.Entries.Select(e => e.FullName).ToList();
    string Read(string name)
    {
      using var reader = new StreamReader(zip.GetEntry(name)!.Open());
      return reader.ReadToEnd();
    }

    Assert.Contains("bundle/run.json", names);
    Assert.Contains(AgentFiles.Script, names);
    Assert.Equal("abc123", Read(AgentFiles.BaseCommit).Trim());
    Assert.Equal("30", Read(AgentFiles.TimeoutMinutes).Trim());
    Assert.Contains("--allow-tool=shell(dotnet test)", Read(AgentFiles.CopilotArguments).Split('\n'));
    Assert.Contains(".factory/run-report.md", Read(AgentFiles.Prompt));
    Assert.All(zip.Entries, e => Assert.DoesNotContain(Token, Read(e.FullName)));
  }

  [Theory]
  [InlineData("")]
  [InlineData("diff --git a/x b/x\n")]
  public void Zip_WhenBuilt_ShouldHoldTheStartPatchTheAgentApplies(string startPatch)
  {
    // REQ-mj26 AC4: a critic round starts from the patch so far; every other run from an empty one.
    using var zip = new ZipArchive(new MemoryStream(BuildAgentExecutor.Zip(Bundle(), Workspace with { StartPatch = startPatch }, model: null)));
    using var reader = new StreamReader(zip.GetEntry(AgentFiles.StartPatch)!.Open());

    Assert.Equal(startPatch, reader.ReadToEnd());
  }

  [Fact]
  public void Arguments_WhenTheRunIsReportOnlyAndWriteIsDenied_ShouldAllowWritingOnlyTheRunReport()
  {
    var manifest = TestBundles.For("ACME-101").Manifest with { AllowedTools = ["read", "shell(dotnet test)"], DeniedTools = ["write", "url"], ReportOnly = true };

    var args = CopilotCli.Arguments(manifest, null);

    // Deny rules win over every allow: a blanket write deny would block the run report too.
    Assert.DoesNotContain("--deny-tool=write", args);
    Assert.DoesNotContain("--allow-tool=write", args);
    Assert.Contains("--allow-tool=write(.factory/run-report.md)", args);
    Assert.Contains("--deny-tool=url", args);
  }

  [Fact]
  public void Arguments_WhenGivenTheRunTypesTools_ShouldMapThemToCliRulesAndAlwaysDenyPushing()
  {
    var manifest = TestBundles.For("ACME-101").Manifest with { AllowedTools = ["read", "write", "shell(dotnet test)", "mcp"], DeniedTools = ["url", "mcp"] };

    var args = CopilotCli.Arguments(manifest, "gpt-x");

    Assert.Contains("--allow-tool=shell(dotnet test)", args);
    Assert.Contains("--deny-tool=url", args);
    Assert.Contains("--deny-tool=shell(git push)", args);
    Assert.Contains("--secret-env-vars=COPILOT_GITHUB_TOKEN", args);
    Assert.Contains("--model=gpt-x", args);
    Assert.DoesNotContain(args, a => a.Contains("mcp)") || a.EndsWith("=mcp", StringComparison.Ordinal));
  }

  [Theory]
  [InlineData(null, "gpt-x", "--model=gpt-x")]
  [InlineData("cheap-model", "gpt-x", "--model=cheap-model")]
  [InlineData("cheap-model", null, "--model=cheap-model")]
  public void Arguments_WhenTheRunTypeNamesAModel_ShouldPreferItToTheExecutorsModel(string? runTypeModel, string? executorModel, string expected)
  {
    var manifest = TestBundles.For("ACME-101").Manifest with { Model = runTypeModel };

    var args = CopilotCli.Arguments(manifest, executorModel);

    Assert.Equal(expected, Assert.Single(args, a => a.StartsWith("--model=", StringComparison.Ordinal)));
  }

  [Theory]
  [InlineData("shell(dotnet test)\n--allow-all")]
  [InlineData("github(create_issue)")]
  public void Arguments_WhenAPatternIsUnknownOrHasALineBreak_ShouldRefuse(string pattern) =>
    Assert.Throws<ArgumentException>(() => CopilotCli.Arguments(TestBundles.For("ACME-101").Manifest with { AllowedTools = [pattern] }, null));

  [Theory]
  [InlineData("""{"models":[{"inputTokens":10,"outputTokens":5,"cacheReadTokens":2}],"premiumRequests":3}""", 17L)]
  [InlineData("not json", null)]
  [InlineData("", null)]
  public void UsageTokens_WhenReadingTheUsageFile_ShouldSumTheTokenCounts(string json, long? expected) =>
    Assert.Equal(expected, BuildAgentExecutor.UsageTokens(json));

  [Theory]
  [InlineData("http://factory.example.test", false)]
  [InlineData("https://factory.example.test", true)]
  [InlineData("http://localhost:5114", true)]
  public void AddBuildAgentExecutor_WhenTheOrchestratorUrlIsClearText_ShouldRefuseUnlessLocal(string url, bool accepted)
  {
    var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection();
    var add = () => Factory.Web.Hosting.FactoryServiceCollectionExtensions.AddBuildAgentExecutor(services, new BuildAgentExecutorOptions { Enabled = true, OrchestratorUrl = url });

    if (accepted)
    {
      add();
    }
    else
    {
      Assert.Contains("https://", Assert.Throws<InvalidOperationException>(add).Message);
    }
  }

  [Fact]
  public async Task ExecuteAsync_WhenTheBuildWaitsLongForAnAgent_ShouldStillFindItsLinkValid()
  {
    // No agent for 25 minutes: the build stays queued, then an agent picks it up and downloads the bundle.
    _onWait = () =>
    {
      if (_time.GetUtcNow() - FixedTimeProvider.DefaultNow >= TimeSpan.FromMinutes(25) && _teamCity.Agent is null)
      {
        DemoAgent();
      }
    };
    var executor = new BuildAgentExecutor(
      new OutboundWriter(DemoData.CreateJira(_time), DemoData.CreateBitbucket(_time), _teamCity, _audit), _teamCity, _links, new OneSecret(),
      new BuildAgentExecutorOptions { OrchestratorUrl = "https://factory.example.test" }, _time,
      (delay, _) =>
      {
        _time.Advance(delay);
        _onWait();
        return Task.CompletedTask;
      });

    var result = await executor.ExecuteAsync(Bundle(), Workspace, CancellationToken.None);

    Assert.Equal(ExecutionStatus.Succeeded, result.Status);
  }

  [Fact]
  public void AddBuildAgentExecutor_WhenTheLinkExpiresBeforeTheQueueAllowance_ShouldRefuse()
  {
    var options = new BuildAgentExecutorOptions { Enabled = true, LinkLifetime = TimeSpan.FromMinutes(15), QueueAllowance = TimeSpan.FromMinutes(30) };

    var error = Assert.Throws<InvalidOperationException>(() => Factory.Web.Hosting.FactoryServiceCollectionExtensions.AddBuildAgentExecutor(new Microsoft.Extensions.DependencyInjection.ServiceCollection(), options));

    Assert.Contains("LinkLifetime", error.Message);
  }

  [Fact]
  public void Arguments_WhenBuilt_ShouldAlwaysDenyUrlsAndNetworkCommandsAndTheOrchestratorsFiles()
  {
    var args = CopilotCli.Arguments(TestBundles.For("ACME-101").Manifest with { DeniedTools = [] }, null);

    Assert.Contains("--deny-tool=url", args);
    Assert.Contains("--deny-tool=shell(curl)", args);
    Assert.Contains("--deny-tool=shell(gh)", args);
    Assert.Contains("--deny-tool=write(.factory/agent/**)", args);
  }

  [Theory]
  [InlineData("url")]
  [InlineData("url(https://*.example.com)")]
  [InlineData("shell")]
  public void Arguments_WhenTheRunTypeAllowsNetworkOrAnyShell_ShouldRefuse(string allowed)
  {
    var error = Assert.Throws<ArgumentException>(() => CopilotCli.Arguments(TestBundles.For("ACME-101").Manifest with { AllowedTools = ["read", allowed] }, null));

    Assert.Contains("no network", error.Message);
  }

  [Fact]
  public void Zip_WhenThePromptIsTooLongForOneArgument_ShouldRefuseWithTheSize()
  {
    var bundle = Bundle() with { Prompt = new string('x', BuildAgentExecutor.MaxPromptBytes + 1) };

    var error = Assert.Throws<ArgumentException>(() => BuildAgentExecutor.Zip(bundle, Workspace, null));

    Assert.Contains("at most 100 KiB", error.Message);
  }

  [Fact]
  public void Zip_WhenBuilt_ShouldCarryTheTestTimeout()
  {
    using var zip = new ZipArchive(new MemoryStream(BuildAgentExecutor.Zip(Bundle(), Workspace, null, TimeSpan.FromMinutes(20))));
    using var reader = new StreamReader(zip.GetEntry(AgentFiles.TestTimeoutMinutes)!.Open());

    Assert.Equal("20", reader.ReadToEnd().Trim());
  }

  [Fact]
  public void UsageTokens_WhenTheFileAlsoHasTotals_ShouldNotCountThemTwice() =>
    Assert.Equal(250_000L, BuildAgentExecutor.UsageTokens("""{"totalTokens":250000,"models":[{"inputTokens":200000,"outputTokens":50000}]}"""));

  [Fact]
  public async Task ExecuteAsync_WhenTheBuildCouldNotStartTheAgent_ShouldSayWhyFromTheScript()
  {
    AgentPublishes((AgentFiles.AgentStderr, "The base commit abc123 is not in this checkout."));

    var result = await Executor().ExecuteAsync(Bundle(), Workspace, CancellationToken.None);

    Assert.Equal(ExecutionStatus.Failed, result.Status);
    Assert.Contains("is not in this checkout", result.Report.Summary);
  }

  [Fact]
  public async Task GetBuildAsync_WhenTheReaderGivesUpWhileTheAgentRuns_ShouldPutTheBuildBackInTheQueue()
  {
    var build = await _teamCity.TriggerBuildAsync(DemoData.AiBuildType, "main", new Dictionary<string, string>());
    _teamCity.Agent = (_, _, _, ct) => throw new OperationCanceledException(ct);

    await Assert.ThrowsAsync<OperationCanceledException>(() => _teamCity.GetBuildAsync(build.Id));
    AgentPublishes((AgentFiles.AgentExitCode, "0"));
    var again = await _teamCity.GetBuildAsync(build.Id);

    Assert.Equal(BuildState.Finished, again!.State);
  }
}
