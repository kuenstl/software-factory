# 8. Crosscutting concepts

## Connector configuration and secrets (QUAL-005, QUAL-010)

| Key | Meaning |
| --- | --- |
| `Factory:Jira:BaseUrl` | e.g. `https://jira.example.com` (HTTPS only, context path allowed) |
| `Factory:Jira:TokenSecret` | secret name, default `jira-token` |
| `Factory:Jira:SubTaskIssueType` | default `Sub-task`; the type of the sub-tasks the factory creates. The sync leaves out every sub-task type by Jira's `issuetype.subtask` flag (REQ-jby9) |
| `Factory:Jira:FeatureIssueType` | the issue type a new feature is created as on approval, default `Story` (REQ-037) |
| `Factory:Jira:FeatureIssueTypes` | the types a new feature's draft offers, the default first; replaces `FeatureIssueType` when set (REQ-jby9) |
| `Factory:Jira:AcceptanceCriteriaField` | custom field id holding acceptance criteria, e.g. `customfield_10200` (optional); read by the sync, written for a new feature |
| `Factory:Jira:EpicIssueType` / `EpicNameField` / `EpicLinkField` | default `Epic`; the Epic Name field a new epic needs; the Epic Link field a new feature gets from an epic in its context (REQ-jby9) |
| `Factory:Jira:Jql` | a JQL condition the ticket sync adds to `project = "KEY"`, e.g. `statusCategory != Done`; no `ORDER BY` (REQ-jby9) |
| `Factory:Jira:FeatureFields` / `SubTaskFields` | field id → JSON value for further fields of the issues the factory creates, e.g. `"components": "[{\"name\":\"Backend\"}]"`; checked at start (REQ-jby9, ADR-gcr8) |
| `Factory:Jira:Workflow:SpecApproved` / `RunStarted` / `PullRequestOpened` | the status a ticket moves to at that step, by the transition leading there; empty moves nothing (REQ-jby9) |
| `Factory:SourceControl` | `Bitbucket` (default) or `GitHub` (REQ-032, ADR-0034); only that system's section is read |
| `Factory:Repository:Owner` / `Name` | the repository: Bitbucket project key and slug, or GitHub owner and name (REQ-032 AC7: the old `Factory:BitbucketProjectKey` / `BitbucketRepositorySlug` stop the start) |
| `Factory:BuildServer` | `TeamCity` (default) or `GitHubActions` (REQ-033, ADR-0035); only that system's settings are read |
| `Factory:Bitbucket:BaseUrl` / `TokenSecret` | default secret `bitbucket-token`; pushes go to `{BaseUrl}/scm/{project}/{repo}.git` |
| `Factory:Bitbucket:CommitterName` / `CommitterEmail` | identity of the pushed commits (the same keys under `Factory:GitHub`) |
| `Factory:GitHub:BaseUrl` / `GitUrl` / `TokenSecret` | defaults `https://api.github.com`, `https://github.com`, `github-token`; Enterprise Server: `https://HOSTNAME/api/v3` and `https://HOSTNAME`; pushes go to `{GitUrl}/{owner}/{repo}.git` |
| `Factory:GitHub:ApiVersion` | `X-GitHub-Api-Version`, default `2026-03-10` |
| `Factory:TeamCity:BaseUrl` / `TokenSecret` | default secret `teamcity-token` |
| `Factory:Server:AllowedGroup` / `Port` / `CertificateThumbprint` / `KeyProtectionDescriptor` | server hosting only (REQ-018, ADR-0037): the AD group, the HTTPS port (443), the certificate in `LocalMachine\My`, the DPAPI-NG descriptor of the secret store's keys |

