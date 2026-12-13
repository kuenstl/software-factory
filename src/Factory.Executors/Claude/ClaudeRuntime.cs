using System.Text.Json;
using Anthropic;
using Anthropic.Models.Beta.Messages;
using Factory.Core.Secrets;
using Factory.Executors.Copilot;

namespace Factory.Executors.Claude;

/// <summary>
/// The agent runtime backed by Claude (ADR-0039): the official Anthropic C# SDK (package
/// <c>Anthropic</c> 13.19.0, docs/api-notes/anthropic-sdk.md) and a tool loop the factory owns. Claude gets only
/// the tools in <see cref="ClaudeTools"/>; every call goes through <see cref="IAgentHost.Decide"/>
/// first, and the runtime itself runs a call only when it was allowed. A denied call returns the
/// policy's reason to Claude as an error result.
/// </summary>
/// <remarks>
/// UNVERIFIED: a live session needs an Anthropic API key, so the calls against the real API are
/// checked by hand (docs/copilot-executor.md); the tests drive the loop over recorded responses.
/// </remarks>
public sealed class ClaudeRuntime : IAgentRuntime
{
  /// <summary>The name of the executor that runs on this runtime.</summary>
  public const string ExecutorName = "claude";

  /// <summary>Beta of the server-side refusal fallback (<c>fallbacks: "default"</c>).</summary>
  internal const string FallbackBeta = "server-side-fallback-2026-07-01";

  private readonly ClaudeOptions _options;
  private readonly ISecretProvider _secrets;
  private readonly HttpClient? _http;
  private readonly Lock _gate = new();
  private (string Key, IAnthropicClient Client)? _client;

  public ClaudeRuntime(ClaudeOptions options, ISecretProvider secrets)
    : this(options, secrets, null)
  {
  }

  /// <param name="http">For tests: the transport the SDK sends through.</param>
  internal ClaudeRuntime(ClaudeOptions options, ISecretProvider secrets, HttpClient? http)
  {
    _options = options;
    _secrets = secrets;
    _http = http;
  }

  public async Task RunAsync(AgentRequest request, IAgentHost host, CancellationToken ct)
  {
    var client = await CreateClientAsync(ct);
    var model = request.Model ?? _options.Model ?? ClaudeOptions.DefaultModel;
    List<BetaMessageParam> messages = [new BetaUserMessageParam { Content = request.Prompt }];

    for (var turn = 1; turn <= _options.MaxTurns; turn++)
    {
      ct.ThrowIfCancellationRequested();
      var response = await client.Beta.Messages.Create(Parameters(model, messages), ct);
      var usage = response.Usage;
      // Claude is not billed in GitHub AI Credits: the run's token budget is what limits it. Cache reads
      // are left out: every turn resends the conversation, and counting that cached prefix again
      // on every turn would grow the count with the square of the turns (ADR-0039).
      host.ReportUsage(usage.InputTokens + (usage.CacheCreationInputTokens ?? 0), usage.OutputTokens, 0);

      // The whole answer goes back unchanged: thinking and fallback blocks must be kept.
      // An empty answer is not sent back: the API refuses an assistant message without content.
      if (response.Content.Count > 0)
      {
        messages.Add(new BetaAssistantMessageParam { Content = response.Content.Select(b => new BetaContentBlockParam(b.Json)).ToList() });
      }

      List<BetaToolUseBlock> calls = [];
      foreach (var block in response.Content)
      {
        if (block.TryPickText(out var text))
        {
          host.Record("assistant", text.Text);
        }
        else if (block.TryPickToolUse(out var call))
        {
          calls.Add(call);
        }
      }

      var stop = response.StopReason?.Raw();
      switch (stop)
      {
        case "end_turn" or "stop_sequence" when calls.Count == 0:
          return;
        case "refusal":
          var details = response.StopDetails;
          throw new InvalidOperationException($"Claude declined the request ({details?.Category?.Raw() ?? "no category"}): {details?.Explanation}");
        case "max_tokens" when response.Content.Count == 0:
          throw new InvalidOperationException($"Claude reached the output limit without an answer (Factory:Executors:Claude:MaxTokens = {_options.MaxTokens})");
        case "max_tokens":
          // A cut-off tool call may hold half its input: none of them runs.
          messages.Add(calls.Count == 0
            ? new BetaUserMessageParam { Content = "Your answer reached the output limit. Continue where you stopped." }
            : Results(calls.Select(c => (c, ToolOutcome.Error("Your answer reached the output limit and this call was cut off; it did not run. Send it again in smaller parts (edit_file instead of write_file)."))).ToList()));
          continue;
        case "tool_use" or "end_turn" or "stop_sequence":
          var outcomes = new List<(BetaToolUseBlock, ToolOutcome)>();
          foreach (var call in calls)
          {
            outcomes.Add((call, await CallAsync(request.WorkspacePath, call, host, ct)));
          }

          messages.Add(Results(outcomes));
          continue;
        default:
          // Also pause_turn: it comes only with server tools, and Claude gets none.
          throw new InvalidOperationException($"Claude stopped with \"{stop}\"");
      }
    }

    host.Record("stopped", $"{_options.MaxTurns} model calls");
    throw new InvalidOperationException($"The Claude session made {_options.MaxTurns} model calls without finishing (Factory:Executors:Claude:MaxTurns)");
  }

