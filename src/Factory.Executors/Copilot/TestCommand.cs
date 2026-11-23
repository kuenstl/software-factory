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

  /// <summary>The counts in <c>dotnet test</c> output; a failing command without a summary counts as one failure.</summary>
  public static TestResults Read(string command, string output, int exitCode)
  {
    int passed = 0, failed = 0, skipped = 0;
    var counted = false;
    foreach (Match match in Summary().Matches(output))
    {
      failed += int.Parse(match.Groups["failed"].Value);
      passed += int.Parse(match.Groups["passed"].Value);
      skipped += int.Parse(match.Groups["skipped"].Value);
      counted = true;
    }

    if (!counted && exitCode != 0)
    {
      failed = 1; // the command failed without a test summary (build error, timeout)
    }

    return new TestResults(command, passed, failed, skipped, Tail(output, 20_000));
  }

  private static string Tail(string text, int max) => text.Length <= max ? text : text[^max..];

  // "Passed!  - Failed:     0, Passed:     9, Skipped:     0, Total:     9" (VSTest summary line).
  [GeneratedRegex(@"Failed:\s*(?<failed>\d+),\s*Passed:\s*(?<passed>\d+),\s*Skipped:\s*(?<skipped>\d+)")]
  private static partial Regex Summary();
}
