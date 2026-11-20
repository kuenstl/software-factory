namespace Acme.Thermostat.Tests;

public class ThermostatTests
{
    private static readonly TimeOnly Noon = new(12, 0);

    [Fact]
    public void SetTarget_WhenCalled_ShouldChangeTheTarget()
    {
        var thermostat = new Thermostat();

        thermostat.SetTarget(21.5);

        Assert.Equal(21.5, thermostat.TargetTemperature);
    }

    [Fact]
    public void Demand_WhenRoomIsColderThanTheBand_ShouldHeat()
    {
        var thermostat = new Thermostat(20.0);

        Assert.Equal(HeatingDemand.Heat, thermostat.Demand(19.0, Noon));
    }

    [Fact]
    public void Demand_WhenRoomIsWithinTheBand_ShouldHold()
    {
        var thermostat = new Thermostat(20.0);

        Assert.Equal(HeatingDemand.Hold, thermostat.Demand(20.3, Noon));
    }

    [Fact]
    public void Demand_WhenRoomIsWarmerThanTheBand_ShouldBeOff()
    {
        var thermostat = new Thermostat(20.0);

        Assert.Equal(HeatingDemand.Off, thermostat.Demand(21.0, Noon));
    }
}
