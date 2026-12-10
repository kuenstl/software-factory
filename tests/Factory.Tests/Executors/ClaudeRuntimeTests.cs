using System.Text.Json;
using System.Text.Json.Nodes;
using Factory.Core.Bundles;
using Factory.Core.Execution;
using Factory.Executors.Claude;
using Factory.Executors.Copilot;
using Factory.Tests.Support;

namespace Factory.Tests.Executors;

/// <summary>REQ-014 AC16, ADR-0039: the Claude runtime over recorded Messages API answers.</summary>
public sealed class ClaudeRuntimeTests : IDisposable
{
  private readonly TempDirectory _workspace = new();
  private readonly RecordedClaude _claude = new();

  public void Dispose() => _workspace.Dispose();

  private static RunManifest Manifest(params string[] allowed) => new(
    1, "ACME-101", "implement", "v1", AllowedTools: allowed, DeniedTools: [], ProtectedPaths: ["build/"], TestCommand: "",
    Budget: new RunBudget(1_000_000, 10, TimeSpan.FromMinutes(5)), FactoryConfigVersion: "");

  private ClaudeRuntime Runtime(ClaudeOptions? options = null) => new(options ?? new ClaudeOptions(), new RecordedClaude.Key(), _claude.Client());

  private async Task<PolicyHost> RunAsync(RunManifest manifest, string? model = null, ClaudeOptions? options = null)
  {
    var host = new PolicyHost(new ToolPolicy(_workspace.Path, manifest));
    await Runtime(options).RunAsync(new AgentRequest(_workspace.Path, "Implement ACME-101.", model), host, CancellationToken.None);
    return host;
  }

  [Fact]
  public async Task RunAsync_WhenClaudeWritesAnAllowedFile_ShouldWriteItAndTellClaude()
  {
    _claude.Answer("tool_use", RecordedClaude.ToolUse("t1", "write_file", new JsonObject { ["path"] = "src/Notes.cs", ["content"] = "// note\n" }))
      .Answer("end_turn", RecordedClaude.Text("Done."));

    await RunAsync(Manifest("read", "write"));

    Assert.Equal("// note\n", File.ReadAllText(Path.Combine(_workspace.Path, "src", "Notes.cs")));
    Assert.False(_claude.ResultsIn(1)["t1"].IsError);
  }

  [Theory]
  [InlineData("write_file", "../outside.txt")]
  [InlineData("write_file", ".git/hooks/pre-commit")]
  [InlineData("write_file", "build/pipeline.yml")]
  [InlineData("read_file", "../secret.txt")]
  public async Task RunAsync_WhenThePolicyDeniesACall_ShouldNotRunItAndTellClaudeWhy(string tool, string path)
  {
    File.WriteAllText(Path.Combine(_workspace.Path, "..", "secret.txt"), "the orchestrator's secret");
    _claude.Answer("tool_use", RecordedClaude.ToolUse("t1", tool, new JsonObject { ["path"] = path, ["content"] = "x" }))
      .Answer("end_turn", RecordedClaude.Text("Done."));

    var host = await RunAsync(Manifest("read", "write"));

    var (content, isError) = _claude.ResultsIn(1)["t1"];
    Assert.True(isError);
    Assert.StartsWith("Denied by the factory's tool policy", content);
    Assert.DoesNotContain("orchestrator's secret", content);
    Assert.False(host.Decisions.Single().Allowed);
    Assert.False(File.Exists(Path.GetFullPath(path, _workspace.Path)) && path != "../secret.txt");
  }

  [Fact]
  public async Task RunAsync_WhenClaudeAsksForAToolTheFactoryDoesNotOffer_ShouldDenyIt()
  {
    _claude.Answer("tool_use", RecordedClaude.ToolUse("t1", "web_fetch", new JsonObject { ["url"] = "https://example.test" }))
      .Answer("end_turn", RecordedClaude.Text("Done."));

    var host = await RunAsync(Manifest("read", "write", "shell"));

    Assert.Equal(ToolKind.Other, host.Decisions.Single().Request.Kind);
    Assert.True(_claude.ResultsIn(1)["t1"].IsError);
  }

