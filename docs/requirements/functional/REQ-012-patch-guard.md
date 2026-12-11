## REQ-012: Patch guard

- **Status:** Implemented
- **Milestone:** 6
- **Rationale:** Agents must not weaken the safety net they are measured by.
- **Gherkin:** `Acceptance/Features/DemoNight.feature`, `Acceptance/Features/PatchGuard.feature`
- **Tests:** `Runs/PatchGuardTests` (build settings, protected extensions, waits in tests), `Runs/UnifiedDiffTests`
- **Implementation:** `Factory.Core/Guard/*`, `factory/run-types.yaml`

### User story

As a team, I want every patch checked before it is pushed, so that agents cannot change protected files or weaken tests unnoticed.

### Acceptance criteria

1. The guard rejects or flags a patch that touches protected paths (`.teamcity/`, CI config, `AGENTS.md`, `factory/`, skills) unless the run type allows it.
2. It rejects or flags a patch that deletes tests, removes assertions, adds skip or ignore attributes, or weakens existing tests.
3. It rejects or flags a patch that exceeds the run type's size limit.
4. Rejections appear on the Implementation page (REQ-006) with the reason.
5. Findings are either **reject** (the patch is not pushed and the run is Rejected) or **flag** (pushed, shown on the Implementation page and in the pull request).
6. Reject: a changed path under a protected path of the run type (a protected folder such as `factory/` and a protected file such as `AGENTS.md` match in any folder, a protected extension such as `*.runsettings` matches every file with it); a deleted test file; an added skip or ignore (`Skip =`, `[Ignore`, `[Skip`, `.Skip(`, `@Ignore`, `@Disabled`); fewer assertion lines in a test file than before; more changed lines than `maxPatchLines`.
7. Flag: changed (not removed) assertion lines in an existing test file; an added build step that runs a command (`<Exec`, `<Target`, `<UsingTask`) in a build file.
8. Reject what the guard cannot fully check, because `git apply` could still apply it: any line outside a `diff --git` section or outside the line counts of a hunk (for example a plain `---`/`+++` diff), a binary patch, a symbolic link or submodule (mode `120000` or `160000`), a path in a `.git` folder, and a test file moved (renamed) to a path that is not a test file. Protected paths match regardless of case; git's quoted paths are unquoted first.
9. Reject, in a build file (`*.csproj`, `*.fsproj`, `*.vbproj`, `*.proj`, `*.props`, `*.targets`, `*.runsettings`, `*.rsp`), an added line that changes which tests are built or run (`IsTestProject`, `TestCaseFilter`, `RunSettingsFilePath`, `VSTest…`, `<Compile Remove`): such a setting switches tests off without touching a test file, and verification would run the same reduced test command (ADR-0018). The demo run types also protect `Directory.Build.props`, `Directory.Build.targets`, `Directory.Build.rsp`, `Directory.Packages.props`, `nuget.config`, `global.json`, `dotnet-tools.json`, `xunit.runner.json`, `*.runsettings`, `.gitattributes` and `.gitmodules`.
10. Flag an added wait in a test file (`Thread.Sleep`, `Task.Delay`, `await Task.Delay`, `sleep(`, `setTimeout(`, `time.sleep`): a wait hides a race instead of testing it (workshop slide "Test-weakening checks").

### Business rules

- Test files: a path with a `test` or `tests` folder, or a file name ending in `Test`, `Tests`, `Spec` or `.feature`.
- Assertion lines: lines containing `Assert.`, `.Should`, `Expect(`, `Verify(` or `assert`.
- Binary files are rejected rather than skipped: the guard cannot tell a changed test from a harmless asset (ADR-0017).

### Out of scope

- Rewriting patches.

### Open questions

- None (reject vs flag decided in milestone 6, recorded above).
