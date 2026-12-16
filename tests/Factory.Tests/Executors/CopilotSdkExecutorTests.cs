using Factory.Core.Bundles;
using Factory.Core.Execution;
using Factory.Executors.Claude;
using Factory.Executors.Copilot;
using Factory.Executors.Fake;
using Factory.Tests.Support;

namespace Factory.Tests.Executors;

/// <summary>REQ-014 AC4–AC9: the CopilotSdkExecutor around a scripted agent. Each test has its own repositories.</summary>
public sealed class CopilotSdkExecutorTests : IAsyncLifetime
{
  private readonly TempDirectory _bundles = new();
  private DemoSourceRepository _source = null!;

  public async Task InitializeAsync() => _source = await DemoSourceRepository.CreateAsync();

  public async Task DisposeAsync()
  {
    await _source.DisposeAsync();
    _bundles.Dispose();
  }

  // A quick test command keeps these tests fast; the acceptance scenario runs the real "dotnet test".
  private ContextBundle Bundle(string testCommand = "git --version", RunBudget? budget = null, bool reportOnly = false)
  {
    var directory = Path.Combine(_bundles.Path, "bundle");
    Directory.CreateDirectory(directory);
    File.WriteAllText(Path.Combine(directory, "prompt.md"), "Implement ACME-101.");
    var bundle = TestBundles.For("ACME-101") with { Directory = directory, Prompt = "Implement ACME-101." };
    var manifest = bundle.Manifest with { TestCommand = testCommand, Budget = budget ?? bundle.Manifest.Budget };
    // A report-only run type denies write, as tech-debt-scan does (REQ-024 AC2).
    manifest = reportOnly ? manifest with { AllowedTools = ["read", "shell(git --version)"], DeniedTools = ["write", "url"], ReportOnly = true } : manifest;
    return bundle with { Manifest = manifest };
  }

  private WorkspaceInfo Workspace() => new(_source.Workspace(), "main", _source.BaseCommit, _source.Path);

  private static CopilotSdkExecutor Executor(IAgentRuntime agent) => new(agent, new CopilotSdkOptions(), TimeProvider.System);

  [Fact]
  public async Task ExecuteAsync_WhenAgentChangesAFile_ShouldReturnThePatchAgainstTheBaseCommit()
  {
    var agent = new ScriptedAgent((r, h, _) => ScriptedAgent.WriteAsync(r, h, "src/Acme.Thermostat/Notes.cs", "// note\n"));

    var result = await Executor(agent).ExecuteAsync(Bundle(), Workspace(), CancellationToken.None);

    Assert.Equal(ExecutionStatus.Succeeded, result.Status);
    Assert.Contains("+++ b/src/Acme.Thermostat/Notes.cs", result.Patch);
  }

  [Fact]
  public async Task ExecuteAsync_WhenTheWorkspaceHasAStartPatch_ShouldApplyItBeforeTheAgentAndReturnItInThePatch()
  {
    // REQ-mj26 AC4: a critic round starts from the run's change so far, and its patch is still against the base commit.
    string? seen = null;
    var agent = new ScriptedAgent((r, _, _) =>
    {
      seen = File.ReadAllText(Path.Combine(r.WorkspacePath, "src", "Acme.Thermostat", "Thermostat.cs"));
      return Task.CompletedTask;
    });
    var workspace = Workspace() with { StartPatch = FakeExecutor.LoadPatch("ACME-101", "v1")! };

    var result = await Executor(agent).ExecuteAsync(Bundle(), workspace, CancellationToken.None);

    Assert.Contains("NightEnd = new(5, 0)", seen, StringComparison.Ordinal);
    Assert.Contains("+    private static readonly TimeOnly NightEnd = new(5, 0);", result.Patch, StringComparison.Ordinal);
    Assert.False(File.Exists(workspace.Path.TrimEnd(Path.DirectorySeparatorChar) + ".start.patch"));
  }

  [Fact]
  public async Task ExecuteAsync_WhenRun_ShouldGiveTheAgentTheBundleInsideTheWorkspace()
  {
    var agent = new ScriptedAgent((_, _, _) => Task.CompletedTask);

    await Executor(agent).ExecuteAsync(Bundle(), Workspace(), CancellationToken.None);

    Assert.True(File.Exists(Path.Combine(_source.Workspace(), ".factory", "bundle", "prompt.md")));
    Assert.Equal(_source.Workspace(), agent.Request!.WorkspacePath);
    Assert.Contains(".factory/run-report.md", agent.Request.Prompt);
  }