`Factory:Secrets` chooses the store. `Environment` (the default, for development)
reads `FACTORY_SECRET_<NAME>` variables (e.g. `FACTORY_SECRET_JIRA_TOKEN`).
`Protected` (ADR-0030) reads `<DataDirectory>/secrets/<name>.secret`, encrypted
with ASP.NET Core Data Protection (DPAPI for the user on Windows; on a server DPAPI-NG for
`Factory:Server:KeyProtectionDescriptor`, REQ-018), and is filled
with `dotnet run --project src/Factory.Web -- secrets set jira-token`, which takes
the value on standard input. An optional last argument records the token's last valid day
(`secrets set jira-token 2027-03-01`, or later `secrets expires jira-token 2027-03-01`) in a plain
`<name>.expires` file beside it; the health page and Needs you warn 14 days before (REQ-008, ADR-0078).
The health page replaces a listed token and its last valid day the same way
(`PUT /api/health/tokens/{name}`, `TokenReplacement`), recorded in the audit log as `token.replace`
without the value (REQ-008 AC5, ADR-sx4c).
Tokens are never put in `appsettings.json`. The orchestrator needs `git` on its `PATH`.

The health page's connectivity checks (REQ-008 AC1) are `ConnectionCheck`s, one registered where each
system is wired: one read-only call with the orchestrator's token, run on request by `ConnectionChecks`,
each with `Factory:ConnectionCheckTimeout`. They are not outbound writes and are not audited. Jira's check also
reads the project's create metadata and fails naming every issue type, required field and create
screen that does not fit the settings above (REQ-jby9 AC7, ADR-gcr8).

## Factory configuration and bundles (REQ-010, REQ-011, ADR-0008)

```
factory/ ──FactoryConfigLoader──> FactoryConfig ─┐            (read for every bundle)
                                                 ├─BundleStore.Create─> bundles/run-<id>/ + .zip + .zip.sha256
Ticket + approved spec + plan's files ───────────┘   (build in staging, validate, store)
                                     hidden scenarios ──> only to the validator
```

`Factory:ConfigDirectory` names the folder (default `../../factory` from the
content root). The health page shows its commit and validation result.

When a run ends, its evidence bundle (REQ-j3p3, ADR-gs3c) seals what went in and
what came out:

```
context bundle zip + run result + trajectory + run's audit entries
    ──EvidenceContents──> files ──SecretLeakCheck──> EvidenceStore.Create
        ──> evidence/run-<id>-evidence.zip (manifest.json: SHA-256 per file) + .zip.sha256
        ──> Run.EvidenceSha256 + audit `evidence.write`
```

`EvidenceStore.Check` compares the zip with the hash on the run and in its
`.sha256`, and every file with the manifest; it never changes the bundle.

The files of a run (context bundle, trajectory, evidence bundle) are kept for
`Factory:Retention:Days` after the run ended, for ever by default (REQ-h8t7,
ADR-v68r). `RunDataRetention` removes them at start and every hour, sets
`Run.DataRemovedAt` and audits `run.data.remove` with the evidence hash; the
run, its result and the audit log stay.

## Untrusted data (QUAL-004)

Ticket text, specs, PR comments and repository content enter prompts and
bundles only inside `<untrusted-data>` blocks. Agents get no network or push
tools (`ToolPolicy`). The Svelte UI shows them as text only: no `{@html}` (REQ-020
AC3); the review board's diff view and syntax highlighting build text pieces, never
HTML strings (REQ-026, ADR-0026).

## One audited write path (QUAL-006)

`Factory.Core/Outbound/OutboundWriter` performs and audits every outbound
write, failures included. The audit log is `EfAuditLog` (REQ-009).

## Testing (ADR-0005, ADR-0024, ADR-0027)

One xUnit project, `tests/Factory.Tests`: unit tests per folder, Reqnroll
features under `Acceptance/Features` tagged `@REQ-###`, `ArchitectureTests`,
`DocumentationTests` (QUAL-008), `WebApplicationFactory` tests in demo
mode; the acceptance steps read the API as the UI does (ADR-0028). `dotnet test SoftwareFactory.slnx -p:CollectCoverage=true` adds the
coverage gate (QUAL-011), measured with coverlet's VSTest collector (ADR-0029).

The Svelte UI has Vitest tests of its modules (`ui/src/lib/*.test.ts`) and
Playwright tests of the built UI in Chromium against the backend in demo mode
(`ui/e2e`, `npm run e2e`, ADR-0027). A Playwright test fails on any error in the
browser.
