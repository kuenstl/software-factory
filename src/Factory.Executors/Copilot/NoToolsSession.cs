using Factory.Core.Bundles;

namespace Factory.Executors.Copilot;

/// <summary>
/// One fresh Copilot session with no tools at all: the model reads only the prompt and
/// answers in text. Used by the task loop's planner and reviewer (REQ-026).
/// </summary>
internal static class NoToolsSession
{
  public sealed record Answer(string? Message, long Tokens);

  public static async Task<Answer> RunAsync(IAgentRuntime runtime, string workingDirectory, string prompt, string? model, TimeSpan timeout, CancellationToken ct)
  {
    var manifest = new RunManifest(
      0, "", "task-loop", "", AllowedTools: [], DeniedTools: [], ProtectedPaths: [], TestCommand: "",
      Budget: new RunBudget(null, null, timeout), FactoryConfigVersion: "");
    var host = new Host(new ToolPolicy(workingDirectory, manifest));
    using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
    limit.CancelAfter(timeout);
    await runtime.RunAsync(new AgentRequest(workingDirectory, prompt, model), host, limit.Token);
    return new Answer(host.LastMessage, host.Tokens);
  }

  private sealed class Host(ToolPolicy policy) : IAgentHost
  {
    private readonly object _gate = new();

    public string? LastMessage { get; private set; }

    public long Tokens { get; private set; }

    public ToolDecision Decide(ToolRequest request) => policy.Decide(request);

    public void ReportUsage(long inputTokens, long outputTokens, double premiumRequests)
    {
      lock (_gate)
      {
        Tokens += inputTokens + outputTokens;
      }
    }

    public void Record(string kind, string text)
    {
      if (kind == "assistant" && text.Trim().Length > 0)
      {
        LastMessage = text;
      }
    }
  }
}
