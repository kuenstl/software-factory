# ADR-0029: Coverage is measured with coverlet's VSTest collector

- **Status:** Accepted
- **Date:** 2026-12-08
- **Requirements:** QUAL-011

## Context

The coverage gate of ADR-0024 used `coverlet.msbuild`. It writes each module's hits when the
test host exits. VSTest kills a test host that has not shut down within about 100 ms of the
end of the run, and coverlet then has no hits for whichever modules it had not written yet.
That module is reported at 0%. coverlet lists this as the known issue "VSTest stops process
execution early" ("Zero or missing coverage result, often only on CI"). Its only documented
fix is the collector. It happened here on CI: on one commit the push run measured 95.5% line,
while the pull-request run measured `Factory.Executors` at 0% and failed the gate at 74.5%,
with all 784 tests passing both times. It also happened once locally.

## Decision

- `tests/Factory.Tests` references `coverlet.collector` 10.1.0 instead of `coverlet.msbuild`.
  The collector writes the hits inside the test host when the run ends, not at process exit.
- `dotnet test SoftwareFactory.sln -p:CollectCoverage=true` stays the command. In
  `Factory.Tests.csproj` it sets the VSTest properties `VSTestCollect` (`XPlat Code Coverage`),
  `VSTestSetting` (`coverage.runsettings`: the same `Include`, `ExcludeByFile` and
  `ExcludeByAttribute` as before, cobertura) and `VSTestResultsDirectory`.
- The collector has no threshold check. A target after `VSTest` (`CoverageGate`) copies the one
  report to `TestResults/coverage/coverage.cobertura.xml`, reads its total `line-rate` and
  `branch-rate` with `XmlPeek` and fails below `CoverageLineThreshold` (94) and
  `CoverageBranchThreshold` (85). It also fails when the report is missing. The thresholds are
  unchanged and still only go up.

## Alternatives

- Find and fix whatever slows the test host's exit: the exit depends on the CI machine's load,
  so a fix cannot be shown to hold, and the next slow dispose brings the problem back.
- Retry the test step in CI: it hides the problem and doubles the run time when it happens.
- Lower the thresholds: forbidden by QUAL-011.

## Consequences

- No coverage table on the console any more. The target prints the two totals, and the
  per-module numbers are in the cobertura report.
- This supersedes only the coverlet.msbuild part of ADR-0024. The gate, its thresholds and CI
  stay as decided there.
