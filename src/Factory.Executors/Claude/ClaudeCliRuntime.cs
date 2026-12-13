using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Factory.Core.Secrets;
using Factory.Executors.Copilot;

namespace Factory.Executors.Claude;

/// <summary>
/// The agent runtime backed by the installed Claude CLI (ADR-0060): <c>claude -p</c> in the run's
/// workspace, with the login the CLI already holds, so the factory stores no Anthropic API key. The
/// CLI runs its own tools, but the factory decides every one of them: the CLI asks over its
/// stream-json channel before it uses a tool (<c>--permission-prompt-tool stdio</c>, with an ask rule
/// for every tool), the runtime maps
/// the request onto a <see cref="ToolRequest"/> and answers with <see cref="IAgentHost.Decide"/>'s
/// verdict. The CLI streams a tool use before it asks about it, so a tool use is only judged once its
/// result arrives without a question: then it is decided after the fact, and a denied one stops the
/// session (fail closed).
/// </summary>
/// <remarks>
/// The stream-json events, the permission prompt protocol (<c>control_request</c> of subtype
/// <c>can_use_tool</c> and its <c>control_response</c>) and the ask rules were tried with a signed-in
/// Claude Code 2.1.346 (docs/api-notes/claude-cli.md); the tests drive the loop over recorded lines.
/// The CLI runs with the orchestrator's secrets removed (<see cref="ChildEnvironment"/>), also
/// <c>ANTHROPIC_API_KEY</c> and <c>CLAUDE_CODE_OAUTH_TOKEN</c>: only the login of <c>claude auth login</c> counts.
/// </remarks>
public sealed class ClaudeCliRuntime : IAgentRuntime
{
  /// <summary>The CLI's tools a session may use; web, agent and MCP tools are left out.</summary>
  internal const string Tools = "Read,Write,Edit,MultiEdit,Glob,Grep,LS,Bash";

  private static readonly (ToolKind Kind, string[] Names)[] ToolsByKind =
  [
    (ToolKind.Read, ["Read", "Glob", "Grep", "LS"]),
    (ToolKind.Write, ["Write", "Edit", "MultiEdit"]),
    (ToolKind.Shell, ["Bash"]),
  ];

  /// <summary>
  /// Settings with an <c>ask</c> rule for every tool. Without them the CLI runs commands it counts as
  /// read-only (<c>cat</c>, <c>ls</c>) and reads in the workspace without asking; an ask rule outranks
  /// those and any allow rule in the user's own settings, so the factory decides every tool (REQ-014 AC18).
  /// </summary>
  internal static readonly string AskEveryTool = new JsonObject
  {
    ["permissions"] = new JsonObject { ["ask"] = new JsonArray([.. Tools.Split(',').Select(t => (JsonNode)t)]) },
  }.ToJsonString();

  private readonly ClaudeOptions _options;

  public ClaudeCliRuntime(ClaudeOptions options) => _options = options;

  public async Task RunAsync(AgentRequest request, IAgentHost host, CancellationToken ct)
  {
    var start = new ProcessStartInfo(_options.CliPath is { Length: > 0 } path ? path : "claude")
    {
      WorkingDirectory = request.WorkspacePath,
      RedirectStandardInput = true,
      RedirectStandardOutput = true,
      RedirectStandardError = true,
      UseShellExecute = false,
    };
    foreach (var argument in Arguments(_options, request.Model, request.Kinds))
    {
      start.ArgumentList.Add(argument);
    }

    ChildEnvironment.Scrub(start.Environment);
    using var process = Process.Start(start) ?? throw new InvalidOperationException($"{start.FileName} could not be started");
    _ = process.StandardError.ReadToEndAsync(CancellationToken.None); // drained so a full pipe never blocks the CLI
    await using var cancellation = ct.Register(() => Stop(process));
    try
    {
      await RunSessionAsync(request, host, process.StandardInput, process.StandardOutput, ct);
    }
    catch
    {
      Stop(process);
      throw;
    }

    process.StandardInput.Close();
    await process.WaitForExitAsync(CancellationToken.None);
  }