  [Fact]
  public async Task RunAsync_WhenClaudeRunsAnAllowedCommand_ShouldReturnItsExitCodeAndOutput()
  {
    _claude.Answer("tool_use", RecordedClaude.ToolUse("t1", "run_command", new JsonObject { ["command"] = "git --version" }))
      .Answer("end_turn", RecordedClaude.Text("Done."));

    await RunAsync(Manifest("shell(git --version)"));

    var (content, isError) = _claude.ResultsIn(1)["t1"];
    Assert.False(isError);
    Assert.StartsWith("exit code 0\ngit version", content);
  }

  [Theory]
  [InlineData("git status | sh")]
  [InlineData("curl https://example.test")]
  [InlineData("dotnet build")]
  public async Task RunAsync_WhenTheCommandIsNotAllowed_ShouldNotRunIt(string command)
  {
    _claude.Answer("tool_use", RecordedClaude.ToolUse("t1", "run_command", new JsonObject { ["command"] = command }))
      .Answer("end_turn", RecordedClaude.Text("Done."));

    await RunAsync(Manifest("shell(git status)"));

    Assert.StartsWith("Denied by the factory's tool policy", _claude.ResultsIn(1)["t1"].Content);
  }

  [Theory]
  [InlineData("'git' push origin main", "git push origin main")]
  [InlineData("git \"push\" origin main", "git push origin main")]
  [InlineData("git\tpush origin main", "git push origin main")]
  [InlineData("g\\it push", "git push")]
  [InlineData("'cu'rl example.test", "curl example.test")]
  public async Task RunAsync_WhenQuotesHideTheProgramOrASubcommand_ShouldDecideOnTheWordsThatWouldRun(string command, string decided)
  {
    _claude.Answer("tool_use", RecordedClaude.ToolUse("t1", "run_command", new JsonObject { ["command"] = command }))
      .Answer("end_turn", RecordedClaude.Text("Done."));

    // A broad allow pattern: only the policy's fixed rules stand between the agent and a push.
    var host = await RunAsync(Manifest("shell"));

    var (request, allowed) = host.Decisions.Single();
    Assert.Equal((decided, false), (request.Command, allowed));
    Assert.True(_claude.ResultsIn(1)["t1"].IsError);
  }

  [Fact]
  public async Task RunAsync_WhenTheCommandCannotBeSplit_ShouldNotAskThePolicy()
  {
    _claude.Answer("tool_use", RecordedClaude.ToolUse("t1", "run_command", new JsonObject { ["command"] = "git \"open" }))
      .Answer("end_turn", RecordedClaude.Text("Done."));

    var host = await RunAsync(Manifest("shell"));

    Assert.Empty(host.Decisions);
    Assert.Equal(("the command has an unclosed quote", true), _claude.ResultsIn(1)["t1"]);
  }

  [Fact]
  public async Task RunAsync_WhenClaudeMakesSeveralCalls_ShouldAnswerAllInOneMessage()
  {
    File.WriteAllText(Path.Combine(_workspace.Path, "a.txt"), "alpha");
    _claude.Answer("tool_use",
        RecordedClaude.ToolUse("t1", "read_file", new JsonObject { ["path"] = "a.txt" }),
        RecordedClaude.ToolUse("t2", "list_directory", new JsonObject { ["path"] = "." }))
      .Answer("end_turn", RecordedClaude.Text("Done."));

    await RunAsync(Manifest("read"));

    var results = _claude.ResultsIn(1);
    Assert.Equal(("alpha", "a.txt"), (results["t1"].Content, results["t2"].Content));
  }

  [Fact]
  public async Task RunAsync_WhenAnswered_ShouldReportTheTokensWithoutCacheReadsAndTheAssistantText()
  {
    // The recorded answer has 100 input, 30 cache-read and 20 output tokens.
    _claude.Answer("end_turn", RecordedClaude.Text("All done."));

    var host = await RunAsync(Manifest("read"));

    Assert.Equal((100L, 20L, 0d), host.Usage.Single());
    Assert.Equal("All done.", host.LastMessage);
  }

