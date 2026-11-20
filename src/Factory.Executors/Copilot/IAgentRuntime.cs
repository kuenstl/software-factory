namespace Factory.Executors.Copilot;

/// <summary>What the executor asks an agent runtime to do: work in a folder on one prompt.</summary>
/// <param name="Model">The model id, or <c>null</c> for the runtime's default.</param>
public sealed record AgentRequest(string WorkspacePath, string Prompt, string? Model);

/// <summary>
/// The executor's side of a session: the runtime asks it before every tool use
/// and tells it what happened. Implemented by <see cref="CopilotSdkExecutor"/>.
/// </summary>
public interface IAgentHost
{
  /// <summary>Decides a tool request; the runtime must not run a denied request.</summary>
  ToolDecision Decide(ToolRequest request);

  /// <summary>Tokens and premium requests of one model call.</summary>
  void ReportUsage(long inputTokens, long outputTokens, double premiumRequests);

  /// <summary>Adds a line to the trajectory, e.g. an assistant message or an error.</summary>
  void Record(string kind, string text);
}

/// <summary>
/// Extension point: the agent runtime behind the CopilotSdkExecutor. The only
/// production implementation is <see cref="CopilotSdkRuntime"/>; tests script it.
/// </summary>
public interface IAgentRuntime
{
  /// <summary>Runs until the agent is idle. Honours <paramref name="ct"/> by aborting the session.</summary>
  Task RunAsync(AgentRequest request, IAgentHost host, CancellationToken ct);
}
