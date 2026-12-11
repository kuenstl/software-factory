using Factory.Core.Domain;
using Factory.Core.Planning;

namespace Factory.Executors.Fake;

/// <summary>
/// The planning agent of demo mode (REQ-034): fixed research and plans for the demo tickets
/// ACME-101, 102, 104, 105 and 107; other tickets get one task per rule that names no file
/// yet, so check 2 asks the developer to add them (ADR-0048). ACME-104's plan has a task of size L on purpose, so the demo shows a red check and
/// the split. Splitting makes one task per file, keeping the rules and the check.
/// </summary>
public sealed class DemoPlanningAgent : IPlanningAgent
{
  private const string ThermostatTests = "tests/Acme.Thermostat.Tests/ThermostatTests.cs";
  private const string Thermostat = "src/Acme.Thermostat/Thermostat.cs";

  private sealed record Curated(string Research, PlanTask[] Tasks, string Risks, string Rollback, string OutOfScope);

  private static readonly Dictionary<string, Curated> Demo = new(StringComparer.Ordinal)
  {
    ["ACME-101"] = new(
      """
      - `src/Acme.Thermostat/Thermostat.cs` holds `Target` and computes no effective target yet; the clock is passed in as a `TimeOnly`.
      - `tests/Acme.Thermostat.Tests/ThermostatTests.cs` uses one `[Fact]` per behaviour with `Method_WhenCondition_ShouldResult` names.
      - Risk: the window crosses midnight, so 22:00 to 06:00 is two ranges.
      """,
      [
        Make("Lower the effective target between 22:00 and 06:00", [Thermostat, ThermostatTests], [1], "ThermostatTests: EffectiveTarget_WhenAtNight_ShouldBeThreeDegreesLower (23:00 and 05:59)", TaskSize.M),
        Make("Keep the set target by day", [Thermostat, ThermostatTests], [2], "ThermostatTests: EffectiveTarget_WhenByDay_ShouldBeTheSetTarget (12:00)", TaskSize.S),
      ],
      "The night window crosses midnight; an off-by-one at 06:00 or 22:00 heats or cools a room for an hour.",
      "Revert the pull request; the effective target falls back to the set target.",
      "Configuring the night window or the 3 °C; holiday mode."),
    ["ACME-102"] = new(
      """
      - `src/Acme.Thermostat/Thermostat.cs` sets `Target` without any range check.
      - Callers expect a setter that throws no exception; a rejected change must be reported, not thrown.
      """,
      [
        Make("Reject targets outside 5 to 30 °C", [Thermostat, ThermostatTests], [1], "ThermostatTests: SetTarget_WhenOutsideSafeRange_ShouldBeRejected (4 °C and 31 °C)", TaskSize.S),
        Make("Keep the current target after a rejected change", [Thermostat, ThermostatTests], [2], "ThermostatTests: SetTarget_WhenRejected_ShouldKeepTheCurrentTarget", TaskSize.S),
      ],
      "Existing callers that set targets outside the range today change behaviour.",
      "Revert the pull request.",
      "Showing the rejection on the device's screen."),
    ["ACME-104"] = new(
      """
      - `src/Acme.Thermostat/Thermostat.cs` has no firmware version; the status screen text is built in the same class.
      - The firmware version is known at build time from `Directory.Build.props`.
      """,
      [
        Make("Read the firmware version and show it on the status screen", [Thermostat, "src/Acme.Thermostat/Acme.Thermostat.csproj", ThermostatTests], [1], "ThermostatTests: StatusScreen_WhenOpened_ShouldShowTheFirmwareVersion", TaskSize.L),
      ],
      "Changing the project file touches the build of every developer machine (risk zone high).",
      "Revert the pull request.",
      "Showing the version anywhere but the status screen."),
    ["ACME-105"] = new(
      """
      - `src/Acme.Thermostat/HeatingSchedule.cs` decides periods with nested `if` statements per weekday.
      - No test covers the schedule yet: characterisation tests come first.
      - Risk zone high: `*Heating*.cs` controls the boiler.
      """,
      [
        Make("Pin the weekday periods with characterisation tests", ["tests/Acme.Thermostat.Tests/HeatingScheduleTests.cs"], [1], "HeatingScheduleTests pass on the current code (Monday 07:00, 09:00, Friday 15:00)", TaskSize.S),
        Make("Pin the weekend periods and holiday mode", ["tests/Acme.Thermostat.Tests/HeatingScheduleTests.cs"], [2, 3], "HeatingScheduleTests pass on the current code (Saturday, Sunday, holiday)", TaskSize.S),
        Make("Turn the schedule into a table of periods", ["src/Acme.Thermostat/HeatingSchedule.cs"], [1, 2, 3], "Every HeatingScheduleTests test still passes, unchanged", TaskSize.M),
      ],
      "A changed period heats or freezes a room; the characterisation tests must pass before and after.",
      "Revert the pull request; the tests stay and still pass on the old code.",
      "New periods or a configurable schedule."),
    ["ACME-107"] = new(
      """
      - `src/Acme.Thermostat/UsageStatistics.cs` divides by the number of recorded days, which is 0 for a new thermostat.
      - `tests/Acme.Thermostat.Tests/UsageStatisticsTests.cs` covers averages over recorded days only.
      """,
      [
        Make("Average an empty history to zero", ["src/Acme.Thermostat/UsageStatistics.cs", "tests/Acme.Thermostat.Tests/UsageStatisticsTests.cs"], [1], "UsageStatisticsTests: Average_WhenNoHoursRecorded_ShouldBeZero (week and month)", TaskSize.S),
        Make("Keep the average of recorded days", ["tests/Acme.Thermostat.Tests/UsageStatisticsTests.cs"], [2], "UsageStatisticsTests: Average_WhenThreeDaysRecorded_ShouldBeFourHours", TaskSize.S),
      ],
      "Low: one division, covered by tests.",
      "Revert the pull request.",
      "Other statistics on the energy screen."),
  };

