using System.Text.Json.Nodes;
using Factory.Executors.Claude;
using Factory.Executors.Copilot;
using Factory.Tests.Support;

namespace Factory.Tests.Executors;

/// <summary>REQ-014 AC17, ADR-0060: the runtime that drives the installed Claude CLI, over recorded stream-json lines.</summary>
public sealed class ClaudeCliRuntimeTests
{
  private static readonly AgentRequest Request = new("/work", "Fix the bug.", null);

  private static string Line(object value) => JsonNode.Parse(System.Text.Json.JsonSerializer.Serialize(value))!.ToJsonString();

  private static string AskToUse(string id, string tool, object input) =>
    Line(new { type = "control_request", request_id = "r-" + id, request = new { subtype = "can_use_tool", tool_name = tool, tool_use_id = id, input } });

  private static string Says(string text) => Line(new { type = "assistant", message = new { content = new object[] { new { type = "text", text } } } });

  private static string Uses(string id, string tool, object input) =>
    Line(new { type = "assistant", message = new { content = new object[] { new { type = "tool_use", id, name = tool, input } } } });

  private static string Ran(string id, string text = "ok") =>
    Line(new { type = "user", message = new { content = new object[] { new { type = "tool_result", tool_use_id = id, content = text } } } });

  private static string Result(bool error = false, string text = "Done.") =>
    Line(new { type = "result", subtype = error ? "error_during_execution" : "success", is_error = error, result = text, usage = new { input_tokens = 100, cache_creation_input_tokens = 20, output_tokens = 30 } });