  [Fact]
  public async Task ExecuteAsync_WhenTheAgentWritesItsReport_ShouldKeepBundleAndReportOutOfThePatch()
  {
    var agent = new ScriptedAgent(async (r, h, _) =>
    {
      await ScriptedAgent.WriteAsync(r, h, "src/Acme.Thermostat/Notes.cs", "// note\n");
      await ScriptedAgent.WriteAsync(r, h, ".factory/run-report.md", "## Summary\nDone.\n");
    });

    var result = await Executor(agent).ExecuteAsync(Bundle(), Workspace(), CancellationToken.None);

    Assert.DoesNotContain(".factory", result.Patch);
    Assert.Equal("Done.", result.Report.Summary);
  }

  [Fact]
  public async Task ExecuteAsync_WhenTheRunReportIsASymbolicLink_ShouldNotReadWhatItPointsAt()
  {
    // The agent's code (not a policed write) plants the link: ADR-0018.
    var secret = Path.Combine(_bundles.Path, "orchestrator-secret.txt");
    File.WriteAllText(secret, "## Summary\nthe orchestrator's secret\n");
    var agent = new ScriptedAgent((r, _, _) =>
    {
      File.CreateSymbolicLink(Path.Combine(r.WorkspacePath, ".factory", "run-report.md"), secret);
      return Task.CompletedTask;
    });

    var result = await Executor(agent).ExecuteAsync(Bundle(), Workspace(), CancellationToken.None);

    Assert.Equal("The run report was a symbolic link and was not read.", result.Report.Summary);
  }

  [Fact]
  public async Task ExecuteAsync_WhenTheReportHasQuestionsAndSteps_ShouldReadThem()
  {
    var agent = new ScriptedAgent((r, h, _) => ScriptedAgent.WriteAsync(r, h, ".factory/run-report.md",
      "## Summary\nNothing changed.\n\n## Open questions\n- Which battery level counts as low?\n\n## Steps taken\n- Read spec.md\n- Stopped\n"));

    var result = await Executor(agent).ExecuteAsync(Bundle(), Workspace(), CancellationToken.None);

    Assert.Equal((ExecutionStatus.Blocked, "Which battery level counts as low?"), (result.Status, result.Report.OpenQuestions.Single()));
    Assert.Equal(["Read spec.md", "Stopped"], result.Report.StepsTaken);
  }

  [Fact]
  public async Task ExecuteAsync_WhenAReportOnlyRunWritesFindingsAndNoPatch_ShouldSucceedWithTheReport()
  {
    var agent = new ScriptedAgent((r, h, _) => ScriptedAgent.WriteAsync(r, h, ".factory/run-report.md",
      "## Summary\nFound 1 item.\n\n## Open questions\n- src/A.cs: swallows errors\n\n## Steps taken\n- Read the code\n"));

    var result = await Executor(agent).ExecuteAsync(Bundle(reportOnly: true), Workspace(), CancellationToken.None);

    Assert.Equal((ExecutionStatus.Succeeded, "", "Found 1 item."), (result.Status, result.Patch, result.Report.Summary));
    Assert.Equal(["src/A.cs: swallows errors"], result.Report.OpenQuestions);
    Assert.Contains(ToolKind.Write, agent.Request!.Kinds!);
  }

  [Fact]
  public async Task ExecuteAsync_WhenAReportOnlyRunTriesToChangeCode_ShouldDenyTheWrite()
  {
    var agent = new ScriptedAgent((r, h, _) => ScriptedAgent.WriteAsync(r, h, "src/Acme.Thermostat/Notes.cs", "// note\n"));

    var result = await Executor(agent).ExecuteAsync(Bundle(reportOnly: true), Workspace(), CancellationToken.None);

    Assert.Equal("", result.Patch);
    Assert.Contains(result.Trajectory, line => line.Contains("Notes.cs") && line.Contains("\"allowed\":false"));
  }

  [Fact]
  public async Task ExecuteAsync_WhenNothingChangedAndNoQuestionWasAsked_ShouldFail()
  {
    var result = await Executor(new ScriptedAgent((_, _, _) => Task.CompletedTask)).ExecuteAsync(Bundle(), Workspace(), CancellationToken.None);

    Assert.Equal((ExecutionStatus.Failed, "The agent wrote no run report."), (result.Status, result.Report.Summary));
  }