  /// <summary>
  /// The CLI's arguments: headless, streaming, asking the factory about every tool, without project settings or MCP servers.
  /// Only the tools of <paramref name="kinds"/> are offered, so a session whose policy allows no shell has no Bash at all,
  /// on top of the ask rules of <see cref="AskEveryTool"/>.
  /// </summary>
  internal static IReadOnlyList<string> Arguments(ClaudeOptions options, string? model, IReadOnlySet<ToolKind>? kinds = null)
  {
    List<string> arguments =
    [
      "-p", "--input-format", "stream-json", "--output-format", "stream-json", "--verbose",
      "--permission-mode", "manual", "--permission-prompt-tool", "stdio",
      // The workspace is a repository: its .claude folder is untrusted and never read; the user's own settings and login are.
      "--setting-sources", "user", "--settings", AskEveryTool, "--strict-mcp-config", "--disable-slash-commands", "--no-session-persistence",
      "--tools", ToolsFor(kinds),
    ];
    if ((model ?? options.Model) is { Length: > 0 } chosen)
    {
      arguments.AddRange(["--model", chosen]);
    }

    if (options.Effort is { Length: > 0 } effort)
    {
      arguments.AddRange(["--effort", effort]);
    }

    return arguments;
  }

  /// <summary>The <c>--tools</c> value for the kinds a policy can allow; <c>""</c> offers none.</summary>
  internal static string ToolsFor(IReadOnlySet<ToolKind>? kinds) =>
    kinds is null ? Tools : string.Join(',', ToolsByKind.Where(t => kinds.Contains(t.Kind)).SelectMany(t => t.Names));

  /// <summary>
  /// The conversation over the CLI's streams: sends the prompt, answers permission prompts, records what
  /// Claude says and ends with the CLI's <c>result</c>.
  /// </summary>
  internal static async Task RunSessionAsync(AgentRequest request, IAgentHost host, TextWriter toCli, TextReader fromCli, CancellationToken ct)
  {
    await SendAsync(toCli, new JsonObject { ["type"] = "user", ["message"] = new JsonObject { ["role"] = "user", ["content"] = request.Prompt } });
    var asked = new HashSet<string>(StringComparer.Ordinal);
    var unasked = new Dictionary<string, JsonNode>(StringComparer.Ordinal);
    while (await fromCli.ReadLineAsync(ct) is { } line)
    {
      if (string.IsNullOrWhiteSpace(line))
      {
        continue;
      }

      JsonNode? message;
      try
      {
        message = JsonNode.Parse(line);
      }
      catch (JsonException)
      {
        host.Record("cli", line);
        continue;
      }

      switch ((string?)message?["type"])
      {
        case "control_request":
          await AnswerAsync(message!, host, toCli, asked, unasked);
          break;
        case "assistant":
          Handle(message!, host, asked, unasked);
          break;
        case "user":
          CheckResults(message!, host, unasked);
          break;
        case "result":
          Finish(message!, host);
          return;
      }
    }

    throw new InvalidOperationException("The Claude CLI ended without a result; is it signed in (claude auth login)?");
  }

  private static async Task AnswerAsync(JsonNode message, IAgentHost host, TextWriter toCli, HashSet<string> asked, Dictionary<string, JsonNode> unasked)
  {
    var id = (string?)message["request_id"];
    var request = message["request"];
    object response;
    if ((string?)request?["subtype"] != "can_use_tool")
    {
      response = new JsonObject { ["subtype"] = "error", ["request_id"] = id, ["error"] = "unsupported request" };
    }
    else
    {
      var name = (string?)request["tool_name"] ?? "";
      var input = request["input"] as JsonObject ?? [];
      if ((string?)request["tool_use_id"] is { } toolUse)
      {
        asked.Add(toolUse);
        unasked.Remove(toolUse);
      }

      host.Record("tool-start", name);
      var (toolRequest, problem) = ToRequest(name, input);
      var decision = toolRequest is null ? ToolDecision.Deny(problem!) : host.Decide(toolRequest);
      response = new JsonObject
      {
        ["subtype"] = "success",
        ["request_id"] = id,
        ["response"] = decision.Allowed
          ? new JsonObject { ["behavior"] = "allow", ["updatedInput"] = input.DeepClone() }
          : new JsonObject { ["behavior"] = "deny", ["message"] = "Denied by the factory's tool policy: " + decision.Reason },
      };
    }

    await SendAsync(toCli, new JsonObject { ["type"] = "control_response", ["response"] = (JsonNode)response });
  }

