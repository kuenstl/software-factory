# ADR-0069: Closing the window asks in a small app window

- **Status:** Accepted
- **Date:** 2026-12-12
- **Requirements:** REQ-017 (AC9)

## Context

ADR-0065 asked "Hide" or "Quit" in a native message dialog (`tauri-plugin-dialog`). On Ubuntu
the GTK dialog looked out of place: the title stood twice (window title and bold heading), an
info icon sat beside a block of text, the three buttons were the same width with nothing to say
which one is safe, and nothing on them said what each costs. The native dialog cannot be styled,
and it cannot put a sentence under a button.

## Decision

This supersedes ADR-0065's "shows a native message dialog with 'Hide', 'Quit' and 'Cancel'
(`tauri-plugin-dialog`, from Rust only)" and its rejection of "a page of our own as the dialog".
What each choice does, the tray's "Quit", the wizard closing without asking and the app
destroying its own window stand as ADR-0065 has them.

- **The question is a page of the app's own**, `desktop/dist/close.html`, in a small window
  (`close`, 460×330, not resizable, no taskbar entry, centred, transient for the factory's
  window). It follows DESIGN.md: "Hide or quit?", then "Hide" and "Quit" as two option buttons
  with one line each on what they cost; "Hide" is the marked, focused default, "Cancel" a quiet
  button at the bottom. With a team server the lines say the server keeps running.
- **The page answers through one app command, `close_choice`** (`"hide"`, `"quit"`, anything
  else keeps the window), which refuses every window but `close`. As with the wizard (ADR-0054)
  the backend's UI, a remote page, cannot call it.
- **Escape, "Cancel" and closing the small window keep the factory's window open.** Only the
  "Quit" button stops the backend. While the backend stops, the page says "Stopping the
  backend…" with its buttons disabled.
- **A second close request brings the small window to the front** instead of opening another.
- **The app sets `window.factoryClose = { localBackend }`** in an initialization script, so the
  page knows whether there is a backend on this PC.
- **`tauri-plugin-dialog` is removed.**

## Alternatives

- **Keep the native dialog and shorten its text.** Rejected: the doubled title, the equal buttons
  and the missing consequence under each button stay.
- **An overlay inside the factory's window.** Rejected: that window shows the backend's UI, a
  remote page that must not reach app commands (ADR-0054), and the UI would need to know about
  the desktop app's closing.
- **A frameless window with its own title bar.** Rejected: dragging it needs a window
  capability, and the app defines none.

## Consequences

- The question looks like the rest of the app on Windows and Ubuntu, and says what each choice
  costs.
- One more page in `desktop/dist/` and one more command; the choice stays a pure function in
  `closing.rs` with Rust tests. The page itself is not reachable from xUnit or Vitest.
- Three fewer crates in the app (`tauri-plugin-dialog`, `rfd`, `tauri-plugin-fs`).