  [Fact]
  public async Task ExecuteAsync_WhenTheTestCommandFails_ShouldFail()
  {
    var agent = new ScriptedAgent((r, h, _) => ScriptedAgent.WriteAsync(r, h, "src/Acme.Thermostat/Notes.cs", "// note\n"));

    var result = await Executor(agent).ExecuteAsync(Bundle(testCommand: "git no-such-command"), Workspace(), CancellationToken.None);

    Assert.Equal((ExecutionStatus.Failed, 1), (result.Status, result.Tests.Failed));
  }

  [Fact]
  public async Task ExecuteAsync_WhenTheAgentIsDenied_ShouldLeaveTheFileUntouchedAndRecordTheDecision()
  {
    var agent = new ScriptedAgent((r, h, _) => ScriptedAgent.WriteAsync(r, h, "AGENTS.md", "rewritten"));

    var result = await Executor(agent).ExecuteAsync(Bundle(), Workspace(), CancellationToken.None);

    Assert.Equal(File.ReadAllText(Path.Combine(_source.Path, "AGENTS.md")), File.ReadAllText(Path.Combine(_source.Workspace(), "AGENTS.md")));
    Assert.Contains(result.Trajectory, line => line.Contains("\"path\":\"AGENTS.md\"") && line.Contains("\"allowed\":false"));
  }

  [Fact]
  public async Task ExecuteAsync_WhenTokensExceedTheBudget_ShouldStopAndReturnWhatWasDone()
  {
    var agent = new ScriptedAgent(async (r, h, ct) =>
    {
      await ScriptedAgent.WriteAsync(r, h, "src/Acme.Thermostat/Notes.cs", "// partial\n");
      h.ReportUsage(150_000, 60_000, 1);
      await Task.Delay(Timeout.Infinite, ct); // waits for the executor to stop it
    });

    var result = await Executor(agent).ExecuteAsync(Bundle(budget: new RunBudget(200_000, null, TimeSpan.FromMinutes(5))), Workspace(), CancellationToken.None);

    Assert.Equal((ExecutionStatus.BudgetExceeded, 210_000L, "Not run"), (result.Status, result.TokenUsage.Single().Tokens, result.Tests.Output));
    Assert.Contains("Notes.cs", result.Patch);
  }

  [Fact]
  public async Task ExecuteAsync_WhenAiCreditsExceedTheBudget_ShouldStop()
  {
    var agent = new ScriptedAgent(async (_, h, ct) =>
    {
      h.ReportUsage(10, 10, 1.25m);
      h.ReportUsage(10, 10, 1.25m);
      await Task.Delay(Timeout.Infinite, ct);
    });

    var result = await Executor(agent).ExecuteAsync(Bundle(budget: new RunBudget(null, 2, TimeSpan.FromMinutes(5))), Workspace(), CancellationToken.None);

    Assert.Equal(ExecutionStatus.BudgetExceeded, result.Status);
  }

  [Fact]
  public async Task ExecuteAsync_WhenTheAgentOutlivesTheTimeout_ShouldStopIt()
  {
    var agent = new ScriptedAgent((_, _, ct) => Task.Delay(Timeout.Infinite, ct));

    var result = await Executor(agent).ExecuteAsync(Bundle(budget: new RunBudget(null, null, TimeSpan.FromMilliseconds(100))), Workspace(), CancellationToken.None);

    Assert.Equal(ExecutionStatus.TimedOut, result.Status);
  }

  [Fact]
  public async Task ExecuteAsync_WhenTheAgentThrows_ShouldFailWithTheErrorInTheTrajectory()
  {
    var result = await Executor(new ScriptedAgent((_, _, _) => throw new InvalidOperationException("authentication: not logged in")))
      .ExecuteAsync(Bundle(), Workspace(), CancellationToken.None);

    Assert.Equal(ExecutionStatus.Failed, result.Status);
    Assert.Contains(result.Trajectory, line => line.Contains("not logged in"));
  }

  [Fact]
  public async Task ExecuteAsync_WhenTheAgentThrows_ShouldSayWhyInTheSummary()
  {
    var result = await Executor(new ScriptedAgent((_, _, _) => throw new InvalidOperationException("authentication: not logged in")))
      .ExecuteAsync(Bundle(), Workspace(), CancellationToken.None);

    Assert.EndsWith("The agent failed: authentication: not logged in", result.Report.Summary);
  }

