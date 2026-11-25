using System.Text.RegularExpressions;
using Factory.Core.Execution;

namespace Factory.Executors.Copilot;

/// <summary>Runs a run type's test command (trusted configuration) and reads the counts from <c>dotnet test</c> output.</summary>
internal static partial class TestCommand
{
  public static async Task<TestResults> RunAsync(string workspace, string command, TimeSpan timeout, CancellationToken ct)
  {
    var words = command.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    var result = await ProcessRunner.RunAsync(workspace, words[0], words.Skip(1), timeout, ct);
    var output = result.TimedOut ? result.Output + $"\n[test command stopped after {timeout}]" : result.Output;
    return Read(command, output, result.ExitCode);
  }

  /// <summary>
  /// The counts in <c>dotnet test</c> output. The exit code decides: a failing command counts at
  /// least one failure even when its output has summary lines (one project's tests passed, another
  /// did not build, or the output only claims a pass).
  /// </summary>
  public static TestResults Read(string command, string output, int exitCode)
  {
    int passed = 0, failed = 0, skipped = 0;
    foreach (Match match in Summary().Matches(output))
    {
      failed = Add(failed, match.Groups["failed"].Value);
      passed = Add(passed, match.Groups["passed"].Value);
      skipped = Add(skipped, match.Groups["skipped"].Value);
    }

    if (exitCode != 0 && failed == 0)
    {
      failed = 1; // the command failed without a failed test (build error, timeout)
    }

    return new TestResults(command, passed, failed, skipped, Tail(output, 20_000));
  }

  // The output is the agent's; a count too large for an int must not stop the run.
  private static int Add(int total, string count) =>
    int.TryParse(count, out var n) ? (int)Math.Min(int.MaxValue, (long)total + n) : int.MaxValue;

  private static string Tail(string text, int max) => text.Length <= max ? text : text[^max..];

  // "Passed!  - Failed:     0, Passed:     9, Skipped:     0, Total:     9" (VSTest summary line).
  [GeneratedRegex(@"Failed:\s*(?<failed>\d+),\s*Passed:\s*(?<passed>\d+),\s*Skipped:\s*(?<skipped>\d+)")]
  private static partial Regex Summary();
}
