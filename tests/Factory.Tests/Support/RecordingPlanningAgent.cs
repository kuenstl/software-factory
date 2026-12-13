using System.Collections.Concurrent;
using Factory.Core.Domain;
using Factory.Core.Planning;
using Factory.Executors.Fake;

namespace Factory.Tests.Support;

/// <summary>The demo planning agent, keeping every prompt it was given (REQ-qj87 AC24).</summary>
public sealed class RecordingPlanningAgent : IPlanningAgent
{
  private readonly DemoPlanningAgent _demo = new();

  /// <summary>The prompts of research, plan and split, in the order they came.</summary>
  public ConcurrentQueue<PlanningPrompt> Prompts { get; } = new();

  public Task<string> ResearchAsync(PlanningPrompt prompt, CancellationToken ct = default)
  {
    Prompts.Enqueue(prompt);
    return _demo.ResearchAsync(prompt, ct);
  }

  public Task<PlanProposal> PlanAsync(PlanningPrompt prompt, string research, CancellationToken ct = default)
  {
    Prompts.Enqueue(prompt);
    return _demo.PlanAsync(prompt, research, ct);
  }

  public Task<IReadOnlyList<PlanTask>> SplitAsync(PlanningPrompt prompt, PlanTask task, CancellationToken ct = default)
  {
    Prompts.Enqueue(prompt);
    return _demo.SplitAsync(prompt, task, ct);
  }
}