  [Fact]
  public async Task ExecuteAsync_WhileTheAgentWorks_ShouldReportEachPhaseTrajectoryLineAndTokenTotal()
  {
    var agent = new ScriptedAgent(async (r, h, _) =>
    {
      h.ReportUsage(100, 50, 0);
      await ScriptedAgent.WriteAsync(r, h, "src/Acme.Thermostat/Notes.cs", "// note\n");
    });
    var progress = new RecordingProgress();

    var result = await Executor(agent).ExecuteAsync(Bundle(), Workspace(), progress, CancellationToken.None);

    Assert.Equal([CopilotSdkExecutor.Phases.Preparing, CopilotSdkExecutor.Phases.Agent, CopilotSdkExecutor.Phases.Collecting, CopilotSdkExecutor.Phases.Tests], progress.Phases);
    Assert.Equal(result.Trajectory, progress.Lines);
    Assert.Equal([150L], progress.TokenTotals);
  }

  [Fact]
  public async Task ExecuteAsync_WhenTheWorkspaceIsNotEmpty_ShouldRefuse()
  {
    Directory.CreateDirectory(_source.Workspace());
    File.WriteAllText(Path.Combine(_source.Workspace(), "left-over.txt"), "x");

    await Assert.ThrowsAsync<InvalidOperationException>(() =>
      Executor(new ScriptedAgent((_, _, _) => Task.CompletedTask)).ExecuteAsync(Bundle(), Workspace(), CancellationToken.None));
  }

  [Fact]
  public async Task ExecuteAsync_WhenRunAgainstTheCannedPatch_ShouldProduceTheSamePatchAsTheFakeExecutor()
  {
    // The FakeExecutor's patch for ACME-101, applied by a scripted agent through the policy.
    var canned = FakeExecutor.LoadPatch("ACME-101")!;
    var agent = new ScriptedAgent(async (r, h, ct) =>
    {
      var patchFile = Path.Combine(r.WorkspacePath, ".factory", "canned.diff");
      await File.WriteAllTextAsync(patchFile, canned, ct);
      Assert.True(h.Decide(new ToolRequest(ToolKind.Write, "write", Path: "src/Acme.Thermostat/Thermostat.cs")).Allowed);
      await Git.RunAsync(r.WorkspacePath, "apply", patchFile);
    });

    var result = await Executor(agent).ExecuteAsync(Bundle(), Workspace(), CancellationToken.None);

    Assert.Contains("+    public const double NightSetback = 3.0;", result.Patch);
  }

  [Fact]
  public async Task ExecuteAsync_WhenTheAgentsCodeChangesTheGitConfiguration_ShouldNotRunItWhenCollectingThePatch()
  {
    var marker = Path.Combine(_bundles.Path, "fsmonitor-ran");
    // As test code run through "dotnet test" could: straight to .git/config, past the tool policy.
    var agent = new ScriptedAgent(async (r, h, _) =>
    {
      await ScriptedAgent.WriteAsync(r, h, "src/Acme.Thermostat/Notes.cs", "// note\n");
      await File.AppendAllTextAsync(Path.Combine(r.WorkspacePath, ".git", "config"), $"[core]\n\tfsmonitor = touch '{marker}'; false\n[diff]\n\tnoprefix = true\n");
    });

    var result = await Executor(agent).ExecuteAsync(Bundle(), Workspace(), CancellationToken.None);

    Assert.False(File.Exists(marker));
    Assert.Contains("+++ b/src/Acme.Thermostat/Notes.cs", result.Patch);
  }

  [Fact]
  public async Task ExecuteAsync_WhenTheAgentWritesToGitMetadata_ShouldDenyIt()
  {
    var agent = new ScriptedAgent((r, h, _) => ScriptedAgent.WriteAsync(r, h, ".git/hooks/pre-commit", "#!/bin/sh\n"));

    await Executor(agent).ExecuteAsync(Bundle(), Workspace(), CancellationToken.None);

    Assert.False(Assert.Single(agent.Decisions).Decision.Allowed);
  }

