# Acme Thermostat — demo repository

A small C# library with xUnit tests. `HeatingSchedule` (no tests, nested conditions) and
`UsageStatistics` (duplicated code, a swallowed error) are deliberately in need of a
refactoring and a tech-debt scan (ADR-0018). In demo mode the fake
Bitbucket serves this folder as `ACME/thermostat`, and the FakeExecutor
returns canned patches against it (see
`src/Factory.Executors/Fake/Patches/`).

```bash
dotnet test samples/demo-repo/Acme.Thermostat.sln
```