  private static async Task<(StubHost Host, List<JsonNode> Sent)> RunAsync(Func<ToolRequest, ToolDecision> decide, params string[] cli)
  {
    var host = new StubHost(decide);
    var toCli = new StringWriter();
    await ClaudeCliRuntime.RunSessionAsync(Request, host, toCli, new StringReader(string.Join('\n', cli)), CancellationToken.None);
    return (host, toCli.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => JsonNode.Parse(l)!).ToList());
  }

  [Fact]
  public async Task RunSessionAsync_WhenTheCliAsksAndThePolicyAllows_ShouldAnswerAllowAndReportTheUsage()
  {
    var (host, sent) = await RunAsync(_ => ToolDecision.Allow("ok"), Says("Looking."), AskToUse("t1", "Bash", new { command = "dotnet test" }), Result());

    Assert.Equal("Fix the bug.", (string?)sent[0]["message"]!["content"]);
    var answer = sent[1]["response"]!;
    Assert.Equal(("success", "r-t1", "allow"), ((string?)answer["subtype"], (string?)answer["request_id"], (string?)answer["response"]!["behavior"]));
    Assert.Equal("dotnet test", (string?)answer["response"]!["updatedInput"]!["command"]);
    Assert.Equal(new ToolRequest(ToolKind.Shell, "Bash", Command: "dotnet test"), host.Decided.Single());
    Assert.Equal((120L, 30L, 0m), host.Usage.Single());
    Assert.Contains(("assistant", "Looking."), host.Records);
  }

  [Fact]
  public async Task RunSessionAsync_WhenThePolicyDenies_ShouldAnswerDenyWithTheReason()
  {
    var (_, sent) = await RunAsync(_ => ToolDecision.Deny("no network"), AskToUse("t1", "Bash", new { command = "curl x" }), Result());

    var answer = sent[1]["response"]!["response"]!;
    Assert.Equal("deny", (string?)answer["behavior"]);
    Assert.Contains("no network", (string?)answer["message"]);
  }

  [Theory]
  [InlineData("Read", """{"file_path":"src/A.cs"}""", ToolKind.Read, "src/A.cs")]
  [InlineData("LS", """{"path":"src"}""", ToolKind.Read, "src")]
  [InlineData("Grep", """{"pattern":"x"}""", ToolKind.Read, ".")]
  [InlineData("Glob", """{"pattern":"**/*.cs","path":"src"}""", ToolKind.Read, "src")]
  [InlineData("Edit", """{"file_path":"src/A.cs"}""", ToolKind.Write, "src/A.cs")]
  [InlineData("MultiEdit", """{"file_path":"src/A.cs"}""", ToolKind.Write, "src/A.cs")]
  [InlineData("Write", """{"file_path":"src/B.cs"}""", ToolKind.Write, "src/B.cs")]
  public void ToRequest_WhenAKnownFileTool_ShouldMapKindAndPath(string tool, string input, ToolKind kind, string path)
  {
    var (request, problem) = ClaudeCliRuntime.ToRequest(tool, JsonNode.Parse(input)!.AsObject());

    Assert.Null(problem);
    Assert.Equal((kind, path), (request!.Kind, request.Path));
  }

  [Theory]
  [InlineData("Grep", """{"pattern":"Night|Day"}""", "Night|Day")]
  [InlineData("Glob", """{"pattern":"**/*.cs","path":"src"}""", "**/*.cs")]
  [InlineData("Read", """{"file_path":"src/A.cs"}""", null)]
  public void ToRequest_WhenASearch_ShouldKeepItsPatternForTheTrajectory(string tool, string input, string? pattern)
  {
    var (request, _) = ClaudeCliRuntime.ToRequest(tool, JsonNode.Parse(input)!.AsObject());

    Assert.Equal(pattern, request!.Pattern);
  }

  [Theory]
  [InlineData("Read", "{}")]
  [InlineData("Write", "{}")]
  [InlineData("Bash", "{}")]
  [InlineData("Glob", """{"pattern":"/etc/*"}""")]
  [InlineData("Glob", """{"pattern":"../*"}""")]
  [InlineData("Glob", """{"pattern":"C:\\*"}""")]
  public void ToRequest_WhenTheInputIsIncompleteOrLeavesTheRepository_ShouldNotAsk(string tool, string input)
  {
    var (request, problem) = ClaudeCliRuntime.ToRequest(tool, JsonNode.Parse(input)!.AsObject());

    Assert.Null(request);
    Assert.NotNull(problem);
  }

  [Theory]
  [InlineData("WebFetch")]
  [InlineData("Task")]
  [InlineData("mcp__x__y")]
  public void ToRequest_WhenAnotherTool_ShouldAskAsOtherSoThePolicyDeniesIt(string tool)
  {
    var (request, _) = ClaudeCliRuntime.ToRequest(tool, []);

    Assert.Equal(ToolKind.Other, request!.Kind);
  }

  [Fact]
  public async Task RunSessionAsync_WhenTheCliUsesAToolWithoutAsking_ShouldDecideItAnyway()
  {
    var (host, _) = await RunAsync(_ => ToolDecision.Allow("ok"), Uses("t9", "Read", new { file_path = "a.cs" }), Ran("t9"), Result());

    Assert.Equal(ToolKind.Read, host.Decided.Single().Kind);
  }

  [Fact]
  public async Task RunSessionAsync_WhenTheCliUsesADeniedToolWithoutAsking_ShouldStopTheSession()
  {
    var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
      RunAsync(_ => ToolDecision.Deny("outside"), Uses("t9", "Read", new { file_path = "/etc/passwd" }), Ran("t9"), Result()));

    Assert.Contains("without asking", error.Message);
    Assert.Contains("outside", error.Message);
  }

  [Fact]
  public async Task RunSessionAsync_WhenAskedBeforeUse_ShouldNotDecideTheSameToolTwice()
  {
    var (host, _) = await RunAsync(_ => ToolDecision.Allow("ok"), AskToUse("t1", "Read", new { file_path = "a.cs" }), Uses("t1", "Read", new { file_path = "a.cs" }), Ran("t1"), Result());

    Assert.Single(host.Decided);
  }

  // The order the CLI really sends (docs/api-notes/claude-cli.md): the tool use streams out first, its question follows.
  [Fact]
  public async Task RunSessionAsync_WhenTheToolUseComesBeforeItsQuestionAndThePolicyDenies_ShouldAnswerDenyAndGoOn()
  {
    var (host, sent) = await RunAsync(
      _ => ToolDecision.Deny("commands that chain, pipe, redirect or substitute other commands are not allowed"),
      Uses("t1", "Bash", new { command = "ls -la | head -5" }),
      AskToUse("t1", "Bash", new { command = "ls -la | head -5" }),
      Ran("t1", "Denied by the factory's tool policy"),
      Says("I will list the files with LS instead."),
      Result());

    Assert.Equal("deny", (string?)sent[1]["response"]!["response"]!["behavior"]);
    Assert.Single(host.Decided);
    Assert.Contains(("assistant", "I will list the files with LS instead."), host.Records);
  }

  [Fact]
  public async Task RunSessionAsync_WhenTheToolUseComesBeforeItsQuestionAndThePolicyAllows_ShouldDecideItOnce()
  {
    var (host, sent) = await RunAsync(
      _ => ToolDecision.Allow("ok"), Uses("t1", "Bash", new { command = "dotnet test" }), AskToUse("t1", "Bash", new { command = "dotnet test" }), Ran("t1"), Result());

    Assert.Equal("allow", (string?)sent[1]["response"]!["response"]!["behavior"]);
    Assert.Single(host.Decided);
  }

  [Fact]
  public async Task RunSessionAsync_WhenTheResultIsAnError_ShouldFailWithItsText()
  {
    var error = await Assert.ThrowsAsync<InvalidOperationException>(() => RunAsync(_ => ToolDecision.Allow("ok"), Result(error: true, text: "Not logged in · Please run /login")));

    Assert.Contains("Not logged in", error.Message);
  }

  [Fact]
  public async Task RunSessionAsync_WhenTheCliEndsWithoutAResult_ShouldSayItMayNotBeSignedIn()
  {
    var error = await Assert.ThrowsAsync<InvalidOperationException>(() => RunAsync(_ => ToolDecision.Allow("ok"), Says("hi")));

    Assert.Contains("claude auth login", error.Message);
  }

  [Fact]
  public async Task RunSessionAsync_WhenLinesAreNoJsonOrOtherRequests_ShouldRecordOrRefuseThemAndGoOn()
  {
    var (host, sent) = await RunAsync(
      _ => ToolDecision.Allow("ok"), "", "not json", Line(new { type = "control_request", request_id = "i1", request = new { subtype = "initialize" } }), Line(new { type = "system" }), Result());

    Assert.Contains(("cli", "not json"), host.Records);
    Assert.Equal("error", (string?)sent[1]["response"]!["subtype"]);
  }

  [Fact]
  public void Arguments_WhenModelAndEffortAreSet_ShouldAskTheFactoryAndIgnoreProjectSettings()
  {
    var arguments = ClaudeCliRuntime.Arguments(new ClaudeOptions { Effort = "high", Model = "claude-opus-5-5" }, null);

    Assert.Equal(["--setting-sources", "user"], arguments.SkipWhile(a => a != "--setting-sources").Take(2));
    Assert.Equal(["--permission-prompt-tool", "stdio"], arguments.SkipWhile(a => a != "--permission-prompt-tool").Take(2));
    Assert.Equal(["--tools", ClaudeCliRuntime.Tools], arguments.SkipWhile(a => a != "--tools").Take(2));
    Assert.Equal(["--settings", ClaudeCliRuntime.AskEveryTool], arguments.SkipWhile(a => a != "--settings").Take(2));
    Assert.DoesNotContain("WebFetch", ClaudeCliRuntime.Tools);
    Assert.Equal(["--model", "claude-opus-5-5"], arguments.SkipWhile(a => a != "--model").Take(2));
    Assert.Equal(["--effort", "high"], arguments.SkipWhile(a => a != "--effort").Take(2));
    Assert.Equal(["--model", "m2"], ClaudeCliRuntime.Arguments(new ClaudeOptions { Effort = null }, "m2").SkipWhile(a => a != "--model").Take(2));
    Assert.DoesNotContain("--effort", ClaudeCliRuntime.Arguments(new ClaudeOptions { Effort = null }, null));
  }

  [Fact]
  public void AskEveryTool_WhenParsed_ShouldHoldAnAskRuleForEveryToolTheCliOffers()
  {
    var ask = JsonNode.Parse(ClaudeCliRuntime.AskEveryTool)!["permissions"]!["ask"]!.AsArray().Select(t => (string?)t);

    Assert.Equal(ClaudeCliRuntime.Tools.Split(','), ask);
    Assert.Contains("Bash", ask);
  }

  [Fact]
  public void Arguments_WhenThePolicyAllowsOnlyReading_ShouldOfferNoBashAndNoWriteTools()
  {
    var arguments = ClaudeCliRuntime.Arguments(new ClaudeOptions(), null, new HashSet<ToolKind> { ToolKind.Read });

    Assert.Equal(["--tools", "Read,Glob,Grep,LS"], arguments.SkipWhile(a => a != "--tools").Take(2));
  }

  [Fact]
  public void ToolsFor_WhenThePolicyAllowsNothingOrEverything_ShouldOfferNoneOrAll()
  {
    Assert.Equal("", ClaudeCliRuntime.ToolsFor(new HashSet<ToolKind>()));
    Assert.Equal(ClaudeCliRuntime.Tools, ClaudeCliRuntime.ToolsFor(null));
    Assert.Equal(
      ClaudeCliRuntime.Tools.Split(',').Order(),
      ClaudeCliRuntime.ToolsFor(new HashSet<ToolKind> { ToolKind.Read, ToolKind.Write, ToolKind.Shell }).Split(',').Order());
  }

  [Fact]
  public async Task RunAsync_WhenThePolicyAllowsOnlyReading_ShouldStartTheCliWithoutBash()
  {
    if (OperatingSystem.IsWindows())
    {
      return;
    }

    using var folder = new TempDirectory();
    var script = Path.Combine(folder.Path, "claude");
    var seen = Path.Combine(folder.Path, "seen.txt");
    ExecutableScript.Write(script, $$$"""
      #!/bin/sh
      echo "$*" > '{{{seen}}}'
      read prompt
      echo '{"type":"result","subtype":"success","is_error":false,"usage":{"input_tokens":1,"output_tokens":2}}'
      """);

    var request = new AgentRequest(folder.Path, "go", null, new HashSet<ToolKind> { ToolKind.Read });
    await new ClaudeCliRuntime(new ClaudeOptions { CliPath = script }).RunAsync(request, new StubHost(_ => ToolDecision.Allow("ok")), CancellationToken.None);

    var arguments = await File.ReadAllTextAsync(seen);
    Assert.Matches(@"--tools Read,Glob,Grep,LS(\s|$)", arguments);
  }

  [Fact]
  public async Task RunAsync_WhenTheCliIsAScript_ShouldRunItInTheWorkspaceWithoutSecretsInItsEnvironment()
  {
    if (OperatingSystem.IsWindows())
    {
      return;
    }

    using var folder = new TempDirectory();
    var script = Path.Combine(folder.Path, "claude");
    var seen = Path.Combine(folder.Path, "seen.txt");
    ExecutableScript.Write(script, $$$"""
      #!/bin/sh
      echo "$PWD|${ANTHROPIC_API_KEY:-none}|${FACTORY_SECRET_X:-none}|$*" > '{{{seen}}}'
      read prompt
      echo '{"type":"result","subtype":"success","is_error":false,"usage":{"input_tokens":1,"output_tokens":2}}'
      """);
    Environment.SetEnvironmentVariable("ANTHROPIC_API_KEY", "sk-test");
    Environment.SetEnvironmentVariable("FACTORY_SECRET_X", "s3cr3t");
    try
    {
      var host = new StubHost(_ => ToolDecision.Allow("ok"));

      await new ClaudeCliRuntime(new ClaudeOptions { CliPath = script }).RunAsync(new AgentRequest(folder.Path, "go", null), host, CancellationToken.None);

      var parts = (await File.ReadAllTextAsync(seen)).Trim().Split('|');
      Assert.Equal(Path.GetFullPath(folder.Path), Path.GetFullPath(parts[0]));
      Assert.Equal(("none", "none"), (parts[1], parts[2]));
      Assert.Contains("--permission-prompt-tool stdio", parts[3]);
      Assert.Equal((1L, 2L), (host.Usage.Single().Input, host.Usage.Single().Output));
    }
    finally
    {
      Environment.SetEnvironmentVariable("ANTHROPIC_API_KEY", null);
      Environment.SetEnvironmentVariable("FACTORY_SECRET_X", null);
    }
  }

  [Fact]
  public async Task RunAsync_WhenTheCliCannotBeStarted_ShouldFail()
  {
    using var folder = new TempDirectory();
    var runtime = new ClaudeCliRuntime(new ClaudeOptions { CliPath = Path.Combine(folder.Path, "missing-claude") });

    await Assert.ThrowsAnyAsync<Exception>(() => runtime.RunAsync(new AgentRequest(folder.Path, "go", null), new StubHost(_ => ToolDecision.Allow("ok")), CancellationToken.None));
  }

  private sealed class StubHost(Func<ToolRequest, ToolDecision> decide) : IAgentHost
  {
    public List<ToolRequest> Decided { get; } = [];

    public List<(long Input, long Output, decimal AiCredits)> Usage { get; } = [];

    public List<(string Kind, string Text)> Records { get; } = [];

    public ToolDecision Decide(ToolRequest request)
    {
      Decided.Add(request);
      return decide(request);
    }

    public void ReportUsage(long inputTokens, long outputTokens, decimal aiCredits) => Usage.Add((inputTokens, outputTokens, aiCredits));

    public void Record(string kind, string text) => Records.Add((kind, text));
  }
}