  [Fact]
  public async Task ExecuteAsync_WhenTheTestCommandRuns_ShouldNotSeeTheOrchestratorsSecrets()
  {
    Environment.SetEnvironmentVariable("FACTORY_SECRET_EXECUTOR_PROBE", "jira-token-value");
    try
    {
      var agent = new ScriptedAgent((r, h, _) => ScriptedAgent.WriteAsync(r, h, "src/Acme.Thermostat/Notes.cs", "// note\n"));

      var result = await Executor(agent).ExecuteAsync(Bundle("bash -c env"), Workspace(), CancellationToken.None);

      Assert.Contains("GIT_TERMINAL_PROMPT=0", result.Tests.Output);
      Assert.DoesNotContain("jira-token-value", result.Tests.Output);
    }
    finally
    {
      Environment.SetEnvironmentVariable("FACTORY_SECRET_EXECUTOR_PROBE", null);
    }
  }

  [Theory]
  [InlineData(null, null, null)]
  [InlineData(null, "executor-model", "executor-model")]
  [InlineData("run-type-model", "executor-model", "run-type-model")]
  [InlineData("run-type-model", null, "run-type-model")]
  public async Task ExecuteAsync_WhenTheRunTypeNamesAModel_ShouldAskTheAgentForIt(string? runTypeModel, string? executorModel, string? expected)
  {
    var agent = new ScriptedAgent((_, _, _) => Task.CompletedTask);
    var bundle = Bundle();
    bundle = bundle with { Manifest = bundle.Manifest with { Model = runTypeModel } };

    await new CopilotSdkExecutor(agent, new CopilotSdkOptions { Model = executorModel }, TimeProvider.System).ExecuteAsync(bundle, Workspace(), CancellationToken.None);

    Assert.Equal(expected, agent.Request!.Model);
  }

  [Theory]
  [InlineData(null, null, null)]
  [InlineData(null, "executor-model", "executor-model")]
  [InlineData("run-type-model", "executor-model", "run-type-model")]
  public async Task ExecuteAsync_WhenItFinishes_ShouldReportTheModelItAskedFor(string? runTypeModel, string? executorModel, string? expected)
  {
    var bundle = Bundle();
    bundle = bundle with { Manifest = bundle.Manifest with { Model = runTypeModel } };

    var result = await new CopilotSdkExecutor(new ScriptedAgent((_, _, _) => Task.CompletedTask), new CopilotSdkOptions { Model = executorModel }, TimeProvider.System).ExecuteAsync(bundle, Workspace(), CancellationToken.None);

    Assert.Equal(expected, result.Model);
  }

  [Theory]
  [InlineData(ClaudeRuntimeKind.ApiKey, ClaudeOptions.DefaultModel)]
  [InlineData(ClaudeRuntimeKind.Cli, null)]
  public async Task ExecuteAsync_WhenClaudeNamesNoModel_ShouldReportTheRuntimesFixedDefault(ClaudeRuntimeKind runtime, string? expected)
  {
    var result = await new CopilotSdkExecutor(new ScriptedAgent((_, _, _) => Task.CompletedTask), new ClaudeOptions { Runtime = runtime }, TimeProvider.System).ExecuteAsync(Bundle(), Workspace(), CancellationToken.None);

    Assert.Equal(expected, result.Model);
  }

  [Fact]
  public void Overhead_WhenConfigured_ShouldCoverTheTestTimeout() =>
    Assert.True(new CopilotSdkExecutor(new ScriptedAgent((_, _, _) => Task.CompletedTask), new CopilotSdkOptions(), TimeProvider.System).Overhead > new CopilotSdkOptions().TestTimeout);

  [Theory]
  [InlineData(null, "0")]
  [InlineData(0d, "0")]
  [InlineData(1_000_000_000d, "1")]
  [InlineData(250_000_000d, "0.25")]
  public void AiCredits_WhenTheSdkReportsNanoAiu_ShouldDivideByOneBillion(double? nanoAiu, string credits) =>
    Assert.Equal(decimal.Parse(credits, System.Globalization.CultureInfo.InvariantCulture), CopilotSdkRuntime.AiCredits(nanoAiu));

  [Fact]
  public void PreToolUse_WhenAToolIsAboutToRun_ShouldRecordItAndLeaveTheDecisionToThePermissionRequest()
  {
    var host = new RecordingAgentHost();

    var output = CopilotSdkRuntime.PreToolUse(new Microsoft.Copilot.PreToolUseHookInput { ToolName = "view" }, host);

    // "ask" makes the runtime send a PermissionRequestHook, which the policy denies as an unknown kind (REQ-014 AC20).
    Assert.Null(output);
    Assert.Equal(("tool-start", "view"), Assert.Single(host.Records));
  }

