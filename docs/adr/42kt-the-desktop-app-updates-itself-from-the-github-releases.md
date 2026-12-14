# ADR-42kt: The desktop app updates itself from the GitHub releases

- **Status:** Accepted
- **Date:** 2026-12-14
- **Requirements:** REQ-017

## Context

Releases are published on the repository's GitHub Releases page (ADR-w4gg, ADR-jk8h). An
installed app knew nothing of them: everyone had to notice a new version, download it and run
the installer by hand. REQ-017 listed automatic updates as out of scope. Tauri's
`tauri-plugin-updater` installs the bundle types the factory ships (the NSIS setup, the AppImage
and the .deb) and accepts only files signed with the key whose public half is built into the app.

Installing an update replaces the backend's files. The backend runs detached from the app
(ADR-0038) and may be in the middle of a night's run.

## Decision

- **Release builds only.** `desktop/scripts/release-version.mjs` writes the updater's settings
  into `release.conf.json` for a release: `bundle.createUpdaterArtifacts` (so the Tauri CLI signs
  each installer into `<installer>.sig` with the secret `TAURI_SIGNING_PRIVATE_KEY`), and
  `plugins.updater` with the public key from the repository variable `TAURI_UPDATER_PUBKEY`, the
  endpoint `https://github.com/<repository>/releases/latest/download/latest.json`, and the Windows
  install mode `passive`. A release without the key fails, as its apps could never update. Other
  builds have no updater settings; the app then registers no updater and offers nothing.
- **The manifest.** The `release` job names the files as GitHub serves them, writes `latest.json`
  (`desktop/scripts/update-manifest.mjs`: version, the release's notes, and per updater target
  `windows-x86_64-nsis`, `linux-x86_64-appimage`, `linux-x86_64-deb` the download address and
  the signature) and uploads it to the release. An installer without its signature fails the job
  before anything is published.
- **Asking.** The app asks 20 seconds after it starts and every six hours. A newer version opens
  a small window of the app's own (`dist/update.html`) once per version and run, with the release
  notes; the tray's item then reads "Update to x.y.z…". Without one, the item reads "Check for
  updates…" and asks at once. Problems (offline, no release yet) are shown only when asked from
  the tray.
- **Installing only when the user agrees.** "Update and restart" stops a local backend and waits
  for it, then downloads, checks the signature and installs; on Windows the passive NSIS setup
  (`/P /UPDATE /R`) shows its progress and starts the app again, elsewhere the app restarts
  itself. A backend that does not stop means nothing is installed; a failed download or install
  starts the backend again. "Later" closes the window. With a team server (AC7) only the app is
  updated.
- **The notes as Markdown, never as HTML.** GitHub writes the notes in Markdown with pull request
  titles that others wrote. `dist/release-notes.js` reads headings, lists, paragraphs, bold,
  code and https links into a tree and builds elements with `textContent`; a pull request or
  compare address reads as `#177` or `v0.2.1...v0.3.0`, and a link opens in the system's browser.
- The update window's page is the app's own, and its commands answer only that window; the
  backend's UI cannot start an update (as ADR-0057 keeps the wizard from it).

## Alternatives

- **Installing updates by themselves, at night:** stops the backend while it may be running the
  night's work, and a user should know when the code on their PC changes.
- **A banner in the factory's UI:** the UI is the backend's page and may not call app commands
  (ADR-0054, ADR-0057); the app's own window keeps that line.
- **The updater's JavaScript API (`@tauri-apps/plugin-updater`) from the page:** a bundler for the
  app's pages and the plugin's permissions; the Rust API needs neither.
- **Updater settings in `tauri.conf.json`:** every local and pull request build would then need the
  private key to sign, and would ask for updates from a version (`0.1.0`) that is no release.
- **A different update server:** GitHub's "latest release" address is already public (the
  repository is public, ADR-w4gg) and needs no server of our own.

## Consequences

Before the first release with updates, someone with admin rights on the repository creates the
key pair once (`npx tauri signer generate`), stores the private key as the secret
`TAURI_SIGNING_PRIVATE_KEY` (and its password, if any, as `TAURI_SIGNING_PRIVATE_KEY_PASSWORD`)
and the public key as the variable `TAURI_UPDATER_PUBKEY` (docs/desktop-and-server.md). A lost
private key means installed apps can no longer be updated; they must be reinstalled once by
hand. Apps installed from releases before this one do not update themselves. The .deb update
asks for the password through `pkexec`, as installing a .deb does. The Windows installers are
still not code-signed (REQ-017 open question); the updater's signature is separate from that.
