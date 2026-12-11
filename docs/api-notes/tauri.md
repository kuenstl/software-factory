# Tauri 2 (desktop app, REQ-017, ADR-0038)

Checked on 2026-12-09 against the sources of the crates as published on crates.io
(`tauri` 2.13.0, `tauri-build` 2.8.0, `tauri-utils` 2.11.0, `tauri-plugin-single-instance` 2.5.5;
`tauri-plugin-dialog` 2.9.0 on 2026-12-11)
and the CLI `@tauri-apps/cli` 2.13.0 (npm); v2.tauri.app was not reachable. Built on Ubuntu 24.04
and run from the .deb under Xvfb; Windows is built and tested in CI only.

| Call or setting | Where in the source | Tried |
| --- | --- | --- |
| `TrayIconBuilder::with_id`, `.menu`, `.tooltip`, `.icon`, `.on_menu_event`, `.build`; `AppHandle::tray_by_id`, `TrayIcon::set_tooltip` | `tauri/src/tray/mod.rs`, `app.rs` (feature `tray-icon`) | compiled; no tray host in the container |
| `MenuItem::with_id(manager, id, text, enabled, accelerator)`, `set_enabled`; `Menu::with_items` | `tauri/src/menu/normal.rs`, `menu/menu.rs` | compiled |
| `WebviewWindowBuilder::new(manager, label, WebviewUrl::App(..))`, `.title`, `.inner_size`, `.build`; `WebviewWindow::navigate(Url)`, `url()`, `eval`, `show`, `unminimize`, `set_focus`, `close` | `tauri/src/webview/webview_window.rs` | yes: the start page, then the UI with the token |
| `RunEvent::ExitRequested { code, api }`, `ExitRequestApi::prevent_exit`; `AppHandle::exit` | `tauri/src/app.rs` ("`None` when the exit is requested by user interaction") | yes: closing the window keeps the app |
| `PathResolver::resource_dir()` | `tauri/src/path/desktop.rs` | yes: `/usr/lib/Software Factory/backend` from the .deb |
| `tauri_plugin_single_instance::init(|app, args, cwd| ..)` | `tauri-plugin-single-instance/src/lib.rs` | compiled |
| `bundle.externalBin` (`<name>-<target triple>[.exe]`, installed next to the app without the triple), `bundle.resources` (map), `bundle.targets`, `bundle.windows.nsis.installMode: "currentUser"`, `bundle.linux.deb.depends` | `tauri-utils/src/config.rs` | yes on Linux: `/usr/bin/factory-backend` next to `/usr/bin/software-factory` |
| `std::os::unix::process::CommandExt::process_group(0)`; `std::os::windows::process::CommandExt::creation_flags` with `CREATE_NEW_PROCESS_GROUP` (0x200) and `CREATE_NO_WINDOW` (0x08000000) | Rust standard library; the flag values are Win32 constants | yes on Linux: the backend outlives the app; Windows compiled for `x86_64-pc-windows-gnu` |

| App commands from a page: `Builder::invoke_handler(generate_handler![..])`, `#[tauri::command] async fn` taking `AppHandle` and `WebviewWindow` (its `label()`); `app.withGlobalTauri` exposes `window.__TAURI__.core.invoke` (first-run wizard, ADR-0054) | `tauri/src/app.rs`, `tauri-macros`, `tauri-utils/src/config.rs` (`with_global_tauri`) | yes: the wizard on Ubuntu 24.04 under Xvfb, demo to real mode |
| Without an app ACL manifest, app commands are checked only for remote origins, and a remote origin needs an explicit `remote` capability: "remote content can never reach custom commands unless an explicit `remote` capability has been configured for them" (test `remote_origin_blocked_for_custom_commands_without_app_manifest`). Local is `tauri://localhost` or `http://tauri.localhost`; the backend's `http://127.0.0.1:<port>` is remote | `tauri/src/webview/mod.rs` (`is_local_url`, the IPC handler's ACL check) | from the source and its test; the app defines no capabilities, so the backend's UI cannot call the wizard's commands |
| `WebviewWindowBuilder::initialization_script(script)` (main frame only, runs before the page's scripts on every top-level navigation, remote pages included) and `.on_navigation(|url| -> bool)` (`false` cancels the navigation) for "Switch to real mode" (ADR-0057). `AppHandle::run_on_main_thread` runs at once when called on the main thread (`tauri-runtime-wry` `send_user_message`), so the wizard opens from another thread instead | `tauri/src/webview/webview_window.rs`, `tauri-runtime-wry/src/lib.rs` | compiled; **UNVERIFIED** in a running WebKitGTK or WebView2 window |
| Closing the window asks "Hide" or "Quit" (ADR-0063): `Builder::on_window_event(|window, event| ..)`, `WindowEvent::CloseRequested { api, .. }`, `CloseRequestApi::prevent_close`; `WebviewWindow::hide`, `destroy` ("does not emit any events", so a close the app makes itself asks nothing) | `tauri/src/app.rs`, `webview/webview_window.rs` | yes on Ubuntu 24.04 under Xvfb (a debug build, a stand-in backend): the close request asks; Hide, Cancel, Quit, the wizard's window |
| `tauri_plugin_dialog::init()`; `DialogExt::dialog()`, `.message(text)`, `.title`, `.parent(&window)`, `.buttons(MessageDialogButtons::YesNoCancelCustom(yes, no, cancel))`, `.show_with_result(|MessageDialogResult| ..)`: runs the dialog on the main thread and the callback on a new thread. On Linux the plugin maps rfd's Yes/No/Cancel to `Custom(<label>)`; a dismissed dialog answers Cancel, which a two-button `OkCancelCustom` would report as its second button, hence three buttons. Used from Rust only: plugin commands need a capability, and the app defines none, so no page can call them | `tauri-plugin-dialog/src/lib.rs`, `desktop.rs` (`show_message_dialog`), `models.rs` | yes on Ubuntu 24.04 under Xvfb: a GTK dialog with the three buttons; **UNVERIFIED** on Windows |

**UNVERIFIED:** that a backend started with these flags outlives the app on Windows (CI builds
it but does not run the GUI), and the NSIS per-user install itself.
