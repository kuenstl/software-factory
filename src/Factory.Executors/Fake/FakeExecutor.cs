using System.Reflection;
using System.Text.Json;
using Factory.Core.Bundles;
using Factory.Core.Execution;

namespace Factory.Executors.Fake;

/// <summary>
/// Returns a canned patch and run report for the demo repository
/// (<c>samples/demo-repo</c>), without an agent. Used in demo mode and tests
/// (REQ-001). A ticket with a file <c>Fake/Patches/&lt;ticket key&gt;.diff</c>
/// succeeds with that patch; any other ticket ends <see cref="ExecutionStatus.Blocked"/>
/// with an open question, as a real agent should when it cannot proceed.
/// In a task bundle of the task loop (REQ-026) it returns <c>&lt;key&gt;.task&lt;N&gt;.diff</c>
/// (<c>.task&lt;N&gt;.fix&lt;R&gt;.diff</c> for fix round R); see <see cref="LoadTaskPatch"/>.
/// </summary>
public sealed class FakeExecutor : IExecutor
{
  public const string ExecutorName = "fake";

  private static readonly TimeSpan CannedDuration = TimeSpan.FromMinutes(7);

  public string Name => ExecutorName;

  /// <summary>The ticket keys that have a canned patch.</summary>
  public static IReadOnlyList<string> CannedTickets { get; } = typeof(FakeExecutor).Assembly
    .GetManifestResourceNames()
    .Where(n => n.StartsWith(ResourcePrefix, StringComparison.Ordinal) && n.EndsWith(".diff", StringComparison.Ordinal))
    .Select(n => n[ResourcePrefix.Length..^".diff".Length].Split('.')[0])
    .Distinct()
    .Order(StringComparer.Ordinal)
    .ToList();

  private static string ResourcePrefix => typeof(FakeExecutor).Namespace + ".Patches.";

  public Task<ExecutionResult> ExecuteAsync(ContextBundle bundle, WorkspaceInfo workspace, CancellationToken ct)
  {
    ct.ThrowIfCancellationRequested();
    var manifest = bundle.Manifest;
    var patch = manifest.Step is { } step
      ? LoadTaskPatch(manifest.TicketKey, manifest.PromptVersion, step)
      : LoadPatch(manifest.TicketKey, manifest.PromptVersion);
    var result = patch is null ? Blocked(manifest) : Succeeded(manifest, patch);
    return Task.FromResult(result);
  }

  /// <summary>
  /// The canned patch of <paramref name="ticketKey"/>: <c>&lt;key&gt;.&lt;version&gt;.diff</c> when there is
  /// one for the prompt version (the demo night's A/B and guard cases), else <c>&lt;key&gt;.diff</c>, else <c>null</c>.
  /// </summary>
  public static string? LoadPatch(string ticketKey, string? promptVersion = null) =>
    (promptVersion is null ? null : Resource($"{ticketKey}.{promptVersion}")) ?? Resource(ticketKey);

  /// <summary>
  /// The canned patch of one task session: <c>&lt;key&gt;.task&lt;N&gt;.diff</c>, or <c>&lt;key&gt;.task&lt;N&gt;.fix&lt;R&gt;.diff</c>
  /// in fix round R. A ticket without task patches gets its whole canned patch in task 1, round 0.
  /// Any other session has nothing left to change and returns an empty patch; <c>null</c> when the ticket has no canned patch.
  /// </summary>
  public static string? LoadTaskPatch(string ticketKey, string? promptVersion, TaskStep step)
  {
    var name = $"{ticketKey}.task{step.Task}" + (step.Round > 0 ? $".fix{step.Round}" : "");
    if (Resource(name) is { } patch)
    {
      return patch;
    }

    var whole = LoadPatch(ticketKey, promptVersion);
    if (whole is null)
    {
      return null;
    }

    var hasTaskPatches = typeof(FakeExecutor).Assembly.GetManifestResourceNames()
      .Any(n => n.StartsWith($"{ResourcePrefix}{ticketKey}.task", StringComparison.Ordinal));
    return !hasTaskPatches && step is { Task: 1, Round: 0 } ? whole : "";
  }

  private static string? Resource(string name)
  {
    using var stream = typeof(FakeExecutor).Assembly.GetManifestResourceStream(ResourcePrefix + name + ".diff");
    if (stream is null)
    {
      return null;
    }

    using var reader = new StreamReader(stream);
    return reader.ReadToEnd();
  }

  private static ExecutionResult Succeeded(RunManifest manifest, string patch)
  {
    var steps = manifest.Step is { } step
      ? new[]
      {
        $"Read task-brief.md: task {step.Task}, round {step.Round}",
        patch.Length == 0 ? "Nothing left to change for this task" : "Changed the files of the task test-first",
        $"Ran `{manifest.TestCommand}`: all tests passed",
      }
      : new[]
    {
      "Read task.md, spec.md and the impact files",
      "Changed src/Acme.Thermostat/Thermostat.cs",
      "Added tests in tests/Acme.Thermostat.Tests/ThermostatTests.cs",
      $"Ran `{manifest.TestCommand}`: all tests passed",
    };
    return new ExecutionResult(
      ExecutionStatus.Succeeded,
      patch,
      new TestResults(manifest.TestCommand, Passed: CountAddedTests(patch) + 4, Failed: 0, Skipped: 0, Output: "Passed! (canned)"),
      new RunReport($"Implemented {manifest.TicketKey} as specified (canned demo result).", [], steps),
      CannedTokens(),
      Trajectory(manifest, steps),
      CannedDuration);
  }

  private static ExecutionResult Blocked(RunManifest manifest)
  {
    var question = $"The spec of {manifest.TicketKey} does not say enough to implement it safely; please clarify the expected behaviour.";
    var steps = new[] { "Read task.md and spec.md", "Stopped: open question written instead of guessing" };
    return new ExecutionResult(
      ExecutionStatus.Blocked,
      "",
      new TestResults(manifest.TestCommand, 0, 0, 0, "Not run"),
      new RunReport($"Blocked on {manifest.TicketKey}.", [question], steps),
      CannedTokens(),
      Trajectory(manifest, steps),
      TimeSpan.FromMinutes(2));
  }

  // A [Fact] or [Theory] line added by the patch counts as one test; good enough for a canned result.
  private static int CountAddedTests(string patch) => patch
    .Split('\n')
    .Count(l => l.StartsWith("+    [Fact]", StringComparison.Ordinal) || l.StartsWith("+    [Theory]", StringComparison.Ordinal));

  private static IReadOnlyList<TokenUsage> CannedTokens() =>
  [
    new() { Source = "prompt", Tokens = 1_200 },
    new() { Source = "spec", Tokens = 800 },
    new() { Source = "repository", Tokens = 6_500 },
    new() { Source = "tool-output", Tokens = 2_100 },
  ];

  private static IReadOnlyList<string> Trajectory(RunManifest manifest, IEnumerable<string> steps) => steps
    .Select((step, i) => JsonSerializer.Serialize(new { seq = i + 1, run = manifest.RunId, step }))
    .ToList();
}