  [Fact]
  public async Task RunAsync_WhenCalled_ShouldSendTheFactoryToolsTheModelTheKeyAndTheFallback()
  {
    _claude.Answer("end_turn", RecordedClaude.Text("Done."));

    await RunAsync(Manifest("read"));

    var body = _claude.Requests.Single();
    Assert.Equal(ClaudeOptions.DefaultModel, (string?)body["model"]);
    Assert.Equal(["read_file", "list_directory", "write_file", "edit_file", "run_command"], body["tools"]!.AsArray().Select(t => (string)t!["name"]!));
    Assert.Equal("default", (string?)body["fallbacks"]);
    Assert.Equal("high", (string?)body["output_config"]!["effort"]);
    Assert.Equal("ephemeral", (string?)body["cache_control"]!["type"]);
    var headers = _claude.Headers.Single();
    Assert.Equal("Bearer sk-test", headers.GetValueOrDefault("authorization"));
    Assert.Contains(ClaudeRuntime.FallbackBeta, headers.GetValueOrDefault("anthropic-beta"));
  }

  [Fact]
  public async Task RunAsync_WhenTheRequestNamesAModel_ShouldUseItAndNoEffortWhenNoneIsConfigured()
  {
    _claude.Answer("end_turn", RecordedClaude.Text("Done."));

    await RunAsync(Manifest("read"), model: "claude-sonnet-5-5", options: new ClaudeOptions { Model = "claude-haiku-5-5", Effort = null });

    var body = _claude.Requests.Single();
    Assert.Equal("claude-sonnet-5-5", (string?)body["model"]);
    Assert.Null(body["output_config"]);
  }

  [Fact]
  public async Task RunAsync_WhenTheAnswerIsCutOff_ShouldRunNoneOfItsCalls()
  {
    _claude.Answer("max_tokens", RecordedClaude.ToolUse("t1", "write_file", new JsonObject { ["path"] = "half.txt", ["content"] = "hal" }))
      .Answer("end_turn", RecordedClaude.Text("Done."));

    await RunAsync(Manifest("read", "write"));

    Assert.False(File.Exists(Path.Combine(_workspace.Path, "half.txt")));
    Assert.True(_claude.ResultsIn(1)["t1"].IsError);
  }

  [Fact]
  public async Task RunAsync_WhenTheAnswerIsCutOffWithoutContent_ShouldFailNamingTheSetting()
  {
    _claude.Answer("max_tokens");

    var error = await Assert.ThrowsAsync<InvalidOperationException>(() => RunAsync(Manifest("read")));

    Assert.Contains("MaxTokens", error.Message);
    Assert.Single(_claude.Requests);
  }

  [Fact]
  public async Task RunAsync_WhenClaudePausesItsTurn_ShouldFailInsteadOfSendingAPrefill()
  {
    // pause_turn comes only with server tools, and Claude gets none.
    _claude.Answer("pause_turn", RecordedClaude.Text("Thinking..."));

    var error = await Assert.ThrowsAsync<InvalidOperationException>(() => RunAsync(Manifest("read")));

    Assert.Contains("pause_turn", error.Message);
    Assert.Single(_claude.Requests);
  }

  [Fact]
  public async Task RunAsync_WhenTheKeyIsNotStored_ShouldFailNamingTheSecretAndSendNothing()
  {
    // The test provider knows only "anthropic-api-key".
    var runtime = new ClaudeRuntime(new ClaudeOptions { ApiKeySecret = "claude-key" }, new RecordedClaude.Key(), _claude.Client());

    var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
      runtime.RunAsync(new AgentRequest(_workspace.Path, "x", null), new PolicyHost(new ToolPolicy(_workspace.Path, Manifest())), CancellationToken.None));