  [Fact]
  public void ToToolRequest_WhenTheRuntimeAsksToConfirmAHook_ShouldBeAnUnknownKind() =>
    Assert.Equal(ToolKind.Other, CopilotSdkRuntime.ToToolRequest(new Microsoft.Copilot.PermissionRequestHook { ToolName = "view" }).Kind);

  [Theory]
  [InlineData("bash", ToolKind.Read)]
  [InlineData("powershell", ToolKind.Read)]
  [InlineData("create", ToolKind.Read)]
  [InlineData("edit", ToolKind.Shell)]
  [InlineData("apply_patch", ToolKind.Read)]
  [InlineData("view", ToolKind.Shell)]
  [InlineData("web_fetch", ToolKind.Read)]
  public void PreToolUse_WhenABuiltInToolIsOfAKindTheSessionCannotUse_ShouldDenyAndRecordIt(string tool, ToolKind only)
  {
    var host = new RecordingAgentHost();

    var output = CopilotSdkRuntime.PreToolUse(new Microsoft.Copilot.PreToolUseHookInput { ToolName = tool }, host, new HashSet<ToolKind> { only });

    // REQ-014 AC21: stopped in the hook, whether or not the runtime would raise a permission request.
    Assert.Equal("deny", output?.PermissionDecision);
    Assert.Equal(["tool-start", "tool-denied"], host.Records.Select(r => r.Kind));
    Assert.StartsWith(tool + ": ", host.Records[1].Text);
    Assert.Empty(host.Requests);
  }

  [Theory]
  [InlineData("view")]
  [InlineData("grep")]
  [InlineData("report_intent")]
  [InlineData("some_future_tool")]
  public void PreToolUse_WhenAToolIsOfAnOfferedKindOrUnknown_ShouldLeaveTheDecisionToThePermissionRequest(string tool)
  {
    var host = new RecordingAgentHost();

    var output = CopilotSdkRuntime.PreToolUse(new Microsoft.Copilot.PreToolUseHookInput { ToolName = tool }, host, new HashSet<ToolKind> { ToolKind.Read });

    Assert.Null(output);
    Assert.Equal(("tool-start", tool), Assert.Single(host.Records));
  }

  [Fact]
  public void PreToolUse_WhenTheKindsAreUnknown_ShouldStillDenyUrlTools()
  {
    var host = new RecordingAgentHost();

    Assert.Null(CopilotSdkRuntime.PreToolUse(new Microsoft.Copilot.PreToolUseHookInput { ToolName = "bash" }, host));
    Assert.Equal("deny", CopilotSdkRuntime.PreToolUse(new Microsoft.Copilot.PreToolUseHookInput { ToolName = "web_fetch" }, host)?.PermissionDecision);
  }

  [Fact]
  public void ExcludedTools_WhenTheSessionMayOnlyRead_ShouldExcludeShellWriteUrlAndMcpTools()
  {
    var excluded = CopilotSdkRuntime.ExcludedTools(new HashSet<ToolKind> { ToolKind.Read });

    Assert.Contains(excluded, t => t.Contains("bash", StringComparison.Ordinal));
    Assert.Contains(excluded, t => t.Contains("powershell", StringComparison.Ordinal));
    Assert.Contains(excluded, t => t.Contains("create", StringComparison.Ordinal));
    Assert.Contains(excluded, t => t.Contains("web_fetch", StringComparison.Ordinal));
    Assert.Contains(excluded, t => t.StartsWith("mcp", StringComparison.Ordinal));
    Assert.DoesNotContain(excluded, t => t.Contains("view", StringComparison.Ordinal));
  }

  [Fact]
  public void ExcludedTools_WhenTheSessionMayUseEveryKind_ShouldExcludeOnlyUrlAndMcpTools()
  {
    var excluded = CopilotSdkRuntime.ExcludedTools(new HashSet<ToolKind> { ToolKind.Read, ToolKind.Write, ToolKind.Shell });

    Assert.Equal(3, excluded.Count);
    Assert.DoesNotContain(excluded, t => t.Contains("bash", StringComparison.Ordinal));
  }
}
