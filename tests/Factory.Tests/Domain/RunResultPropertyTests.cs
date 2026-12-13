using Factory.Core.Domain;
using FsCheck.Xunit;

namespace Factory.Tests.Domain;

/// <summary>Properties of the kept test output (REQ-006 business rules), checked with generated text (REQ-bgg8).</summary>
public class RunResultPropertyTests
{
  [Property]
  public bool TailOf_ForAnyOutput_ShouldKeepAtMostTheLimitAndItsEnd(string? output, char filler, byte repeat)
  {
    // Long outputs come from repeating a generated character: FsCheck's strings alone are short.
    var text = (output ?? "") + new string(filler, repeat * 100);
    var trimmed = text.TrimEnd();
    var tail = RunResult.TailOf(text);

    return trimmed.Length <= RunResult.MaxTestOutput
      ? tail == trimmed
      : tail.Length == RunResult.MaxTestOutput + 1 && tail[0] == '…' && trimmed.EndsWith(tail[1..], StringComparison.Ordinal);
  }
}