    Assert.Contains("'claude-key'", error.Message);
    Assert.Empty(_claude.Requests);
  }

  [Fact]
  public async Task RunAsync_WhenCalledTwice_ShouldSendBothSessionsWithTheStoredKey()
  {
    _claude.Answer("end_turn", RecordedClaude.Text("One.")).Answer("end_turn", RecordedClaude.Text("Two."));
    var runtime = Runtime();
    var host = new PolicyHost(new ToolPolicy(_workspace.Path, Manifest()));

    await runtime.RunAsync(new AgentRequest(_workspace.Path, "x", null), host, CancellationToken.None);
    await runtime.RunAsync(new AgentRequest(_workspace.Path, "y", null), host, CancellationToken.None);

    Assert.Equal(["Bearer sk-test", "Bearer sk-test"], _claude.Headers.Select(h => h.GetValueOrDefault("authorization")));
  }

  [Fact]
  public async Task RunAsync_WhenClaudeRefuses_ShouldFailWithTheCategory()
  {
    _claude.Refusal();

    var error = await Assert.ThrowsAsync<InvalidOperationException>(() => RunAsync(Manifest("read")));

    Assert.Contains("cyber", error.Message);
  }

  [Fact]
  public async Task RunAsync_WhenTheTurnLimitIsReached_ShouldFail()
  {
    _claude.Answer("tool_use", RecordedClaude.ToolUse("t1", "list_directory", new JsonObject { ["path"] = "." }))
      .Answer("tool_use", RecordedClaude.ToolUse("t2", "list_directory", new JsonObject { ["path"] = "." }));

    var error = await Assert.ThrowsAsync<InvalidOperationException>(() => RunAsync(Manifest("read"), options: new ClaudeOptions { MaxTurns = 2 }));

    Assert.Contains("MaxTurns", error.Message);
  }

  [Fact]
  public async Task RunAsync_WhenCancelled_ShouldStop()
  {
    using var cancelled = new CancellationTokenSource();
    await cancelled.CancelAsync();

    await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
      Runtime().RunAsync(new AgentRequest(_workspace.Path, "x", null), new PolicyHost(new ToolPolicy(_workspace.Path, Manifest())), cancelled.Token));
  }

  [Fact]
  public void EffortOf_WhenTheEffortIsUnknown_ShouldNameTheSetting()
  {
    var error = Assert.Throws<ArgumentException>(() => ClaudeRuntime.EffortOf("extreme"));

    Assert.Contains("Factory:Executors:Claude:Effort", error.Message);
  }

  [Fact]
  public async Task ExecuteAsync_WhenTheExecutorRunsOnClaude_ShouldReturnThePatchUnderTheClaudeName()
  {
    await using var source = await DemoSourceRepository.CreateAsync();
    using var bundles = new TempDirectory();
    File.WriteAllText(Path.Combine(bundles.Path, "prompt.md"), "Implement ACME-101.");
    var bundle = TestBundles.For("ACME-101") with { Directory = bundles.Path, Prompt = "Implement ACME-101." };
    bundle = bundle with { Manifest = bundle.Manifest with { TestCommand = "git --version" } };
    _claude.Answer("tool_use", RecordedClaude.ToolUse("t1", "write_file", new JsonObject { ["path"] = "src/Acme.Thermostat/Notes.cs", ["content"] = "// note\n" }))
      .Answer("end_turn", RecordedClaude.Text("Done."));
    var executor = new CopilotSdkExecutor(Runtime(), new ClaudeOptions(), TimeProvider.System, ClaudeRuntime.ExecutorName);

    var result = await executor.ExecuteAsync(bundle, new WorkspaceInfo(source.Workspace(), "main", source.BaseCommit, source.Path), CancellationToken.None);

    Assert.Equal(("claude", ExecutionStatus.Succeeded), (executor.Name, result.Status));
    Assert.Contains("+++ b/src/Acme.Thermostat/Notes.cs", result.Patch);
  }

  /// <summary>The executor's side, reduced to the policy and what the runtime reports.</summary>
  private sealed class PolicyHost(ToolPolicy policy) : IAgentHost
  {
    public List<(ToolRequest Request, bool Allowed)> Decisions { get; } = [];

    public List<(long Input, long Output, double Premium)> Usage { get; } = [];

    public string? LastMessage { get; private set; }

    public ToolDecision Decide(ToolRequest request)
    {
      var decision = policy.Decide(request);
      Decisions.Add((request, decision.Allowed));
      return decision;
    }

    public void ReportUsage(long inputTokens, long outputTokens, double premiumRequests) => Usage.Add((inputTokens, outputTokens, premiumRequests));

    public void Record(string kind, string text)
    {
      if (kind == "assistant")
      {
        LastMessage = text;
      }
    }
  }
}

