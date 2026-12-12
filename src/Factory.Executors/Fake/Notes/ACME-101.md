## Changes

- `src/Acme.Thermostat/Thermostat.cs`: Night mode: EffectiveTarget lowers the target by a 3 °C setback between 22:00 and 06:00, as the spec's first rule says; the night window is two constants so the spec's times stay in one place.
- `tests/Acme.Thermostat.Tests/ThermostatTests.cs`: Tests for both sides of the night window, including its edges 22:00, 05:59 and 06:00 from the visible scenarios.
