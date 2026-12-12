## Changes

- `src/Acme.Thermostat/Thermostat.cs`: Addressed the accepted spec deviation: night mode now ends at 06:00, so 05:59 is still night as the spec says.
- `tests/Acme.Thermostat.Tests/ThermostatTests.cs`: Added the missing test the review asked for: 05:59, the last night minute the spec gives.
