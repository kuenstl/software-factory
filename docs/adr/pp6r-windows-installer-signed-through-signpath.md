# ADR-pp6r: Windows installer signed through SignPath

- **Status:** Accepted
- **Date:** 2026-12-14
- **Requirements:** REQ-017 (AC12)

## Context

REQ-017 left open which certificate signs the Windows installer. An unsigned `*-setup.exe`
downloaded from the internet shows "Unknown publisher" and a SmartScreen warning. A publicly
trusted code-signing certificate costs money every year, and its key must sit on hardware or in
a cloud HSM, which a GitHub-hosted runner does not have. The factory is open source under the
MIT License (ADR-0036) and CI builds its installers on GitHub Actions (ADR-0024).

## Decision

- The NSIS installer is signed by **SignPath**, with the certificate of the **SignPath
  Foundation**, which signs open-source projects free of charge. The key never leaves SignPath;
  CI holds only a SignPath API token, as a repository secret.
- CI signs through SignPath's GitHub Action (`SignPath/github-action-submit-signing-request`,
  pinned by commit). The Windows `desktop` job uploads the unsigned installer as a workflow
  artifact. The action sends SignPath that artifact's ID, and SignPath fetches it from this run
  itself, so it signs only what this repository's workflow built. CI downloads the signed
  installer, checks its Authenticode signature, and the smoke test, the uploaded installer and
  the release (ADR-w4gg) then use the signed file. The unsigned upload is named
  `unsigned-installer-Windows`, outside the release job's `desktop-*` pattern, so it is never
  released.
- Signing runs on a **release tag** (`vMAJOR.MINOR.PATCH`, ADR-w4gg) once the repository
  variable `SIGNPATH_ORGANIZATION_ID` is set, and on a **manual run of `main`** with the input
  `sign-installer` set, to try the setup without a release. Pushes to branches and pull
  requests never sign, so a release-signing policy that needs an approver in SignPath is asked
  once per release, not once per commit to main. Until SignPath is set up, a tag still releases,
  unsigned, as ADR-w4gg built it.
- Only the installer is signed, not the app and backend `.exe` files inside it. SmartScreen
  checks the file the user downloads and runs. Signing the inner files would need a second
  signing request between `tauri build --no-bundle` and bundling.
- The organization ID, project slug, signing policy slug and artifact configuration slug are
  repository variables, not committed, so the same workflow works with SignPath's test
  certificate (`test-signing`) before the foundation approves the project. The artifact
  configuration that SignPath needs is committed as `desktop/signpath/artifact-configuration.xml`
  and pasted into SignPath once.
- The code-signing policy that the SignPath Foundation asks open-source projects to publish is
  `docs/code-signing.md`.

## Alternatives

- **A certificate from a CA (OV or EV) with the key in a cloud HSM.** Costs a yearly fee and
  brings a vendor-specific signing tool; the publisher would be the project's own name.
- **Microsoft Artifact Signing (formerly Trusted Signing).** About 10 USD a month and identity
  validation; available only in some countries. A good choice if the project leaves the
  SignPath Foundation.
- **Tauri's `bundle.windows.signCommand`.** Signs every binary Tauri builds, the uninstaller
  too, but runs inside `tauri build`. SignPath's origin check needs a workflow artifact that it
  fetches itself, which the command cannot hand over in the middle of a build.
- **A self-signed certificate.** Free, but only machines that trust it see a publisher;
  downloads still warn.
- **Signing every build of main.** Every commit would wait for an approver.
- **Failing a release tag without SignPath settings.** Would stop releases until the
  foundation accepts the project.

## Consequences

- A release is: push the version tag and approve the request in SignPath if the policy asks;
  the release job publishes the signed installer once every job passed.
- The publisher Windows shows is "SignPath Foundation", not the project's maintainer.
- Until the foundation accepts the project, signing uses SignPath's test certificate, which
  Windows does not trust; the CI check then accepts any signature status but "NotSigned".
- SmartScreen still builds up reputation for the certificate; the first downloads may warn.
- The app's `.exe`, the backend sidecar and the uninstaller stay unsigned; a later ADR can add
  a second signing request for them.
- Fork pull requests and runs without the variables do not sign; they build as before.
