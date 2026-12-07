using Factory.Core.Bundles;
using Factory.Core.Configuration;

namespace Factory.Tests.Runs;

internal static class NightTestData
{
  public static readonly NightWindow Window = new(new TimeOnly(22, 0), new TimeOnly(6, 0), MaxRunsPerNight: 3, MaxParallelRuns: 2);

  public static RunTypeConfig RunType(int maxPatchLines = 200, params string[] protectedPaths) => new(
    "implement-ticket", "", "", "v2", new Dictionary<string, string> { ["v1"] = "one", ["v2"] = "two" }, "dotnet test",
    [], [], [], protectedPaths, maxPatchLines, [], new RunBudget(400_000, 20, TimeSpan.FromMinutes(40)));

  public static FactoryConfig Config() => new(
    "factory", "abc123", new Dictionary<string, RunTypeConfig> { ["implement-ticket"] = RunType() },
    new BudgetsConfig(Window, new RunBudget(400_000, 20, TimeSpan.FromMinutes(40))), []);

  public static DateTimeOffset At(int day, int hour, int minute = 0) => new(2026, 11, day, hour, minute, 0, TimeSpan.Zero);

  public static string Diff(string path, string[] added, string[]? removed = null, bool deleted = false)
  {
    var lines = new List<string> { $"diff --git a/{path} b/{path}", deleted ? "deleted file mode 100644" : "index 1..2 100644", $"--- a/{path}", deleted ? "+++ /dev/null" : $"+++ b/{path}", $"@@ -1,{(removed ?? []).Length} +1,{added.Length} @@" };
    lines.AddRange((removed ?? []).Select(l => "-" + l));
    lines.AddRange(added.Select(l => "+" + l));
    return string.Join('\n', lines) + "\n";
  }
}
