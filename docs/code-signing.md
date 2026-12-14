# Code signing

The Windows installer of the desktop app (`Software Factory_<version>_x64-setup.exe`) is signed
through SignPath (REQ-017 AC12, ADR-pp6r).

## Code signing policy

Free code signing provided by [SignPath.io](https://about.signpath.io/), certificate by
[SignPath Foundation](https://signpath.org/).

- **What is signed:** only the NSIS installer that the `Build` workflow
  (`.github/workflows/build.yml`, job `desktop` on Windows) builds from this repository's
  `main` branch or a version tag. Nothing built elsewhere, and no third-party program, is signed with this
  certificate.
- **Committers and reviewers:** the members of this GitHub repository with write access.
  Changes reach `main` only through pull requests.
- **Approvers:** the repository owner approves each signing request in SignPath.
- **Privacy:** the app sends nothing to any server unless the user configures one; see
  `PRODUCT.md` and `SECURITY.md`.

<!-- UNVERIFIED: the SignPath Foundation's exact required wording; compare it with the
     foundation's conditions when applying. -->

## How a signed release is made

1. Push a version tag `vMAJOR.MINOR.PATCH` (ADR-w4gg, [desktop-and-server.md](desktop-and-server.md)).
   Once the repository variable `SIGNPATH_ORGANIZATION_ID` is set, the Windows `desktop` job
   builds the installer, uploads it as `unsigned-installer-Windows` and submits it to SignPath.
   With a policy that needs approval, approve the request in SignPath (the job waits up to an
   hour).
2. The job checks the signature, runs the install smoke test on the signed installer and
   uploads it as `desktop-Windows`; the release job publishes it with the Ubuntu packages.

To try the setup without a release: **Actions → Build → Run workflow**, branch `main`, tick
**Sign the Windows installer**. That run must have all the settings below, or it fails at
"Signing settings" and names what is missing.

Pushes, pull requests and runs without the tick build an unsigned installer as before. Until
SignPath is set up, a version tag releases an unsigned installer.

## One-time setup

1. **Apply to the SignPath Foundation** for free open-source signing, with this repository's
   URL. Until it is accepted, SignPath's test certificate can be used (step 4).
2. **In SignPath**, in the organization the foundation gives you:
   - create the project (its slug, for example `software-factory`);
   - add GitHub.com as a trusted build system and link it to the project;
   - create an artifact configuration from `desktop/signpath/artifact-configuration.xml`
     (paste it; set it as the default or note its slug);
   - check the signing policies: `test-signing` (SignPath's test certificate, no approval) and
     `release-signing` (the foundation's certificate, with an approver);
   - create a CI user and its API token, and make it a submitter of both policies.
3. **In GitHub**, Settings → Secrets and variables → Actions:

   | Kind | Name | Value |
   | --- | --- | --- |
   | Secret | `SIGNPATH_API_TOKEN` | the CI user's API token |
   | Variable | `SIGNPATH_ORGANIZATION_ID` | the SignPath organization ID |
   | Variable | `SIGNPATH_PROJECT_SLUG` | the project's slug |
   | Variable | `SIGNPATH_SIGNING_POLICY_SLUG` | `test-signing` first, `release-signing` once accepted |
   | Variable | `SIGNPATH_ARTIFACT_CONFIGURATION_SLUG` | optional: the artifact configuration, if it is not the default |

4. **Try it** with `test-signing`: run the workflow as above. Windows does not trust the test
   certificate, so the check only asks for a signature; with `release-signing` it asks for a
   signature Windows trusts (`Valid`).

Once `SIGNPATH_ORGANIZATION_ID` is set, a release tag without the other settings fails at
"Signing settings" and releases nothing.

## Limits

- Only the installer is signed. The app, the backend sidecar and the uninstaller inside it are
  not (ADR-pp6r).
- Windows shows "SignPath Foundation" as the publisher.
- SmartScreen builds reputation over time; the first downloads of a new certificate may still
  warn.
- The .deb and AppImage are not signed.
