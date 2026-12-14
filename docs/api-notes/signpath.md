# SignPath (REQ-017 AC11, ADR-pp6r)

Checked on 2026-12-14 against the source of the GitHub Action at tag `v3.2`
(`a2c5b60d9c75f073142b653c354b632eedce097b`, the same commit as `v3`; `action.yml` and the
bundled `index.js`), because docs.signpath.io and about.signpath.io were not reachable from the
build environment. The workflow passes `actionlint` 1.7.12. Nothing was tried against SignPath.

| Call | Source | Notes |
| --- | --- | --- |
| `SignPath/github-action-submit-signing-request` inputs `api-token`, `organization-id`, `project-slug`, `signing-policy-slug` (required), `artifact-configuration-slug` (optional), `github-artifact-id` (required) | `action.yml` | `github-artifact-id`: "Use `steps.<step-id>.outputs.artifact-id` from the preceding actions/upload-artifact action step." `connector-url` defaults to `https://pipelineconnector.connectors.signpath.io/GitHubActions/GitHubCom`. Runs on `node24`. |
| `github-token` (default `github.token`) | `action.yml`, `index.js` | Sent to SignPath with `gitHubWorkflowRunId` (`GITHUB_RUN_ID`) and `gitHubRepository`, so SignPath reads the run and fetches the artifact itself: the job needs `actions: read`. |
| `wait-for-completion` (default `true`), `wait-for-completion-timeout-in-seconds` (default 600) | `action.yml` | The workflow waits up to 3600 s, for a policy that needs an approver. |
| `output-artifact-directory`, `skip-decompress` (default `false`) | `index.js` (`downloadSignedArtifact`) | The signed artifact comes back as a ZIP file and is extracted into the directory, resolved against `GITHUB_WORKSPACE`; without the input nothing is downloaded. |
| `actions/upload-artifact@v4` output `artifact-id` | `action.yml` of `actions/upload-artifact` v4 | "A unique identifier for the artifact that was just uploaded." |
| `Get-AuthenticodeSignature` (`Status`, `SignerCertificate`) | PowerShell 7 `Microsoft.PowerShell.Security` | `Status` is `Valid` only for a chain Windows trusts; `NotSigned` for no signature. |

**UNVERIFIED** (to be checked when the SignPath project is set up, `docs/code-signing.md`):
- the artifact configuration's schema in `desktop/signpath/artifact-configuration.xml`
  (`<artifact-configuration xmlns="http://signpath.io/artifact-configuration/v1">`, `<zip-file>`,
  `<pe-file path="*-setup.exe">`, `<authenticode-sign />`); SignPath checks it when it is saved;
- that the signing policies are called `test-signing` and `release-signing`, and that the
  test certificate's signature reads as a status other than `Valid` and `NotSigned`;
- the SignPath Foundation's conditions and the wording it asks for in the code-signing policy.

## Sources

| System | Document (version) | Link |
| --- | --- | --- |
| SignPath | `action.yml`, `index.js` of `SignPath/github-action-submit-signing-request` v3.2 | https://github.com/SignPath/github-action-submit-signing-request |
| GitHub Actions | `action.yml` of `actions/upload-artifact` v4 | https://github.com/actions/upload-artifact |
