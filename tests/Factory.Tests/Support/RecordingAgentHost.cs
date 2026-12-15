using Factory.Executors.Copilot;

namespace Factory.Tests.Support;

/// <summary>An agent host that denies every tool request and keeps what a runtime records, for tests of a runtime's own callbacks.</summary>
public sealed class RecordingAgentHost : IAgentHost
{
  public List<ToolRequest> Requests { get; } = [];

  public List<(string Kind, string Text)> Records { get; } = [];

  public ToolDecision Decide(ToolRequest request)
  {
    Requests.Add(request);
    return ToolDecision.Deny("recording host");
  }

  public void ReportUsage(long inputTokens, long outputTokens, decimal aiCredits)
  {
  }

  public void Record(string kind, string text) => Records.Add((kind, text));
}
