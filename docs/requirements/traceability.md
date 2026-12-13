# Traceability

Requirement → Gherkin feature → tests → implementation. For a functional requirement the
`Gherkin`, `Tests` and `Implementation` fields of its own file are the trace (ADR-0061,
ADR-0071). The quality table below is written by hand; its Status column must match
`quality-requirements.md` (DocumentationTests).

## Functional requirements

`node tools/docs/docs.mjs generate` writes this table to `docs/generated/traceability.md` (ADR-0071). It is not
committed: each requirement file's `Gherkin`, `Tests` and `Implementation` fields are the source.

## Quality requirements

| Requirement | Status | Verified by |
| --- | --- | --- |
| [QUAL-001](quality-requirements.md#qual-001-executors-never-hold-tokens) | Accepted | `Architecture/ArchitectureTests` (project and assembly references), `Executors/ToolPolicyTests` (no remote git, no `.git` writes), `Executors/ChildEnvironmentTests`, `Executors/AgentScriptTests` (git configuration, the token only for the CLI), `Executors/GitIsolationTests`, `CopilotSdkExecutor.feature`; the account boundary is RISK-001 |
| [QUAL-002](quality-requirements.md#qual-002-hidden-scenarios-stay-in-the-orchestrator) | Accepted | `ContextBundle.feature`, `Bundles/BundleStoreTests`, `Bundles/BundleValidatorTests`; storage of hidden scenarios with the refinement in milestone 5 |
| [QUAL-003](quality-requirements.md#qual-003-runs-without-customer-systems) | Implemented | `DemoMode.feature`, `Web/DemoModeTests` |
| [QUAL-004](quality-requirements.md#qual-004-untrusted-input) | Accepted | `FactoryConfiguration.feature`, `Configuration/PromptTemplateTests` (including the escaped `source`), `Bundles/BundleStoreTests` (task.md), `Executors/ToolPolicyTests`, `CopilotSdkExecutor.feature` |
| [QUAL-005](quality-requirements.md#qual-005-secrets) | Accepted | `Web/ConnectorWiringTests`, `Web/EnvironmentSecretProviderTests`, `Connectors/GitCliPusherTests` (token masking), `Executors/ChildEnvironmentTests`, `Executors/SecretLeakCheckTests`, `Refinements/OutboundWriterTests` (guarded secrets), `CopilotSdkExecutor.feature` (no secrets in the test command), `Web/ProtectedSecretStoreTests`, `Web/SecretsCommandTests` (Data Protection store, ADR-0030); `Web/ServerHostingTests` (DPAPI-NG descriptor for the server, REQ-018, ADR-0037) |
| [QUAL-006](quality-requirements.md#qual-006-one-audited-write-path) | Accepted | `Architecture/ArchitectureTests` (no write outside OutboundWriter), `Refinements/OutboundWriterTests`, `RefinementChat.feature`; pushes, PRs and Bitbucket comments join in milestones 6 and 7 |
| [QUAL-007](quality-requirements.md#qual-007-reproducible-runs) | Accepted | `Connectors/Contracts/InMemoryContractTests` (deterministic commits), `Web/GitConfigVersionSourceTests`, `ContextBundle.feature` (replay) |
| [QUAL-008](quality-requirements.md#qual-008-traceability) | Implemented | `Documentation/DocumentationTests` (requirements, Gherkin tags, ADR index, arc42 §9 log and sections, unique IDs, no new numbers), `tools/docs/docs.mjs` (generated indexes, `check` in CI) and its tests `tools/docs/docs.test.mjs` |
| [QUAL-009](quality-requirements.md#qual-009-readable-for-workshop-participants) | Accepted | Review |
| [QUAL-010](quality-requirements.md#qual-010-transport-and-sensitive-data) | Accepted | `Web/ConnectorWiringTests` (connector URLs HTTPS only), `Web/WebApiTests` and `WebApi.feature` (API needs a sign-in and a header on writes); host HTTPS in milestone 9, desktop token and server sign-in in milestone 10 |
| [QUAL-011](quality-requirements.md#qual-011-coverage-gate) | Implemented | `Factory.Tests.csproj` `CoverageGate` over the coverlet collector's report (94% line, 85% branch; ADR-0029), `tests/Factory.Tests/coverage.runsettings`, `.github/workflows/build.yml` |
| [QUAL-012](quality-requirements.md#qual-012-licensing-and-third-party-notices) | Implemented | `Documentation/LicenseNoticesTests` (MIT `LICENSE`, a notice and license text for every bundled asset and bundled package, the build copies the notices), `ui/scripts/copy-notices.mjs` |
| [QUAL-013](quality-requirements.md#qual-013-mutation-score-of-the-factorys-checks) | Implemented | `tests/Factory.Tests/stryker-config.json` (Guard, Verification, Runs of `Factory.Core`; break 85%), `.github/workflows/mutation.yml` (weekly), FsCheck properties in `Verification/MutationReportTests`, `Runs/UnifiedDiffPropertyTests`, `Domain/RunResultPropertyTests`, `Verification/GitVerifierPropertyTests` |
