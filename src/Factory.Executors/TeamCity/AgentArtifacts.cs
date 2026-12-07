using System.Text.Json;
using Factory.Core.Bundles;
using Factory.Core.Execution;
using Factory.Executors.Copilot;

namespace Factory.Executors.TeamCity;

/// <summary>
/// Turns the <c>factory-out/</c> files of an agent run on a build server (TeamCity, GitHub Actions)
/// into an <see cref="ExecutionResult"/>, with the same status rules for both (REQ-014 AC9, AC13).
/// </summary>
public static class AgentArtifacts
{
  /// <param name="read">Reads one artifact (an <see cref="AgentFiles"/> path) as text, or <c>null</c> when it is missing.</param>
  /// <param name="where">The build or run, for messages, e.g. <c>Build 1001</c>.</param>
  /// <param name="statusText">The server's own status, shown when the agent never started.</param>
  public static async Task<ExecutionResult> ResultAsync(Func<string, Task<string?>> read, RunManifest manifest, List<string> trajectory, string where, string statusText, DateTimeOffset started, TimeProvider time)
  {
    ExecutionResult Result(ExecutionStatus status, string patch, TestResults tests, (string Summary, IReadOnlyList<string> Questions, IReadOnlyList<string> Steps) report, IReadOnlyList<TokenUsage> usage, IReadOnlyList<string> steps, DateTimeOffset since) =>
      new(status, patch, tests, new RunReport(report.Summary, report.Questions, report.Steps), usage, steps, time.GetUtcNow() - since);

    var agentExit = int.TryParse((await read(AgentFiles.AgentExitCode))?.Trim(), out var code) ? code : (int?)null;
    var patch = await read(AgentFiles.Patch) ?? "";
    var report = RunReportFile.Parse(await read(AgentFiles.RunReport));
    trajectory.AddRange(((await read(AgentFiles.Trajectory)) ?? "").Split('\n').Where(l => l.Trim().Length > 0));
    var tokens = UsageTokens(await read(AgentFiles.Usage));
    var usage = tokens is null ? (IReadOnlyList<TokenUsage>)[] : [new TokenUsage { Source = "model", Tokens = tokens.Value }];

    var stderr = Tail(await read(AgentFiles.AgentStderr), 600);
    if (agentExit is null)
    {
      var why = stderr.Length > 0 ? stderr : statusText;
      return Result(ExecutionStatus.Failed, patch, NotRun(manifest), ($"{where} ended without running the agent: {why}", [], []), usage, trajectory, started);
    }

    if (agentExit is not 0 and not AgentFiles.TimedOut && stderr.Length > 0)
    {
      report = report with { Summary = $"{report.Summary} The agent exited with {agentExit}: {stderr}" };
    }

    if (agentExit == AgentFiles.TimedOut)
    {
      return Result(ExecutionStatus.TimedOut, patch, NotRun(manifest), report, usage, trajectory, started);
    }

    if (manifest.Budget.MaxTokens is { } max && tokens > max)
    {
      // UNVERIFIED shape of the usage file; the CLI cannot be stopped at a token count, so the budget is checked afterwards.
      return Result(ExecutionStatus.BudgetExceeded, patch, NotRun(manifest), report, usage, trajectory, started);
    }

    var testOutput = await read(AgentFiles.TestOutput);
    var tests = testOutput is null || !int.TryParse((await read(AgentFiles.TestExitCode))?.Trim(), out var testExit)
      ? NotRun(manifest) with { Failed = agentExit == 0 ? 1 : 0, Output = "The build published no test result." }
      : TestCommand.Read(manifest.TestCommand, testOutput, testExit);
    var status = agentExit != 0 ? ExecutionStatus.Failed
      : patch.Length == 0 && report.OpenQuestions.Count > 0 ? ExecutionStatus.Blocked
      : tests.Failed > 0 || patch.Length == 0 ? ExecutionStatus.Failed
      : ExecutionStatus.Succeeded;
    return Result(status, patch, tests, report, usage, trajectory, started);
  }

  /// <summary>
  /// Sums every number in the usage file whose property name ends in "tokens" (input, output, cache,
  /// reasoning), except totals ("totalTokens"), which would count them twice.
  /// UNVERIFIED: the CLI's help names these counts but not the JSON shape.
  /// </summary>
  public static long? UsageTokens(string? json)
  {
    if (string.IsNullOrWhiteSpace(json))
    {
      return null;
    }

    try
    {
      using var document = JsonDocument.Parse(json);
      long total = 0;
      void Walk(JsonElement element)
      {
        if (element.ValueKind == JsonValueKind.Object)
        {
          foreach (var property in element.EnumerateObject())
          {
            if (property.Value.ValueKind == JsonValueKind.Number && property.Name.EndsWith("tokens", StringComparison.OrdinalIgnoreCase)
              && !property.Name.Contains("total", StringComparison.OrdinalIgnoreCase) && property.Value.TryGetInt64(out var n))
            {
              total += n;
            }
            else
            {
              Walk(property.Value);
            }
          }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
          foreach (var item in element.EnumerateArray())
          {
            Walk(item);
          }
        }
      }

      Walk(document.RootElement);
      return total;
    }
    catch (JsonException)
    {
      return null;
    }
  }

  private static string Tail(string? text, int max)
  {
    var trimmed = (text ?? "").Trim();
    return trimmed.Length <= max ? trimmed : "…" + trimmed[^max..];
  }

  public static TestResults NotRun(RunManifest manifest) => new(manifest.TestCommand, 0, 0, 0, "Not run");

}
