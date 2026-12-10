namespace Factory.Executors.Copilot;

/// <summary>
/// The host of a one-shot agent session (refinement, planning): decides tools by the given
/// policy and keeps the last assistant message, which holds the agent's JSON answer.
/// </summary>
internal sealed class CollectingHost(ToolPolicy policy) : IAgentHost
{
  public string? LastMessage { get; private set; }

  public ToolDecision Decide(ToolRequest request) => policy.Decide(request);

  public void ReportUsage(long inputTokens, long outputTokens, double premiumRequests)
  {
  }

  public void Record(string kind, string text)
  {
    if (kind == "assistant" && text.Trim().Length > 0)
    {
      LastMessage = text;
    }
  }
}
