## Summary

Scanned src/ and tests/ of the thermostat for tech debt (canned demo result). Five findings; nothing was changed.

## Open questions

- src/Acme.Thermostat/UsageStatistics.cs: AverageLastWeek and AverageLastMonth repeat the same loop; only the number of days differs.
- src/Acme.Thermostat/UsageStatistics.cs: the catch-all returns 0, but with no recorded days the division gives NaN, so the catch never fires and the energy screen shows NaN.
- src/Acme.Thermostat/UsageStatistics.cs: HoursPerDay is a public mutable list that grows without limit (see the TODO); callers can change the history.
- src/Acme.Thermostat/HeatingSchedule.cs: no tests; TargetFor and Describe repeat the same hour ranges in nested conditions (ACME-105 covers this).
- src/Acme.Thermostat/HeatingSchedule.cs: HolidayMode is a public field, not a property.

## Steps taken

- Read AGENTS.md, task.md and the files under src/ and tests/
- Ran `dotnet build` and `dotnet test`: all tests passed
- Compared each class with skills/csharp-conventions.md
- Wrote the findings into the run report; changed no file
