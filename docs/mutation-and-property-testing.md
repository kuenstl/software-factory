# Mutation and property testing

REQ-bgg8, ADR-9x4h. Two ways to check that tests are strong, not only green.

- **Mutation testing** (Stryker.NET) changes the code in small ways (a `<` becomes `<=`, a `+` a `-`,
  a statement disappears) and runs the tests against each change, a *mutant*. A mutant the tests
  notice is *killed*; one they miss *survived*. The share killed is the mutation score.
- **Property tests** (FsCheck) state a rule for every input ("the demand is Heat exactly when the room
  is below the band") and check it against many generated values, shrinking a failure to the smallest
  example.

## What the factory does on every run

For a run type with `mutationTesting: true` (in `factory/run-types.yaml`: `implement-ticket`, `fix-bug`
and `refactor`), verification mutation-tests the C# source files the agent's patch changed, after the
tests and the hidden scenarios and in the same clean checkout:

1. `dotnet tool restore` in the checkout, when it has a tool manifest (`.config/dotnet-tools.json`).
2. `dotnet stryker --mutate <file> … --reporter json --output <folder>` in the test project folder
   `Factory:Mutation:Project` (default `tests/Acme.Thermostat.Tests`).
3. The JSON report becomes the run's score: "10 of 12 mutants killed (83%)", with the surviving mutants
   by file, line and mutator on the run's page and in the pull request description.

Below `mutationThreshold` (60% in the team's run types) the run is flagged: the run's page lists the
flag under "Checks", the Implementation page counts it as a problem, and the pull request description
says so. The run keeps its status; the reviewer decides. If Stryker cannot run (no tool manifest, a
build error, the 20-minute limit), the run says "not run" with the reason and goes on as before.

| Setting | Default | What |
| --- | --- | --- |
| `Factory:Mutation:Tester` | `Stryker` | `Off` switches mutation testing off on this machine. |
| `Factory:Mutation:Command` | `dotnet stryker` | The command; the factory adds `--mutate`, `--reporter`, `--output`. |
| `Factory:Mutation:Project` | `tests/Acme.Thermostat.Tests` | The test project folder Stryker runs in; it mutates the project that one references. |
| `Factory:Mutation:Timeout` | `00:20:00` | How long one mutation test may take. |

## What your repository needs, once

The agent cannot add a package or a tool: it has no network, and `Directory.Packages.props`,
`dotnet-tools.json` and the project files' settings are protected paths. Add both yourself:

```bash
# Stryker.NET as a local tool, so its version is fixed by a commit
dotnet new tool-manifest            # if the repository has none
dotnet tool install dotnet-stryker

# FsCheck in the test project (central package management: the version goes into Directory.Packages.props)
dotnet add tests/YourProduct.Tests package FsCheck.Xunit
```

`FsCheck.Xunit` 3.x works with xUnit v2. Then set `Factory:Mutation:Project` to your test project's
folder. If that test project references more than one project, add a `stryker-config.json` next to it
with the `project` to mutate (Stryker's own option).

Try it on your machine before a night: `dotnet stryker --mutate <absolute path of a file>` in the test
project folder.

## The demo repository

`samples/demo-repo` has both: `.config/dotnet-tools.json` with `dotnet-stryker` 5.2.0 and `FsCheck.Xunit`
3.6.0 in `tests/Acme.Thermostat.Tests`, with one property in `ThermostatProperties.cs`. The agent's skill
`factory/skills/property-tests.md` tells it when to write a property.

## The factory's own code

The factory's tests have FsCheck properties for its pure functions (the diff reader, the Stryker report,
the test output tail, the `git apply` pattern). `Factory.Core` is mutation-tested by the workflow
`.github/workflows/mutation.yml` (weekly and by hand), with a break threshold that only goes up (QUAL-013):

```bash
dotnet tool restore
cd tests/Factory.Tests && dotnet stryker      # reads stryker-config.json there; report in StrykerOutput/
```
