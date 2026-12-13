# AGENTS.md — Acme Thermostat (demo repository)

The sample repository the Software Factory's agents change in demo mode.

- Build: `dotnet build`
- Test (defines "done"): `dotnet test`
- Code in `src/Acme.Thermostat/`, tests in `tests/Acme.Thermostat.Tests/`.
- Name tests `Method_WhenCondition_ShouldResult`.
- Property tests: `FsCheck.Xunit` is referenced; write `[Property]` tests for rules that hold over a range of inputs (`ThermostatProperties.cs`).
- The factory mutation-tests the code you change with Stryker.NET (`.config/dotnet-tools.json`): assert exact results and boundaries.
- Never delete or weaken a test. If something is unclear, write an open question into the run report.
- Never change `tests/Acme.Thermostat.Tests/Steps/`: the Reqnroll step definitions the factory's hidden scenarios are checked with. Verification uses them as they are on the base branch.
