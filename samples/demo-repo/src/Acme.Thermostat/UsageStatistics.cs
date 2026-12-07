namespace Acme.Thermostat;

/// <summary>Heating hours per day, for the energy screen.</summary>
public sealed class UsageStatistics
{
    // TODO: limit the history; it grows forever on a device that is never restarted.
    public List<double> HoursPerDay = new();

    public void Record(double hours)
    {
        HoursPerDay.Add(hours);
    }

    public double AverageLastWeek()
    {
        try
        {
            var days = HoursPerDay.Skip(Math.Max(0, HoursPerDay.Count - 7)).ToList();
            double sum = 0;
            foreach (var d in days)
            {
                sum += d;
            }

            return Math.Round(sum / days.Count, 1);
        }
        catch
        {
            return 0;
        }
    }

    public double AverageLastMonth()
    {
        try
        {
            var days = HoursPerDay.Skip(Math.Max(0, HoursPerDay.Count - 30)).ToList();
            double sum = 0;
            foreach (var d in days)
            {
                sum += d;
            }

            return Math.Round(sum / days.Count, 1);
        }
        catch
        {
            return 0;
        }
    }
}
