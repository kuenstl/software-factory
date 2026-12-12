using Factory.Core.Domain;
using Factory.Core.Planning;
using Factory.Executors.Fake;

namespace Factory.Tests.Support;

/// <summary>
/// The demo planning agent, stopping at the start of research and of plan until the test lets it
/// go, so a test sees a write in progress (REQ-034 AC12). It honours cancellation while it waits.
/// </summary>
public sealed class GatedPlanningAgent : IPlanningAgent
{
  private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);
  private readonly DemoPlanningAgent _demo = new();
  private readonly SemaphoreSlim _started = new(0);
  private readonly SemaphoreSlim _go = new(0);

  /// <summary>Thrown by research once it may go on, for a failing agent.</summary>
  public Exception? ResearchFailure { get; set; }

  public async Task<string> ResearchAsync(PlanningPrompt prompt, CancellationToken ct = default)
  {
    await GateAsync(ct);
    return ResearchFailure is { } failure ? throw failure : await _demo.ResearchAsync(prompt, ct);
  }

  public async Task<PlanProposal> PlanAsync(PlanningPrompt prompt, string research, CancellationToken ct = default)
  {
    await GateAsync(ct);
    return await _demo.PlanAsync(prompt, research, ct);
  }

  public Task<IReadOnlyList<PlanTask>> SplitAsync(PlanningPrompt prompt, PlanTask task, CancellationToken ct = default) =>
    _demo.SplitAsync(prompt, task, ct);

  /// <summary>Waits until the next step started and stopped at its gate.</summary>
  public async Task StepStartedAsync()
  {
    if (!await _started.WaitAsync(Patience))
    {
      throw new TimeoutException("No planning step started.");
    }
  }

  /// <summary>Lets the step at the gate go on.</summary>
  public void Continue() => _go.Release();

  /// <summary>Lets both steps of a write go on as they reach the gate.</summary>
  public async Task RunThroughAsync()
  {
    await StepStartedAsync();
    Continue();
    await StepStartedAsync();
    Continue();
  }

  private async Task GateAsync(CancellationToken ct)
  {
    _started.Release();
    await _go.WaitAsync(ct);
  }
}