  public Task<string> ResearchAsync(PlanningPrompt prompt, CancellationToken ct = default) =>
    Task.FromResult(Demo.TryGetValue(DemoTickets.Curated(prompt.Ticket.Key), out var curated)
      ? curated.Research.Trim()
      : "- No research for this ticket in demo mode: name the files of each task before approving.");

  public Task<PlanProposal> PlanAsync(PlanningPrompt prompt, string research, CancellationToken ct = default)
  {
    if (Demo.TryGetValue(DemoTickets.Curated(prompt.Ticket.Key), out var curated) && curated.Tasks.SelectMany(t => t.Rules).All(r => r <= prompt.Rules.Count))
    {
      return Task.FromResult(new PlanProposal(curated.Tasks.Select(Copy).ToList(), curated.Risks, curated.Rollback, curated.OutOfScope, []));
    }

    var tasks = prompt.Rules
      .Select((rule, i) => Make(rule, [], [i + 1], $"A test for each example of rule {i + 1} passes", TaskSize.M))
      .ToList();
    return Task.FromResult(new PlanProposal(tasks, "Only the files the tasks name change.", "Revert the pull request.", "Anything the spec does not name.", []));
  }

  public Task<IReadOnlyList<PlanTask>> SplitAsync(PlanningPrompt prompt, PlanTask task, CancellationToken ct = default)
  {
    IReadOnlyList<PlanTask> parts = task.Files.Count <= 1
      ? [Copy(task, size: TaskSize.M)]
      : task.Files.Select(f => new PlanTask
      {
        Title = $"{task.Title}: {Path.GetFileName(f)}",
        Files = [f],
        Rules = [.. task.Rules],
        Check = task.Check,
        Size = TaskSize.M,
      }).ToList();
    return Task.FromResult(parts);
  }

  private static PlanTask Make(string title, string[] files, int[] rules, string check, TaskSize size) =>
    new() { Title = title, Files = [.. files], Rules = [.. rules], Check = check, Size = size };

  private static PlanTask Copy(PlanTask task) => Copy(task, task.Size);

  private static PlanTask Copy(PlanTask task, TaskSize size) =>
    new() { Title = task.Title, Files = [.. task.Files], Rules = [.. task.Rules], Check = task.Check, Size = size };
}
