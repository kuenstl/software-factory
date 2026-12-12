using Factory.Core.Execution;

namespace Factory.Tests.Support;

/// <summary>Keeps everything an executor reports as progress (REQ-006 AC11).</summary>
public sealed class RecordingProgress : IExecutionProgress
{
  private readonly Lock _gate = new();

  public List<string> Phases { get; } = [];

  public List<string> Lines { get; } = [];

  public List<long> TokenTotals { get; } = [];

  public void Phase(string phase)
  {
    lock (_gate)
    {
      Phases.Add(phase);
    }
  }

  public void Line(string trajectoryLine)
  {
    lock (_gate)
    {
      Lines.Add(trajectoryLine);
    }
  }

  public void Tokens(long total)
  {
    lock (_gate)
    {
      TokenTotals.Add(total);
    }
  }
}
