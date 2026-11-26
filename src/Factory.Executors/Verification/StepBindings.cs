using System.Globalization;
using System.Text.RegularExpressions;

namespace Factory.Executors.Verification;

/// <summary>One step pattern and the C# it becomes inside a generated test.</summary>
public sealed record StepBinding(Regex Pattern, Func<Match, string> Code);

/// <summary>
/// Extension point: how a repository's hidden scenarios become tests (REQ-013 AC6).
/// Every repository needs its own; <see cref="DemoThermostatBindings"/> shows the shape.
/// </summary>
/// <param name="TestProject">Repository-relative folder of the test project the scenarios are compiled into.</param>
/// <param name="Usings">Namespaces the generated test file imports.</param>
/// <param name="Setup">Statements that start every scenario (declare the variables the steps use).</param>
public sealed record StepBindings(string TestProject, IReadOnlyList<string> Usings, string Setup, IReadOnlyList<StepBinding> Steps);

/// <summary>Step bindings for the demo thermostat (samples/demo-repo).</summary>
public static class DemoThermostatBindings
{
  private const string Number = @"(\d+(?:\.\d+)?)";

  public static StepBindings Create() => new(
    "tests/Acme.Thermostat.Tests",
    ["Acme.Thermostat"],
    "var t = new Thermostat(20.0); var time = new TimeOnly(12, 0); var rejected = false; "
      + "var schedule = new HeatingSchedule(); var day = DayOfWeek.Monday; var hour = 12; var baseTarget = 20.0;",
    [
      Bind($@"^a (?:thermostat with a )?target of {Number} °C$", m => $"t = new Thermostat({D(m, 1)});"),
      Bind(@"^(?:it is|the time is) (\d{1,2}):(\d{2})$", m => $"time = new TimeOnly({int.Parse(m.Groups[1].Value)}, {int.Parse(m.Groups[2].Value)});"),
      Bind($@"^the effective target is {Number} °C$", m => $"Assert.Equal({D(m, 1)}, t.EffectiveTarget(time));"),
      Bind($@"^the user sets {Number} °C$", m => $"try {{ t.SetTarget({D(m, 1)}); }} catch (ArgumentOutOfRangeException) {{ rejected = true; }}"),
      Bind(@"^the change is rejected$", _ => "Assert.True(rejected, \"the change was accepted\");"),
      Bind($@"^the target stays {Number} °C$", m => $"Assert.Equal({D(m, 1)}, t.TargetTemperature);"),
      // The heating schedule (ACME-105).
      Bind($@"^a base target of {Number} °C$", m => $"baseTarget = {D(m, 1)};"),
      Bind(@"^holiday mode is on$", _ => "schedule.HolidayMode = true;"),
      Bind(@"^it is (Monday|Tuesday|Wednesday|Thursday|Friday|Saturday|Sunday) (\d{1,2}):00$", m => $"day = DayOfWeek.{Day(m)}; hour = {int.Parse(m.Groups[2].Value)};"),
      Bind($@"^the scheduled target is {Number} °C$", m => $"Assert.Equal({D(m, 1)}, schedule.TargetFor(day, hour, baseTarget));"),
      Bind(@"^the period is (\w+)$", m => $"Assert.Equal(\"{m.Groups[1].Value}\", schedule.Describe(day, hour));"),
    ]);

  private static StepBinding Bind(string pattern, Func<Match, string> code) =>
    new(new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), code);

  private static string Day(Match m) => char.ToUpperInvariant(m.Groups[1].Value[0]) + m.Groups[1].Value[1..].ToLowerInvariant();

  private static string D(Match m, int group) =>
    double.Parse(m.Groups[group].Value, CultureInfo.InvariantCulture).ToString("0.0###", CultureInfo.InvariantCulture) + "d";
}
