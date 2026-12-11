# coverlet.collector (coverage gate, ADR-0029)

`coverlet.collector` 10.1.0 (MIT), replacing `coverlet.msbuild` 10.1.0 (ADR-0024). Checked against
coverlet's [VSTestIntegration.md](https://github.com/coverlet-coverage/coverlet/blob/master/Documentation/VSTestIntegration.md)
and [KnownIssues.md](https://github.com/coverlet-coverage/coverlet/blob/master/Documentation/KnownIssues.md).
The data collector is `friendlyName="XPlat code coverage"`. Its runsettings `Configuration` takes
`Format`, `Include` (`[assembly]type`), `ExcludeByFile` (globs) and `ExcludeByAttribute`, comma-separated.
It writes `coverage.cobertura.xml` into a new GUID folder under the results directory and has no
threshold validation. KnownIssues "VSTest stops process execution early" names the collector as the fix
for msbuild losing a module's hits when VSTest kills the test host.

The VSTest MSBuild properties come from the SDK's `Microsoft.TestPlatform.targets` (.NET SDK 10.0.115):
`VSTestCollect`, `VSTestSetting` (defaults to `RunSettingsFilePath`) and `VSTestResultsDirectory`.
Tried locally: the full suite measures 95.47% line / 87.28% branch with every module present, and a
filtered run fails with "The total line coverage 1.4% is below the specified 94%".
