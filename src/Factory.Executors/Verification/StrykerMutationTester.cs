using System.Text.Json;
using Factory.Core;
using Factory.Core.Guard;
using Factory.Core.Verification;
using Factory.Executors.Copilot;

namespace Factory.Executors.Verification;

/// <summary>
/// Mutation-tests the source files a patch changed with Stryker.NET (REQ-bgg8, ADR-9x4h): restores the checkout's
/// tool manifest, runs <see cref="MutationOptions.Command"/> in <see cref="MutationOptions.Project"/> with one
/// <c>--mutate</c> per changed file (absolute paths: repository-relative ones match nothing, docs/api-notes/stryker.md)
/// and reads the JSON report. Runs the agent's code like the test command (RISK-004), through <see cref="ProcessRunner"/>
/// without the orchestrator's secrets. A tool that fails gives "not run" with its reason, never an exception.
/// </summary>
public sealed class StrykerMutationTester(MutationOptions options) : IMutationTester
{
  /// <summary>The folder under the checkout's parent where Stryker writes its report.</summary>
  internal const string OutputSuffix = ".mutation";

  public async Task<MutationResult> RunAsync(string checkout, string patch, MutationSettings settings, CancellationToken ct = default)
  {
    var files = UnifiedDiff.SourceFiles(patch);
    if (files.Count == 0)
    {
      return MutationResult.NotRun("no source file changed");
    }

    var root = Path.GetFullPath(checkout);
    var project = Path.GetFullPath(Path.Combine(root, options.Project));
    if (!Directory.Exists(project))
    {
      return MutationResult.NotRun($"the test project folder {options.Project} does not exist");
    }

    var started = DateTimeOffset.UtcNow;
    if (File.Exists(Path.Combine(root, ".config", "dotnet-tools.json")) || File.Exists(Path.Combine(root, "dotnet-tools.json")))
    {
      var restore = await ProcessRunner.RunAsync(root, "dotnet", ["tool", "restore"], options.Timeout, ct);
      if (restore.ExitCode != 0)
      {
        return MutationResult.NotRun("dotnet tool restore failed: " + LastLine(restore.Output));
      }
    }

    var output = root.TrimEnd(Path.DirectorySeparatorChar) + OutputSuffix;
    if (Directory.Exists(output))
    {
      Directory.Delete(output, recursive: true);
    }

    var words = options.Command.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    var arguments = words.Skip(1).ToList();
    foreach (var file in files)
    {
      arguments.AddRange(["--mutate", Path.Combine(root, file)]);
    }

    arguments.AddRange(["--reporter", "json", "--output", output]);
    var left = options.Timeout - (DateTimeOffset.UtcNow - started);
    ProcessRunner.Result stryker;
    try
    {
      stryker = await ProcessRunner.RunAsync(project, words[0], arguments, left > TimeSpan.Zero ? left : TimeSpan.FromSeconds(1), ct);
    }
    catch (System.ComponentModel.Win32Exception e)
    {
      return MutationResult.NotRun($"{words[0]} could not be started: {e.Message}");
    }

    if (stryker.TimedOut)
    {
      return MutationResult.NotRun($"stopped after {options.Timeout}");
    }

    if (stryker.ExitCode != 0)
    {
      return MutationResult.NotRun($"{options.Command} exited with {stryker.ExitCode}: {LastLine(stryker.Output)}");
    }

    var report = Path.Combine(output, "reports", "mutation-report.json");
    if (!File.Exists(report))
    {
      return MutationResult.NotRun($"{options.Command} wrote no report");
    }

    try
    {
      return MutationReport.Parse(await File.ReadAllTextAsync(report, ct), root);
    }
    catch (JsonException e)
    {
      return MutationResult.NotRun("the report could not be read: " + e.Message);
    }
  }

  // The last line a failing tool wrote is usually its reason; the run keeps one line.
  private static string LastLine(string output)
  {
    var line = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault() ?? "no output";
    return line.Length <= 300 ? line : line[..300] + "…";
  }
}
