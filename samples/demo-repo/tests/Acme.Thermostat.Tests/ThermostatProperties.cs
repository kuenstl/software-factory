using FsCheck.Xunit;

namespace Acme.Thermostat.Tests;

/// <summary>Property tests: rules that hold for every temperature, checked with generated values (FsCheck).</summary>
public class ThermostatProperties
{
    private static readonly TimeOnly Noon = new(12, 0);

    // Temperatures in tenths of a degree: whole numbers keep the generated values exact.
    [Property]
    public bool Demand_ForAnyTargetAndRoomTemperature_ShouldHeatBelowTheBandAndStopAboveIt(short targetTenths, short roomTenths)
    {
        var target = targetTenths / 10.0;
        var room = roomTenths / 10.0;
        var expected = room < target - Thermostat.Hysteresis ? HeatingDemand.Heat
            : room > target + Thermostat.Hysteresis ? HeatingDemand.Off
            : HeatingDemand.Hold;

        return new Thermostat(target).Demand(room, Noon) == expected;
    }
}
