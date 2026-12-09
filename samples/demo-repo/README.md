# Acme Thermostat — demo repository

A small C# library with xUnit tests. `HeatingSchedule` (no tests, nested conditions) and
`UsageStatistics` (duplicated code, a swallowed error) are deliberately in need of a
refactoring and a tech-debt scan (ADR-0023). `UsageStatistics` also has a real bug: with no
recorded day its averages are NaN (bug ticket ACME-107, fixed by a `fix-bug` run, ADR-0031).
It has no test yet, so the tests here pass. In demo mode the fake
Bitbucket serves this folder as `ACME/thermostat`, and the FakeExecutor
returns canned patches against it (see
`src/Factory.Executors/Fake/Patches/`).

```bash
dotnet test samples/demo-repo/Acme.Thermostat.sln
```
