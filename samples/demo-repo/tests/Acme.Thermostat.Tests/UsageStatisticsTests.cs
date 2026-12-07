namespace Acme.Thermostat.Tests;

public class UsageStatisticsTests
{
    [Fact]
    public void AverageLastWeek_WhenTenDaysAreRecorded_ShouldAverageTheLastSeven()
    {
        var statistics = new UsageStatistics();
        foreach (var hours in new[] { 9.0, 9.0, 9.0, 1.0, 2.0, 3.0, 4.0, 5.0, 6.0, 7.0 })
        {
            statistics.Record(hours);
        }

        Assert.Equal(4.0, statistics.AverageLastWeek());
    }
}