/// <summary>ADR-0039: the tools of the Claude runtime, apart from the model.</summary>
public sealed class ClaudeToolsTests : IDisposable
{
  private readonly TempDirectory _workspace = new();

  public void Dispose() => _workspace.Dispose();

  private static Dictionary<string, JsonElement> Input(object value) =>
    JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(JsonSerializer.Serialize(value))!;

  private Task<ToolOutcome> RunAsync(string tool, object input) =>
    ClaudeTools.RunAsync(_workspace.Path, tool, Input(input), TimeSpan.FromMinutes(1), CancellationToken.None);

  [Theory]
  [InlineData("read_file", ToolKind.Read)]
  [InlineData("list_directory", ToolKind.Read)]
  [InlineData("write_file", ToolKind.Write)]
  [InlineData("edit_file", ToolKind.Write)]
  public void ToRequest_WhenTheToolTakesAPath_ShouldGiveThePolicyThePath(string tool, ToolKind kind)
  {
    var (request, _) = ClaudeTools.ToRequest(tool, Input(new { path = "src/a.cs" }));

    Assert.Equal((kind, "src/a.cs"), (request!.Kind, request.Path));
  }

  [Fact]
  public void ToRequest_WhenThePathIsNotAString_ShouldNotAskThePolicy()
  {
    var (request, problem) = ClaudeTools.ToRequest("write_file", Input(new { path = 42 }));

    Assert.Equal((null, "path is required"), (request, problem));
  }

  [Fact]
  public async Task RunAsync_WhenOldTextOccursTwice_ShouldChangeNothing()
  {
    File.WriteAllText(Path.Combine(_workspace.Path, "a.txt"), "x = 1; x = 1;");

    var outcome = await RunAsync("edit_file", new { path = "a.txt", old_text = "x = 1;", new_text = "x = 2;" });

    Assert.True(outcome.IsError);
    Assert.Equal("x = 1; x = 1;", File.ReadAllText(Path.Combine(_workspace.Path, "a.txt")));
  }

  [Fact]
  public async Task RunAsync_WhenOldTextIsUnique_ShouldReplaceIt()
  {
    File.WriteAllText(Path.Combine(_workspace.Path, "a.txt"), "x = 1; y = 1;");

    var outcome = await RunAsync("edit_file", new { path = "a.txt", old_text = "y = 1;", new_text = "y = 2;" });

    Assert.False(outcome.IsError);
    Assert.Equal("x = 1; y = 2;", File.ReadAllText(Path.Combine(_workspace.Path, "a.txt")));
  }

  [Fact]
  public async Task RunAsync_WhenTheFileIsLong_ShouldReturnItInPartsThatMoveOn()
  {
    var line = new string('a', 999);
    File.WriteAllText(Path.Combine(_workspace.Path, "long.txt"), string.Join('\n', Enumerable.Repeat(line, 100)));

    var first = await RunAsync("read_file", new { path = "long.txt" });
    var second = await RunAsync("read_file", new { path = "long.txt", start_line = 61 });

    Assert.EndsWith("read on with start_line 61]", first.Text);
    Assert.DoesNotContain("read on", second.Text);
  }

  [Fact]
  public async Task RunAsync_WhenOneLineIsLongerThanTheLimit_ShouldStillMoveOn()
  {
    File.WriteAllText(Path.Combine(_workspace.Path, "wide.txt"), new string('a', ClaudeTools.MaxOutput * 2) + "\nnext");

    var outcome = await RunAsync("read_file", new { path = "wide.txt" });

    Assert.Contains("[line shortened]", outcome.Text);
    Assert.EndsWith("read on with start_line 2]", outcome.Text);
  }