  /// <summary>Asks the policy, then runs the call only when it was allowed.</summary>
  private async Task<ToolOutcome> CallAsync(string workspace, BetaToolUseBlock call, IAgentHost host, CancellationToken ct)
  {
    host.Record("tool-start", call.Name);
    var (toolRequest, problem) = ClaudeTools.ToRequest(call.Name, call.Input);
    if (toolRequest is null)
    {
      return ToolOutcome.Error(problem!);
    }

    var decision = host.Decide(toolRequest);
    return decision.Allowed
      ? await ClaudeTools.RunAsync(workspace, call.Name, call.Input, _options.CommandTimeout, ct)
      : ToolOutcome.Error("Denied by the factory's tool policy: " + decision.Reason);
  }

  private static BetaUserMessageParam Results(IReadOnlyList<(BetaToolUseBlock Call, ToolOutcome Outcome)> outcomes) => new()
  {
    // One user message with a result for every call, in the order Claude made them.
    Content = outcomes.Select(o => (BetaContentBlockParam)new BetaToolResultBlockParam
    {
      ToolUseID = o.Call.ID,
      Content = o.Outcome.Text.Length > 0 ? o.Outcome.Text : "(no output)",
      IsError = o.Outcome.IsError,
    }).ToList(),
  };

  internal MessageCreateParams Parameters(string model, List<BetaMessageParam> messages) => new()
  {
    Model = model,
    MaxTokens = _options.MaxTokens,
    Messages = messages,
    Tools = Tools,
    // Every turn resends the conversation: caching keeps the repeated prefix cheap.
    CacheControl = new BetaCacheControlEphemeral(),
    OutputConfig = _options.Effort is { } effort ? new BetaOutputConfig { Effort = EffortOf(effort) } : null,
    Betas = [FallbackBeta],
    Fallbacks = new Default(), // the server picks the fallback model per refusal category
  };

  /// <exception cref="ArgumentException">The configured effort is not one the API knows.</exception>
  public static Effort EffortOf(string effort) => effort switch
  {
    "low" => Effort.Low,
    "medium" => Effort.Medium,
    "high" => Effort.High,
    "xhigh" => Effort.Xhigh,
    "max" => Effort.Max,
    _ => throw new ArgumentException($"Factory:Executors:Claude:Effort \"{effort}\" is not low, medium, high, xhigh or max"),
  };

  private static readonly List<BetaToolUnion> Tools = ClaudeTools.Definitions.Select(d => (BetaToolUnion)new BetaTool
  {
    Name = d.Name,
    Description = d.Description,
    InputSchema = new()
    {
      Properties = d.Fields.ToDictionary(f => f.Name, f => JsonSerializer.SerializeToElement(new { type = f.Type, description = f.Description })),
      Required = d.Fields.Where(f => f.Required).Select(f => f.Name).ToList(),
    },
  }).ToList();

  /// <summary>
  /// One client per key, kept for every session: the SDK keeps its connections in it. A rotated
  /// key gets a new client; sessions still running finish on the old one.
  /// </summary>
  private async Task<IAnthropicClient> CreateClientAsync(CancellationToken ct)
  {
    var key = await GetKeyAsync(ct);
    lock (_gate)
    {
      if (_client is { } cached && cached.Key == key)
      {
        return cached.Client;
      }

      // ApiKey is set explicitly, so the SDK reads no environment variable or profile: the key in
      // use is always the stored secret the outbound leak check guards (ADR-0018).
      IAnthropicClient client = _http is null
        ? new AnthropicClient { ApiKey = key }
        : new AnthropicClient { ApiKey = key, HttpClient = _http, BaseUrl = _http.BaseAddress!.ToString() };
      _client = (key, client);
      return client;
    }
  }

  private async Task<string> GetKeyAsync(CancellationToken ct)
  {
    try
    {
      return await _secrets.GetSecretAsync(_options.ApiKeySecret, ct);
    }
    catch (SecretNotFoundException e)
    {
      throw new InvalidOperationException(
        $"Store the Anthropic API key as the secret '{_options.ApiKeySecret}' (Factory.Web secrets set {_options.ApiKeySecret}); the Claude agent uses no other key", e);
    }
  }
}
