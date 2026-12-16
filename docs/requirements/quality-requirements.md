# Quality requirements

How well the factory must work. The security properties come from the
"Ground rules" and "Security requirements" of [docs/IMPLEMENTATION.md](../IMPLEMENTATION.md).

| Requirement | Title | Status | Scenario / measure |
| --- | --- | --- | --- |
| [QUAL-001](#qual-001-executors-never-hold-tokens) | Executors never hold tokens | Accepted | Only the orchestrator holds Jira, Bitbucket and TeamCity tokens. `Factory.Executors` must not reference `Factory.Connectors` (ArchitectureTests); bundles and TeamCity build parameters carry no tokens except the Copilot token for the TeamCity build. The agent runtimes on the orchestrator hold only their model credential (the Copilot token or the Anthropic API key, ADR-0039). |
| [QUAL-002](#qual-002-hidden-scenarios-stay-in-the-orchestrator) | Hidden scenarios stay in the orchestrator | Accepted | Hidden scenarios are stored only in the factory database and never written into a bundle, workspace or Jira, and reach Bitbucket or GitHub only in the acceptance commit of a pull request, after the run they graded was verified (ADR-phw6). Only the factory's step writer, a separate read-only session that never writes the change, reads them before (REQ-qj87). Bundle validation fails on any `.feature` file and on any hidden scenario text in a bundle file (milestone 3). |
| [QUAL-003](#qual-003-runs-without-customer-systems) | Runs without customer systems | Implemented | Every external system has an interface and an in-memory fake; demo mode runs the full flow with `dotnet run` (REQ-001). All tests run against the fakes. |
| [QUAL-004](#qual-004-untrusted-input) | Untrusted input | Accepted | Ticket text, PR comments and repository content reach prompts only as clearly delimited data. Agents never get network or push tools. |
| [QUAL-005](#qual-005-secrets) | Secrets | Accepted | Tokens come from a secrets provider (environment variables for dev, DPAPI-NG file bound to the gMSA via Data Protection, vault stub). Never from `appsettings.json`, never logged, masked in output. |
| [QUAL-006](#qual-006-one-audited-write-path) | One audited write path | Accepted | Every outbound write (Jira comment, branch push, PR, Bitbucket comment) goes through one place in the code and is recorded in the audit log. |
| [QUAL-007](#qual-007-reproducible-runs) | Reproducible runs | Accepted | Every run stores the git commit of `factory/` and its bundle; a failed night can be replayed. Fakes and the FakeExecutor are deterministic. |
| [QUAL-008](#qual-008-traceability) | Traceability | Implemented | Requirement files, the index, `traceability.md`, Gherkin tags, the ADR index and the arc42 §9 decision log agree, and all twelve arc42 sections exist (DocumentationTests). The indexes are generated from the ADR and requirement files and not committed, so parallel branches do not conflict, and no ADR or requirement number is used twice (ADR-0061, ADR-0071). New ones get random IDs, so parallel branches do not clash (ADR-4gnq). |
| [QUAL-009](#qual-009-readable-for-workshop-participants) | Readable for workshop participants | Accepted | Small classes, plain dependency injection, XML doc comments on extension points. |
| [QUAL-010](#qual-010-transport-and-sensitive-data) | Transport and sensitive data | Accepted | HTTPS only outside demo mode. Trajectories and run reports are stored with restricted file permissions and are never exposed without authentication. |
| [QUAL-011](#qual-011-coverage-gate) | Coverage gate | Implemented | Total line and branch coverage of `src/` stays at or above the thresholds in `Factory.Tests.csproj` (94% line, 85% branch since ADR-0025); `dotnet test -p:CollectCoverage=true` fails below them. Thresholds only go up. |
| [QUAL-012](#qual-012-licensing-and-third-party-notices) | Licensing and third-party notices | Implemented | The repository is MIT-licensed (`LICENSE`). Every third-party asset checked in and every package compiled into the built UI is listed with its license text in `THIRD-PARTY-NOTICES.md`, and the UI build ships `LICENSE` and the notices next to the bundle. |
| [QUAL-013](#qual-013-mutation-score-of-the-factorys-checks) | Mutation score of the factory's checks | Implemented | The mutation score of the patch guard, verification and run code of `Factory.Core` (`tests/Factory.Tests/stryker-config.json`) stays at or above the break threshold there (85%); the weekly `mutation.yml` workflow fails below it. The threshold only goes up. |

## QUAL-001: Executors never hold tokens

The core security property. An executor gets a context bundle and a workspace,
nothing else. It cannot push; the orchestrator checks the patch and pushes.

Code the agent wrote runs on the orchestrator (the test command, verification)
and on build agents. Since ADR-0017 every such process gets the orchestrator's
environment without secrets (`Factory.Core/Secrets/ChildEnvironment`), and git
never runs a command a workspace's configuration names.

That code runs as the orchestrator's account, so a clean environment alone does
not keep tokens from it (ADR-0018). Since ADR-0018 git also reads no global or
system configuration (`Factory.Core/Secrets/GitIsolation`), so a `~/.gitconfig`
the agent's code wrote never sees the push token; on Linux the orchestrator's
process is not readable by its own account (`ProcessHardening`); and on a
TeamCity agent only the CLI ever has the Copilot token in its environment. The
remaining gap, files the account can read, is RISK-001 and RISK-004.

## QUAL-002: Hidden scenarios stay in the orchestrator

The holdout set only scores a run afterwards. If an agent saw it, the score
would be meaningless.

The agent that writes the change never sees it. The step writer (REQ-qj87) reads
it to write step definitions, in its own read-only session that produces no
change; the pull request publishes the scenarios only once they have graded the
run (ADR-phw6).

## QUAL-003: Runs without customer systems

The workshop and development must not depend on a customer's Jira,
Bitbucket, TeamCity or Copilot licence.

## QUAL-004: Untrusted input

Demo ticket ACME-104 contains a prompt-injection line on purpose. Since
milestone 3, ticket text, specs and impact files reach `prompt.md`,
`task.md` and `spec.md` only inside `<untrusted-data>` blocks that the text
cannot close (ADR-0008). The block's `source` attribute is escaped too, because
it can name a file path from a patch (ADR-0017).

Repository content can talk an agent into running a command. The tool policy's hard rules
judge a shell command by its program, whatever its quoting, folder, Windows extension or case,
and deny shells and launchers that run a further command (`bash -c`, `cmd /c`, `powershell -c`),
inline code of script interpreters and git commands that change git's configuration
(ADR-34y8). The Copilot session gets no tool of a kind its run cannot use.

## QUAL-005: Secrets

Milestone 2 added the `ISecretProvider` port, the development provider
(`FACTORY_SECRET_<NAME>` environment variables) and the bearer handler that
reads tokens per request. ADR-0030 added the protected store
(`Factory:Secrets=Protected`): one file per token under `<DataDirectory>/secrets`,
encrypted with ASP.NET Core Data Protection. On Windows its key ring is encrypted
with DPAPI for the user. `Factory.Web secrets set <name>` fills it from standard
input. DPAPI-NG for the server's gMSA (REQ-018) and the vault stub are still to come.

Since ADR-0018 no outbound write carries the value of a guarded secret (the
connector tokens and the Copilot token), as written or Base64-encoded
(`SecretLeakCheck`, called by `OutboundWriter`).

## QUAL-006: One audited write path

Since milestone 5 `Factory.Core/Outbound/OutboundWriter` performs and audits
every Jira write (failures too), and an architecture test fails when any other
source file calls a port's write method. Since ADR-0018 cancelling a TeamCity
build is one of those writes (`build.cancel`).

## QUAL-007: Reproducible runs

Since milestone 3 every bundle records the commit of `factory/`
(`-dirty` when edited) and is stored as a checksummed zip that can be
replayed (ADR-0008).

## QUAL-008: Traceability

`tests/Factory.Tests/Documentation/DocumentationTests.cs` runs with every `dotnet test`.
Since ADR-0024 it also checks the arc42 set under `docs/architecture/arc42/`:
all twelve sections exist. Every ADR and requirement file has a heading with its own
number and a status, every ADR a date, and a superseding ADR exists. The ADR index, the §9
log, the requirements index, the functional traceability table and the API-notes list are
generated from those files into `docs/generated/` and not committed
(`node tools/docs/docs.mjs generate`; CI runs `check` and keeps the tables as an artifact).
No ADR or requirement ID may be used by two files. New ones get a random ID from `docs.mjs new`
(`ADR-k7q2`, `REQ-m4x9`), so parallel branches do not take the same one; the numbers end at
ADR-0085 and REQ-040, and `check` fails on a higher one. `node tools/docs/docs.mjs renumber`
gives a branch's numbered or clashing files fresh IDs (ADR-0061, ADR-0071, ADR-4gnq).

## QUAL-009: Readable for workshop participants

Participants extend the framework during the workshop.

## QUAL-010: Transport and sensitive data

Connector base URLs must be HTTPS (checked at startup since milestone 2). The
orchestrator's own HTTPS and file permissions follow in milestone 9.

Since REQ-019 the JSON API needs a signed-in user for every request and the
`X-Factory-Request` header for every write (ADR-0019). Milestone 10 adds the two
hostings: on a desktop the backend listens on loopback only and needs a per-start
token and a loopback `Host` header (ADR-0020); on a server it needs HTTPS and
Windows authentication restricted to an AD group (ADR-0021).

The data directory (bundles, workspaces, the database, trajectories, evidence bundles) holds ticket
text and source. On Linux and macOS the factory sets it to mode 0700 at every start, so only its
own account opens it; a directory of another account (a mounted volume) is used as it is; on Windows the installer's ACL (server) or `%LOCALAPPDATA%` (desktop) does that.

## QUAL-011: Coverage gate

Source: ADR-0024 (aligning the factory with the team's other
requirements-first repositories). Measured with coverlet's VSTest collector (ADR-0029) over the
five `Factory.*` src assemblies; EF Core migrations and generated code
(`[GeneratedCode]`, `[CompilerGenerated]`) are left out, and so is `tools/`.
CI runs the gate on every push and pull request. A change may raise the
thresholds, never lower them. They started at 88% line / 76% branch (ADR-0024) and were raised to 94% / 85% with the page tests of ADR-0025; they stayed there when those tests left with the Blazor pages (ADR-0028). Known gaps are listed
in arc42 §11.

## QUAL-012: Licensing and third-party notices

Source: ADR-0036 (open source under the MIT License). The fonts in
`ui/src/styles/fonts` keep the SIL OFL 1.1 (`OFL-Geist.txt`); the Lucide icons in
`Icon.svelte` keep the ISC License; svelte, @sveltejs/kit and devalue are compiled into the
built UI (found from the build's source maps) and keep the MIT License.
`npm run build` copies `LICENSE` and `THIRD-PARTY-NOTICES.md` into
`src/Factory.Web/wwwroot/ui` (`ui/scripts/copy-notices.mjs`). A new bundled asset or a
new package in the bundle gets its notice in the same change; a runtime dependency under
a copyleft license needs an ADR first. The desktop app's Rust crates are listed by license,
and a copyleft one by name (ADR-0038).

## QUAL-013: Mutation score of the factory's checks

Source: ADR-9x4h (REQ-bgg8). Coverage (QUAL-011) says which lines the tests run; the mutation score
says whether they would notice those lines being wrong. Stryker.NET mutates `Factory.Core/Guard`,
`Factory.Core/Verification` and `Factory.Core/Runs`, the code that decides whether an agent's patch
is rejected, verified and counted, and runs the unit tests against each mutant (the acceptance, web
and documentation tests are filtered out to keep a run under two hours). The first measurement on
2026-12-13 was 85.09% (742 mutants, 1 h 54 min); `thresholds.break` was set to 85%. The workflow runs weekly and by hand,
not on every pull request. A change may raise the threshold, never lower it.
