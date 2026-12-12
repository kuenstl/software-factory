# AGENTS.md — Acme Thermostat (demo repository)

The sample repository the Software Factory's agents change in demo mode.

- Build: `dotnet build`
- Test (defines "done"): `dotnet test`
- Code in `src/Acme.Thermostat/`, tests in `tests/Acme.Thermostat.Tests/`.
- Name tests `Method_WhenCondition_ShouldResult`.
- Never delete or weaken a test. If something is unclear, write an open question into the run report.
- Never change `tests/Acme.Thermostat.Tests/Steps/`: the Reqnroll step definitions the factory's hidden scenarios are checked with. Verification uses them as they are on the base branch.