  // Text goes to the trajectory. The CLI streams a tool use before its permission prompt
  // (docs/api-notes/claude-cli.md), so a tool use not asked about yet waits for its question or its result.
  private static void Handle(JsonNode message, IAgentHost host, HashSet<string> asked, Dictionary<string, JsonNode> unasked)
  {
    if (message["message"]?["content"] is not JsonArray content)
    {
      return;
    }

    foreach (var block in content)
    {
      switch ((string?)block?["type"])
      {
        case "text":
          host.Record("assistant", (string?)block!["text"] ?? "");
          break;
        case "tool_use" when (string?)block!["id"] is { Length: > 0 } id && !asked.Contains(id):
          unasked[id] = block;
          break;
      }
    }
  }

  // A tool result for a tool use the CLI never asked about: it ran the tool on its own. It is decided
  // now, and a denied one ends the session.
  private static void CheckResults(JsonNode message, IAgentHost host, Dictionary<string, JsonNode> unasked)
  {
    if (message["message"]?["content"] is not JsonArray content)
    {
      return;
    }

    foreach (var block in content)
    {
      if ((string?)block?["type"] != "tool_result" || (string?)block!["tool_use_id"] is not { } id || !unasked.Remove(id, out var use))
      {
        continue;
      }

      var name = (string?)use["name"] ?? "";
      var (toolRequest, problem) = ToRequest(name, use["input"] as JsonObject ?? []);
      var decision = toolRequest is null ? ToolDecision.Deny(problem!) : host.Decide(toolRequest);
      if (!decision.Allowed)
      {
        throw new InvalidOperationException($"The Claude CLI used {name} without asking, and the factory's tool policy denies it: {decision.Reason}");
      }

      host.Record("tool-start", name);
    }
  }

  private static void Finish(JsonNode result, IAgentHost host)
  {
    var usage = result["usage"];
    host.ReportUsage(
      ((long?)usage?["input_tokens"] ?? 0) + ((long?)usage?["cache_creation_input_tokens"] ?? 0),
      (long?)usage?["output_tokens"] ?? 0,
      0);
    if ((bool?)result["is_error"] == true || ((string?)result["subtype"] ?? "success") != "success")
    {
      throw new InvalidOperationException($"The Claude CLI stopped: {(string?)result["result"] ?? (string?)result["subtype"] ?? "no reason given"}");
    }
  }

  /// <summary>The policy's view of a CLI tool call, or the reason it cannot even be asked.</summary>
  internal static (ToolRequest? Request, string? Problem) ToRequest(string name, JsonObject input)
  {
    string? Text(string key) => input[key] is JsonValue value && value.TryGetValue<string>(out var text) && text.Length > 0 ? text : null;
    switch (name)
    {
      case "Read" or "LS":
        return (Text("file_path") ?? Text("path")) is { } read ? (new ToolRequest(ToolKind.Read, name, Path: read), null) : (null, "a path is required");
      case "Glob" or "Grep":
        var pattern = Text("pattern") ?? "";
        return name == "Glob" && (pattern.StartsWith('/') || pattern.StartsWith('\\') || pattern.Contains("..") || pattern.Contains(':'))
          ? (null, "a pattern must stay inside the repository")
          : (new ToolRequest(ToolKind.Read, name, Path: Text("path") ?? ".", Pattern: Text("pattern")), null);
      case "Write" or "Edit" or "MultiEdit":
        return Text("file_path") is { } write ? (new ToolRequest(ToolKind.Write, name, Path: write), null) : (null, "file_path is required");
      case "Bash":
        return Text("command") is { } command ? (new ToolRequest(ToolKind.Shell, name, Command: command), null) : (null, "command is required");
      default:
        return (new ToolRequest(ToolKind.Other, name), null);
    }
  }

  private static async Task SendAsync(TextWriter toCli, JsonNode message)
  {
    await toCli.WriteLineAsync(message.ToJsonString());
    await toCli.FlushAsync();
  }

  private static void Stop(Process process)
  {
    try
    {
      if (!process.HasExited)
      {
        process.Kill(entireProcessTree: true);
      }
    }
    catch (InvalidOperationException)
    {
      // It ended on its own in the meantime.
    }
  }
}
