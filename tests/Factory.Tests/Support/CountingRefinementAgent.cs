using Factory.Core.Refinement;
using Factory.Executors.Fake;

namespace Factory.Tests.Support;

/// <summary>The demo refinement agent, counting how often it was asked to read the code (REQ-002 AC33).</summary>
public sealed class CountingRefinementAgent : IRefinementAgent
{
  private readonly DemoRefinementAgent _demo = new();

  /// <summary>How many times the agent read the code.</summary>
  public int Reads { get; private set; }

  public Task<AgentTurn> NextAsync(RefinementPrompt prompt, CancellationToken ct = default) => _demo.NextAsync(prompt, ct);

  public Task<CodeResearch> ResearchAsync(RefinementPrompt prompt, CancellationToken ct = default)
  {
    Reads++;
    return ((IRefinementAgent)_demo).ResearchAsync(prompt, ct);
  }
}