  [Fact]
  public async Task RunAsync_WhenTheCommandFails_ShouldReportTheExitCodeAsAnError()
  {
    var outcome = await RunAsync("run_command", new { command = "git no-such-command" });

    Assert.True(outcome.IsError);
    Assert.StartsWith("exit code 1", outcome.Text);
  }

  [Fact]
  public async Task RunAsync_WhenTheProgramIsAWorkspacePath_ShouldRunTheWorkspacesFile()
  {
    if (OperatingSystem.IsWindows())
    {
      return; // the script below is a POSIX shell script; Program_WhenTheNameHasAFolder covers the path on Windows
    }

    var script = Path.Combine(_workspace.Path, "hello.sh");
    File.WriteAllText(script, "#!/bin/sh\necho from-the-workspace\n");
    File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

    var outcome = await RunAsync("run_command", new { command = "./hello.sh" });

    Assert.Equal("exit code 0\nfrom-the-workspace\n", outcome.Text);
  }

  [Fact]
  public async Task RunAsync_WhenTheProgramDoesNotExist_ShouldReportAnError()
  {
    var outcome = await RunAsync("run_command", new { command = "no-such-program-for-the-factory" });

    Assert.True(outcome.IsError);
  }
}

/// <summary>ADR-0039: how the Claude runtime splits a command it runs without a shell.</summary>
public sealed class CommandLineTests
{
  [Theory]
  [InlineData("dotnet test", new[] { "dotnet", "test" })]
  [InlineData("  dotnet   test  ", new[] { "dotnet", "test" })]
  [InlineData("dotnet test --filter \"Category=REQ-001\"", new[] { "dotnet", "test", "--filter", "Category=REQ-001" })]
  [InlineData("git log --format='%H %s'", new[] { "git", "log", "--format=%H %s" })]
  [InlineData("echo \"\"", new[] { "echo", "" })]
  [InlineData("dotnet test --filter \"DisplayName~\\\"Heat\\\"\"", new[] { "dotnet", "test", "--filter", "DisplayName~\"Heat\"" })]
  [InlineData("echo \"a\\\\b\" \"c\\d\"", new[] { "echo", "a\\b", "c\\d" })]
  [InlineData("echo a\\ b 'x\\y'", new[] { "echo", "a b", "x\\y" })]
  public void Split_WhenTheCommandIsValid_ShouldReturnTheWords(string command, string[] words)
  {
    Assert.Equal(words, Factory.Executors.Claude.CommandLine.Split(command));
  }

  [Theory]
  [InlineData("echo \"open")]
  [InlineData("echo 'open")]
  [InlineData("echo \\")]
  [InlineData("   ")]
  public void Split_WhenTheCommandIsInvalid_ShouldThrow(string command)
  {
    Assert.Throws<ArgumentException>(() => Factory.Executors.Claude.CommandLine.Split(command));
  }

  [Theory]
  [InlineData("\"dotnet test\" x")]
  [InlineData("'' x")]
  public void Canonical_WhenTheProgramHasWhitespaceOrIsEmpty_ShouldThrow(string command)
  {
    var words = Factory.Executors.Claude.CommandLine.Split(command);

    Assert.Throws<ArgumentException>(() => Factory.Executors.Claude.CommandLine.Canonical(words));
  }

  [Theory]
  [InlineData("./build.sh", true)]
  [InlineData("scripts/test.sh", true)]
  [InlineData("dotnet", false)]
  public void Program_WhenTheNameHasAFolder_ShouldBeTheWorkspacesFile(string program, bool inWorkspace)
  {
    var workspace = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "ws"));

    var resolved = Factory.Executors.Claude.CommandLine.Program(workspace, program);

    Assert.Equal(inWorkspace ? Path.GetFullPath(program, workspace) : program, resolved);
  }
}
