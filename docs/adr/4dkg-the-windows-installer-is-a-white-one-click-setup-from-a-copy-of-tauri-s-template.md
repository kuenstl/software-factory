# ADR-4dkg: The Windows installer is a white one-click setup from a copy of Tauri's template

- **Status:** Accepted
- **Date:** 2026-12-14
- **Requirements:** REQ-017

## Context

The NSIS installer had the factory's bitmaps (REQ-017 AC1), but otherwise looked like a setup of
the 2000s: grey dialog pages, MS Shell Dlg 8, and six steps for an installer with nothing to
choose (per user, a fixed folder, a fixed start menu folder): welcome, a reinstall question,
the folder, the start menu folder, the files (waiting for "Next"), finish. Tauri's
`installerHooks` reach only what is included before the pages and inside the install sections;
the page list and each page's "show" callback are in the template.

## Decision

`bundle.windows.nsis.template` names `desktop/src-tauri/nsis/installer.nsi`, a copy of the
template of tauri-bundler 2.11.0 (the bundler of `@tauri-apps/cli` 2.13.0) whose few changes are
marked `SOFTWARE FACTORY`:

- The pages are welcome (its button reads "Install"), the files (white, going on by itself) and
  finish ("Open Software Factory now", "Create desktop shortcut", no "Back"). The reinstall
  question, the folder page and the start menu page are gone: an install over an earlier version
  replaces its files, as an update does (ADR-42kt); the folder is `%LOCALAPPDATA%\Software
  Factory` or where it was before (`/D=` still works); the shortcut goes to the default folder.
- Each page calls a "show" function from `hooks.nsh`. `hooks.nsh` holds the look: white for the
  outer window (`MUI_CUSTOMFUNCTION_GUIINIT`) and every page with its labels, check boxes and
  fields (`SetCtlColors`), ink text, titles in Künstl green, the copyright in slate, Segoe UI 9,
  and the welcome and finish texts. The uninstaller's pages are white too.
- `hooks.nsh` also closes the app and then the backend before files are replaced or removed
  (Tauri's `CheckIfAppIsRunning`, which asks when someone runs the setup and does not in an
  update), and empties the backend's resource folder first, so no file of an earlier version
  stays. Settings and data live elsewhere.

Checked by compiling the rendered template with makensis 3.09 and running the setup and the
uninstaller under Wine 9 on Ubuntu (screenshots of each page); CI builds it on Windows with the
bundler's own NSIS and installs it silently (`smoke-windows.ps1`).

## Alternatives

- **Only `hooks.nsh`:** cannot remove pages or reach the files and finish pages' callbacks; the
  pages between welcome and finish stay grey.
- **WiX (MSI):** the same grey dialogs, and per-user MSIs are awkward.
- **A setup of our own (a webview or a separate program) around the app:** a second installer to
  build, sign and test, for the look alone.
- **Passive mode (`/P`) for every install:** only a progress window, but no welcome, no
  "Open now" and no desktop shortcut choice, and the window is still NSIS's.

## Consequences

Upgrading `@tauri-apps/cli` needs a look at the bundler's `installer.nsi`: copy the new one and
redo the marked changes (`test/installer-art.test.mjs` checks the pages and the hooks it calls).
There is no way back to a reinstall-or-uninstall question in the setup; uninstalling is in
Windows' "Installed apps". The text is English only, as is the app.
