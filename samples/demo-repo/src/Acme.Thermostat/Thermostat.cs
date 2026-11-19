namespace Acme.Thermostat;

/// <summary>A room thermostat with a target temperature in degrees Celsius.</summary>
public sealed class Thermostat
{
    /// <summary>The band around the target in which the thermostat holds.</summary>
    public const double Hysteresis = 0.5;

    public Thermostat(double targetTemperature = 20.0)
    {
        TargetTemperature = targetTemperature;
    }

    public double TargetTemperature { get; private set; }

    public void SetTarget(double celsius)
    {
        TargetTemperature = celsius;
    }

    /// <summary>The target that applies at <paramref name="time"/>.</summary>
    public double EffectiveTarget(TimeOnly time) => TargetTemperature;

    public HeatingDemand Demand(double currentTemperature, TimeOnly time)
    {
        var target = EffectiveTarget(time);
        if (currentTemperature < target - Hysteresis)
        {
            return HeatingDemand.Heat;
        }

        return currentTemperature > target + Hysteresis ? HeatingDemand.Off : HeatingDemand.Hold;
    }
}
