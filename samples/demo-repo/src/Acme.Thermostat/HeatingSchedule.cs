namespace Acme.Thermostat;

/// <summary>
/// The weekly heating schedule: which target applies at a given day and hour.
/// Grown over several releases and never cleaned up (refactoring ticket ACME-105).
/// It has no tests yet.
/// </summary>
public sealed class HeatingSchedule
{
    public bool HolidayMode;

    public double TargetFor(DayOfWeek day, int hour, double baseTarget)
    {
        if (hour < 0 || hour > 23)
        {
            throw new ArgumentOutOfRangeException(nameof(hour));
        }

        if (HolidayMode)
        {
            return 12.0;
        }

        if (day == DayOfWeek.Saturday || day == DayOfWeek.Sunday)
        {
            if (hour >= 8 && hour < 23)
            {
                return baseTarget;
            }
            else
            {
                if (hour >= 23 || hour < 8)
                {
                    return baseTarget - 3.0;
                }
            }
        }
        else
        {
            if (hour >= 6 && hour < 8)
            {
                return baseTarget;
            }
            else if (hour >= 8 && hour < 17)
            {
                if (day == DayOfWeek.Friday)
                {
                    if (hour >= 14)
                    {
                        return baseTarget;
                    }
                }

                return baseTarget - 2.0;
            }
            else if (hour >= 17 && hour < 22)
            {
                return baseTarget;
            }
            else
            {
                return baseTarget - 3.0;
            }
        }

        return baseTarget;
    }

    public string Describe(DayOfWeek day, int hour)
    {
        if (HolidayMode)
        {
            return "Holiday";
        }

        if (day == DayOfWeek.Saturday || day == DayOfWeek.Sunday)
        {
            if (hour >= 8 && hour < 23)
            {
                return "Comfort";
            }

            return "Night";
        }

        if (hour >= 6 && hour < 8)
        {
            return "Comfort";
        }

        if (hour >= 8 && hour < 17)
        {
            if (day == DayOfWeek.Friday && hour >= 14)
            {
                return "Comfort";
            }

            return "Away";
        }

        if (hour >= 17 && hour < 22)
        {
            return "Comfort";
        }

        return "Night";
    }
}
