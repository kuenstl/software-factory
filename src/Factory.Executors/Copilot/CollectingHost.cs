namespace Factory.Executors.Copilot;

/// <summary>
/// The host of a one-shot agent session (refinement, planning): decides tools by the given
/// policy and keeps the last assistant message, which holds the agent's JSON answer.
/// </summary>
/// <param name="activity">Told what each allowed tool use does (REQ-002 AC28, ADR-0080); <c>null</c> when nobody follows.</param>
/// <param name="workspace">The folder the agent works in, to show paths relative to it.</param>
internal sealed class CollectingHost(ToolPolicy policy, IProgress<string>? activity = null, string workspace = ".") : IAgentHost
{
  public string? LastMessage { get; private set; }

  public ToolDecision Decide(ToolRequest request)
  {
    var decision = policy.Decide(request);
    if (decision.Allowed && activity is not null && ToolActivity.Describe(request, workspace) is { } line)
    {
      activity.Report(line);
    }

    return decision;
  }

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
