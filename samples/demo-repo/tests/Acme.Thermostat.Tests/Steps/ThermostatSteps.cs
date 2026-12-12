using System.Globalization;
using Reqnroll;

namespace Acme.Thermostat.Tests.Steps;

/// <summary>
/// Reqnroll step definitions for the Software Factory's hidden scenarios (ADR-0081). The factory runs
/// them as they are on the base branch; a change here changes how every run is checked. The steps
/// come from plain-language examples, so each matches under any keyword (<c>StepDefinition</c>).
/// </summary>
[Binding]
public sealed class ThermostatSteps
{
    private const string Number = @"(\d+(?:\.\d+)?)";

    private Thermostat _thermostat = new(20.0);
    private TimeOnly _time = new(12, 0);
    private bool _rejected;
    private readonly HeatingSchedule _schedule = new();
    private DayOfWeek _day = DayOfWeek.Monday;
    private int _hour = 12;
    private double _baseTarget = 20.0;
    private UsageStatistics _statistics = new();

    [StepDefinition($@"^a (?:thermostat with a )?target of {Number} °C$")]
    public void GivenATarget(string celsius) => _thermostat = new Thermostat(Value(celsius));

    [StepDefinition(@"^(?:it is|the time is) (\d{1,2}):(\d{2})$")]
    public void WhenItIs(int hour, int minute) => _time = new TimeOnly(hour, minute);

    [StepDefinition($@"^the effective target is {Number} °C$")]
    public void ThenTheEffectiveTargetIs(string celsius) => Assert.Equal(Value(celsius), _thermostat.EffectiveTarget(_time));

    [StepDefinition($@"^the user sets {Number} °C$")]
    public void WhenTheUserSets(string celsius)
    {
        try
        {
            _thermostat.SetTarget(Value(celsius));
        }
        catch (ArgumentOutOfRangeException)
        {
            _rejected = true;
        }
    }

    [StepDefinition(@"^the change is rejected$")]
    public void ThenTheChangeIsRejected() => Assert.True(_rejected, "the change was accepted");

    [StepDefinition($@"^the target stays {Number} °C$")]
    public void ThenTheTargetStays(string celsius) => Assert.Equal(Value(celsius), _thermostat.TargetTemperature);

    // The heating schedule (ACME-105).
    [StepDefinition($@"^a base target of {Number} °C$")]
    public void GivenABaseTarget(string celsius) => _baseTarget = Value(celsius);

    [StepDefinition(@"^holiday mode is on$")]
    public void GivenHolidayMode() => _schedule.HolidayMode = true;

    [StepDefinition(@"^it is (Monday|Tuesday|Wednesday|Thursday|Friday|Saturday|Sunday) (\d{1,2}):00$")]
    public void WhenItIsDay(string day, int hour)
    {
        _day = Enum.Parse<DayOfWeek>(day, ignoreCase: true);
        _hour = hour;
    }

    [StepDefinition($@"^the scheduled target is {Number} °C$")]
    public void ThenTheScheduledTargetIs(string celsius) => Assert.Equal(Value(celsius), _schedule.TargetFor(_day, _hour, _baseTarget));

    [StepDefinition(@"^the period is (\w+)$")]
    public void ThenThePeriodIs(string period) => Assert.Equal(period, _schedule.Describe(_day, _hour));

    // The energy screen's usage statistics (bug ACME-107).
    [StepDefinition(@"^no heating hours are recorded$")]
    public void GivenNoHeatingHours() => _statistics = new UsageStatistics();

    [StepDefinition($@"^{Number} hours are recorded on each of (\d+) days$")]
    public void GivenHoursAreRecorded(string hours, int days)
    {
        for (var i = 0; i < days; i++)
        {
            _statistics.Record(Value(hours));
        }
    }

    [StepDefinition(@"^the energy screen opens$")]
    public void WhenTheEnergyScreenOpens() => _ = _statistics.HoursPerDay.Count;

    [StepDefinition($@"^the average of the last (week|month) is {Number} hours?$")]
    public void ThenTheAverageIs(string period, string hours) =>
        Assert.Equal(Value(hours), period == "week" ? _statistics.AverageLastWeek() : _statistics.AverageLastMonth());

    private static double Value(string number) => double.Parse(number, CultureInfo.InvariantCulture);
}
