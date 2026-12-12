# ADR-0070: Frameless desktop window with a title bar in the UI

- **Status:** Accepted
- **Date:** 2026-12-12
- **Requirements:** REQ-017 (AC10)

## Context

The factory's window had the system's title bar. On Ubuntu (GNOME) that bar shows only a close
button: minimize and maximize are a desktop setting most users never change. The bar also
repeated "Software Factory", which the sidebar's brand already shows a few pixels lower. Only the
app can remove the system's bar, and only the page can draw a replacement. The page is the
backend's UI, a remote page that gets no app commands (ADR-0054, ADR-0057).

## Decision

- **The factory's window has no system title bar** (`decorations(false)`). The first-run wizard
  and the close window (ADR-0069) keep theirs.
- **The UI draws the bar** (`ui/src/lib/components/TitleBar.svelte`), but only when the app gives
  it window controls, so a browser shows none. The bar is 36px high and continues the sidebar and
  the canvas up to the window's edge. It has no title: the brand names the app, and the page's
  `<title>` names the window in the taskbar. At the right edge are "Minimize", "Maximize" (or
  "Restore") and "Close". "Close" turns red on hover and asks "Hide" or "Quit" (AC9). Dragging the
  bar moves the window and a double click maximizes it (Tauri's `data-tauri-drag-region="deep"`).
  The app's start page (`desktop/dist/index.html`) shows the same three buttons until the UI
  loads, so a window whose backend did not start can still be moved and closed.
- **The app gives the window `window.factoryDesktop.window`** (`minimize`, `toggleMaximize`,
  `isMaximized`, `close`) in its initialization script (`desktop/src-tauri/src/frame.rs`). Each
  call goes to Tauri's window plugin without a label, so it acts on the calling window.
- **One capability, added at start (`Manager::add_capability`), grants the factory's window
  exactly six permissions:** `core:window:allow-start-dragging`,
  `allow-internal-toggle-maximize`, `allow-minimize`, `allow-toggle-maximize`,
  `allow-is-maximized` and `allow-close`. It applies to the app's own pages, to
  `http://127.0.0.1:*` (the local backend gets a free port, ADR-0030) and to the team server's
  origin. It grants no app command: the wizard's and the close window's commands stay out of the
  backend UI's reach.
- **Edges still resize the window**: Tauri's window library resizes an undecorated window from
  its borders on Linux and Windows.

## Alternatives

- **Keep the system bar and only change its title.** Rejected: GNOME still shows no minimize or
  maximize button.
- **A bar drawn by the app's initialization script, outside the UI.** Rejected: it would sit on
  top of a page that knows nothing about it, and its sticky headers would slide under it.
- **Window commands of the app's own, called through navigations the app catches (as "Switch to
  real mode", ADR-0057).** Rejected: dragging must start on the mouse press, which a navigation
  cannot do.

## Consequences

- The window looks the same on Windows and Ubuntu and always has the three buttons.
- The backend's UI can now move, minimize, maximize and close windows of the app. Tauri's window
  commands take an optional label, so it could also close the wizard or the close window. Neither
  holds data: the wizard keeps no token, and closing the close window means "Cancel".
- Sticky parts of the UI offset by `--titlebar`, which is 0 in a browser.
