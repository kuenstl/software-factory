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
using Factory.Executors.Fake;
using Factory.Executors.TeamCity;
using Factory.Tests.Support;

namespace Factory.Tests.Executors;

/// <summary>REQ-014 AC2, AC3, AC7–AC9 for the TeamCityExecutor, against the fake TeamCity.</summary>
public sealed class TeamCityExecutorTests : IDisposable
{
  private const string Token = "copilot-secret-value";
  private readonly TempDirectory _temp = new();
  private readonly FixedTimeProvider _time = new();
  private readonly InMemoryTeamCity _teamCity = DemoData.CreateTeamCity();
  private readonly ListAudit _audit = new();
  private readonly BundleLinks _links;

  public TeamCityExecutorTests() => _links = new BundleLinks(_time);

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
  }

  private sealed class OneSecret : ISecretProvider
  {
    public Task<string> GetSecretAsync(string name, CancellationToken ct = default) =>
      name == "copilot-token" ? Task.FromResult(Token) : throw new SecretNotFoundException(name);
  }

  private TeamCityExecutor Executor(TimeSpan? poll = null) => new(
    new OutboundWriter(DemoData.CreateJira(_time), DemoData.CreateBitbucket(_time), _teamCity, _audit),
    _teamCity, _links, new OneSecret(),
    new TeamCityExecutorOptions { OrchestratorUrl = "https://factory.example.test", PollInterval = poll ?? TimeSpan.FromSeconds(15), QueueAllowance = TimeSpan.FromMinutes(5) },
    _time,
    (delay, _) =>
    {
      _time.Advance(delay);
      return Task.CompletedTask;
    });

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
    Assert.Contains(result.Trajectory, l => l.Contains("Queued TeamCity build"));
  }

  [Fact]
  public async Task ExecuteAsync_WhenTriggering_ShouldSendTheLinkAndOnlyTheCopilotTokenAsAPassword()
  {
    DemoAgent();

    await Executor().ExecuteAsync(Bundle(), Workspace, CancellationToken.None);

    var parameters = _teamCity.ParametersOf(1_001);
    Assert.Equal([TeamCityExecutor.BundleUrlParameter, TeamCityExecutor.RunIdParameter], parameters.Keys.Order());
    Assert.StartsWith("https://factory.example.test/factory/bundles/", parameters[TeamCityExecutor.BundleUrlParameter]);
    Assert.DoesNotContain(parameters.Values, v => v.Contains(Token));
    Assert.Equal([TeamCityExecutor.TokenParameter], _teamCity.PasswordNamesOf(1_001));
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
    Assert.True(_time.GetUtcNow() - FixedTimeProvider.DefaultNow >= TimeSpan.FromMinutes(35));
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
    using var zip = new ZipArchive(new MemoryStream(TeamCityExecutor.Zip(Bundle(), Workspace, model: null)));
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
  [InlineData("shell(dotnet test)\n--allow-all")]
  [InlineData("github(create_issue)")]
  public void Arguments_WhenAPatternIsUnknownOrHasALineBreak_ShouldRefuse(string pattern) =>
    Assert.Throws<ArgumentException>(() => CopilotCli.Arguments(TestBundles.For("ACME-101").Manifest with { AllowedTools = [pattern] }, null));

  [Theory]
  [InlineData("""{"models":[{"inputTokens":10,"outputTokens":5,"cacheReadTokens":2}],"premiumRequests":3}""", 17L)]
  [InlineData("not json", null)]
  [InlineData("", null)]
  public void UsageTokens_WhenReadingTheUsageFile_ShouldSumTheTokenCounts(string json, long? expected) =>
    Assert.Equal(expected, TeamCityExecutor.UsageTokens(json));

  [Theory]
  [InlineData("http://factory.example.test", false)]
  [InlineData("https://factory.example.test", true)]
  [InlineData("http://localhost:5114", true)]
  public void AddTeamCityExecutor_WhenTheOrchestratorUrlIsClearText_ShouldRefuseUnlessLocal(string url, bool accepted)
  {
    var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection();
    var add = () => Factory.Web.Hosting.FactoryServiceCollectionExtensions.AddTeamCityExecutor(services, new TeamCityExecutorOptions { Enabled = true, OrchestratorUrl = url });

    if (accepted)
    {
      add();
    }
    else
    {
      Assert.Contains("https://", Assert.Throws<InvalidOperationException>(add).Message);
    }
  }
}
