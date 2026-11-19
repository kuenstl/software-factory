# Acme Thermostat — demo repository

A deliberately small C# library with xUnit tests. In demo mode the fake
Bitbucket serves this folder as `ACME/thermostat`, and the FakeExecutor
returns canned patches against it (see
`src/Factory.Executors/Fake/Patches/`).

```bash
dotnet test samples/demo-repo/Acme.Thermostat.sln
```
