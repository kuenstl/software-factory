# Stryker.NET (mutation testing, REQ-bgg8, ADR-9x4h)

`dotnet-stryker` 5.2.0 (Apache-2.0), a .NET tool. Checked against the documentation on GitHub
(`stryker-mutator/stryker-net`, branch `master`, `docs/configuration.md`) and by running it on a copy of
the demo repository on 2026-12-12.

## Options (documented, `docs/configuration.md`)

| Option | What it does |
| --- | --- |
| (none) | "You run stryker from the test project directory." It mutates the project the test project references; with more than one reference `--project <file name>` picks one. |
| `-m`, `--mutate <glob>` | "The mutate option can be used multiple times on the command line." Only files of the mutated project count; `!` excludes. |
| `-r`, `--reporter <name>` | Repeatable; `json` writes `reports/mutation-report.json` (`report-file-name` changes the name, config file only). |
| `-O`, `--output <path>` | "Changes the output path for Stryker logs and reports." Absolute or relative. |
| `-b`, `--break-at <n>` | Non-zero exit when the score is below `n` (CI of the factory's own code, QUAL-013). |
| `--since[:committish]` | Mutates only what changed against a committed target. Not used (ADR-9x4h). |
| `stryker-config.json` | Config file in the folder Stryker runs in, under a `stryker-config` key. |

## Observed with 5.2.0 (not documented)

- In the test project folder of the demo repository, `-m src/Acme.Thermostat/Thermostat.cs`
  (repository-relative) mutated nothing; `-m Thermostat.cs`, `-m **/Thermostat.cs` and the file's
  absolute path each mutated its 12 mutants. The factory passes absolute paths.
- `--help` writes nothing when standard output is not a terminal; the options above come from the docs.
- The JSON report (mutation-testing-elements schema, `schemaVersion` "2") has `files` keyed by the
  absolute path; each file has `mutants[]` with `id`, `mutatorName`, `status`,
  `location.start.line`, `statusReason`. Statuses seen: `Killed`, `Survived`, `Ignored` ("Removed by
  mutate filter" for files outside `--mutate`). The schema also has `Timeout`, `NoCoverage`,
  `CompileError`, `RuntimeError`, `Pending`.
- Score: Stryker printed "The final mutation score is 83.33 %" for 10 Killed, 2 Survived, 1 Ignored,
  that is (Killed + Timeout) / (Killed + Timeout + Survived + NoCoverage).
- Exit code 0 with a score below `thresholds.low`; non-zero only below `break`.
- The dotnet CLI tries to send telemetry; `ProcessRunner` sets `DOTNET_CLI_TELEMETRY_OPTOUT=1`.
