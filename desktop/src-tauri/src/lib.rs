//! The Software Factory desktop app (REQ-017, ADR-0020, ADR-0038): it starts the backend when
//! none runs, shows the UI in a window, and keeps a tray icon with "Open", "Set up…", "Stop backend"
//! and "Quit". Closing the window asks "Hide" (the app stays in the tray and the backend runs on for
//! the night) or "Quit" (the backend stops and the app exits, as the tray's "Quit" does; AC9,
//! ADR-0065) in a small window of the app's own (ADR-0069); the wizard's window closes without
//! asking. On the first start, from "Set up…" and
//! from the UI's "Switch to real mode", it shows the first-run wizard instead (REQ-017 AC5,
//! ADR-0054, ADR-0057). A release build updates itself from the GitHub releases when the user
//! agrees (AC13, ADR-42kt).

pub mod backend;
pub mod closing;
pub mod frame;
pub mod http;
pub mod links;
pub mod paths;
pub mod settings;
pub mod setup;
pub mod update;

use backend::Layout;
use serde_json::{json, Value};
use settings::DesktopSettings;
use std::path::PathBuf;
use std::sync::Mutex;
use std::time::{Duration, Instant};
use tauri::menu::{IsMenuItem, Menu, MenuItem};
use tauri::tray::{TrayIcon, TrayIconBuilder};
use tauri::webview::NewWindowResponse;
use tauri::{AppHandle, Manager, RunEvent, Url, WebviewUrl, WebviewWindowBuilder, WindowEvent, Wry};
use tauri_plugin_updater::UpdaterExt;

const WINDOW: &str = "main";
/// The wizard's window. Its page is the app's own, so only it can call the wizard's commands: Tauri
/// refuses app commands from remote pages such as the backend's UI (ADR-0054).
const SETUP_WINDOW: &str = "setup";
/// The window that asks "Hide" or "Quit" when the factory's window closes (AC9, ADR-0069). Its page
/// is the app's own too, and only it can call `close_choice`.
const CLOSE_WINDOW: &str = "close";
/// The window that offers a new version (AC13, ADR-42kt); its page is the app's own, and only it can
/// call `update_state`, `install_update` and `close_update`.
const UPDATE_WINDOW: &str = "update";
const TRAY: &str = "factory";
const START_TIMEOUT: Duration = Duration::from_secs(60);

/// What the app knows about updates (AC13): the newer version found, ready to install, and the
/// version whose window already opened by itself in this run.
#[derive(Default)]
struct Updates {
    found: Mutex<Option<tauri_plugin_updater::Update>>,
    offered: Mutex<Option<String>>,
}

/// The tray's update item, whose text says what it does now.
struct UpdateItem(MenuItem<Wry>);

/// Where the window goes: a team server, or the local backend.
enum Target {
    Server(String),
    Local(Layout),
}

pub fn run() {
    tauri::Builder::default()
        // A second start of the app opens the first one's window instead (AC8 for the app).
        .plugin(tauri_plugin_single_instance::init(|app, _args, _cwd| open(app)))
        .on_window_event(|window, event| {
            if let WindowEvent::CloseRequested { api, .. } = event {
                if closing::asks_on_close(window.label()) {
                    api.prevent_close();
                    ask_on_close(window.app_handle());
                }
            }
        })
        .invoke_handler(tauri::generate_handler![
            setup_state,
            save_settings,
            probe_repository,
            store_secret,
            finish_setup,
            close_choice,
            update_state,
            install_update,
            close_update
        ])
        .setup(|app| {
            // The UI's title bar (AC10): the factory's window may move and size itself, nothing more.
            let server = match target(app.handle()) {
                Ok(Target::Server(url)) => Some(url),
                _ => None,
            };
            app.add_capability(frame::capability(WINDOW, server.as_deref()))?;
            // Only a release build carries the updater's settings (AC13, ADR-42kt).
            let updates = update::configured(&app.config().plugins.0);
            if updates {
                app.handle().plugin(tauri_plugin_updater::Builder::new().build())?;
                app.manage(Updates::default());
            }
            tray(app.handle(), updates)?;
            open(app.handle());
            if updates {
                look_for_updates_now_and_then(app.handle());
            }
            Ok(())
        })
        .build(tauri::generate_context!())
        .expect("the desktop app could not start")
        .run(|_app, event| {
            // The last window went (the wizard closed, or the factory's was hidden or destroyed): stay
            // in the tray. "Quit" exits with a code and is let through.
            if let RunEvent::ExitRequested { code: None, api, .. } = event {
                api.prevent_exit();
            }
        });
}

fn tray(app: &AppHandle, updates: bool) -> tauri::Result<TrayIcon> {
    let open_item = MenuItem::with_id(app, "open", "Open", true, None::<&str>)?;
    let setup_item = MenuItem::with_id(app, "setup", "Set up…", true, None::<&str>)?;
    let stop_item = MenuItem::with_id(app, "stop", "Stop backend", true, None::<&str>)?;
    let update_item = MenuItem::with_id(app, "update", update::menu_text(None), true, None::<&str>)?;
    let quit_item = MenuItem::with_id(app, "quit", "Quit", true, None::<&str>)?;
    let mut items: Vec<&dyn IsMenuItem<Wry>> = vec![&open_item, &setup_item, &stop_item];
    if updates {
        items.push(&update_item);
        app.manage(UpdateItem(update_item.clone()));
    }
    items.push(&quit_item);
    let menu = Menu::with_items(app, &items)?;
    let mut builder = TrayIconBuilder::with_id(TRAY)
        .menu(&menu)
        .tooltip("Software Factory")
        .on_menu_event(|app, event| match event.id().as_ref() {
            "open" => open(app),
            "setup" => show_setup(app),
            "stop" => stop(app),
            "update" => show_update(app),
            "quit" => {
                // Not on the event loop: stopping the backend waits for its answer.
                let app = app.clone();
                std::thread::spawn(move || quit(&app));
            }
            _ => {}
        });
    if let Some(icon) = app.default_window_icon() {
        builder = builder.icon(icon.clone());
    }
    let tray = builder.build(app)?;

    // The tooltip says whether the backend runs (AC6); checked every few seconds.
    let handle = app.clone();
    std::thread::spawn(move || loop {
        let status = match target(&handle) {
            Ok(Target::Server(url)) => format!("Software Factory: team server {url}"),
            Ok(Target::Local(layout)) if backend::running(&layout.state).is_some() => "Software Factory: backend runs".into(),
            Ok(Target::Local(_)) => "Software Factory: backend stopped".into(),
            Err(e) => format!("Software Factory: {e}"),
        };
        if let Some(tray) = handle.tray_by_id(TRAY) {
            let _ = tray.set_tooltip(Some(status));
        }
        if let Ok(Target::Server(_)) = target(&handle) {
            let _ = stop_item.set_enabled(false);
            let _ = setup_item.set_enabled(false);
        }
        std::thread::sleep(Duration::from_secs(5));
    });
    Ok(tray)
}

/// Shows the window, starting the backend first when none runs (AC2); on the first start of a
/// local backend the first-run wizard instead (AC5).
fn open(app: &AppHandle) {
    if let Ok(Target::Local(layout)) = target(app) {
        let setup_done = DesktopSettings::read(&layout.state).map(|s| s.setup_done).unwrap_or(true);
        if setup::shows_on_open(setup_done, &layout.data) {
            show_setup(app);
            return;
        }
    }
    if let Some(setup) = app.get_webview_window(SETUP_WINDOW) {
        let _ = setup.close();
    }

    let window = match app.get_webview_window(WINDOW) {
        Some(window) => window,
        None => match factory_window(app).build() {
            Ok(window) => window,
            Err(e) => {
                eprintln!("The window could not open: {e}");
                return;
            }
        },
    };
    let _ = window.unminimize();
    let _ = window.show();
    let _ = window.set_focus();

    let handle = app.clone();
    std::thread::spawn(move || {
        let address = target(&handle).and_then(|t| match t {
            Target::Server(url) => Ok(url),
            Target::Local(layout) => backend::ensure_running(&layout, START_TIMEOUT).map(|info| info.ui_url()),
        });
        let Some(window) = handle.get_webview_window(WINDOW) else { return };
        match address.and_then(|a| Url::parse(&a).map_err(|e| e.to_string())) {
            Ok(url) => {
                if window.url().map(|current| same_page(&current, &url)).unwrap_or(false) {
                    return;
                }
                if let Err(e) = window.navigate(url) {
                    show_problem(&window, &e.to_string());
                }
            }
            Err(problem) => show_problem(&window, &problem),
        }
    });
}

/// The factory's window, without the system's title bar: the UI draws its own (AC10, ADR-0070)
/// over `window.factoryDesktop.window`. With a local backend it also gets
/// `window.factoryDesktop.openSetup()`, and a navigation to the setup address opens the wizard
/// instead (AC5.6, ADR-0057); a team server is set up on the server, so its window gets neither.
fn factory_window(app: &AppHandle) -> WebviewWindowBuilder<'_, tauri::Wry, AppHandle> {
    let builder = WebviewWindowBuilder::new(app, WINDOW, WebviewUrl::App("index.html".into()))
        .title("Software Factory")
        .inner_size(1280.0, 860.0)
        .min_inner_size(720.0, 480.0)
        .decorations(false);
    // A link to another site, such as the issue in Jira or GitHub, opens in the system's browser
    // (ADR-0080). A local backend's window replaces this navigation handler below with one that
    // does the same and also opens the wizard.
    let server = match target(app) {
        Ok(Target::Server(url)) => Url::parse(&url).ok(),
        _ => None,
    };
    let outside = server.clone();
    let builder = builder
        .on_new_window(move |url, _features| {
            if links::opens_outside(&url, outside.as_ref()) {
                links::open_in_browser(&url);
            }
            NewWindowResponse::Deny
        })
        .on_navigation(move |url| {
            if links::opens_outside(url, server.as_ref()) {
                links::open_in_browser(url);
                return false;
            }
            true
        });
    let Ok(Target::Local(_)) = target(app) else {
        return builder.initialization_script(frame::window_script(None));
    };
    let handle = app.clone();
    builder
        .initialization_script(frame::window_script(Some(setup::OPEN_SETUP)))
        .on_navigation(move |url| {
            if links::opens_outside(url, None) {
                links::open_in_browser(url);
                return false;
            }
            if !setup::asks_for_setup(url.scheme(), url.path()) {
                return true;
            }
            // Not inside the window's own navigation callback: the wizard closes this window.
            let handle = handle.clone();
            std::thread::spawn(move || show_setup(&handle));
            false
        })
}

/// The first-run wizard (AC5) in its own window; the factory's window closes meanwhile.
fn show_setup(app: &AppHandle) {
    let Ok(Target::Local(_)) = target(app) else { return };
    let window = match app.get_webview_window(SETUP_WINDOW) {
        Some(window) => window,
        None => match WebviewWindowBuilder::new(app, SETUP_WINDOW, WebviewUrl::App("setup.html".into()))
            .title("Set up Software Factory")
            .inner_size(860.0, 820.0)
            .build()
        {
            Ok(window) => window,
            Err(e) => {
                eprintln!("The setup window could not open: {e}");
                return;
            }
        },
    };
    let _ = window.unminimize();
    let _ = window.show();
    let _ = window.set_focus();
    if let Some(main) = app.get_webview_window(WINDOW) {
        // Not `close()`: that would ask "Hide" or "Quit".
        let _ = main.destroy();
    }
}

/// The local backend's layout, for the wizard's window only.
fn wizard_layout(app: &AppHandle, window: &tauri::WebviewWindow) -> Result<Layout, String> {
    if window.label() != SETUP_WINDOW {
        return Err("Only the setup window can change the setup.".into());
    }
    match target(app)? {
        Target::Local(layout) => Ok(layout),
        Target::Server(url) => Err(format!("This app shows the team server {url}; it is set up there.")),
    }
}

/// The wizard's state: git, and what real mode still needs (`setup check`).
#[tauri::command]
async fn setup_state(app: AppHandle, window: tauri::WebviewWindow) -> Result<Value, String> {
    let layout = wizard_layout(&app, &window)?;
    let report = setup::check(&layout)?;
    Ok(json!({ "git": setup::git_version(), "report": report }))
}

/// Saves the wizard's settings (`setup save`), stores the tokens typed beside the systems'
/// addresses (`tokens`: system, such as "Jira", to value; AC5.3) and answers the new check; with
/// `agents` false it does not look for the agents' command-line tools again (AC5.2). The settings
/// are saved first, as they decide which token a system needs and under what name.
#[tauri::command]
async fn save_settings(
    app: AppHandle,
    window: tauri::WebviewWindow,
    settings: Value,
    agents: Option<bool>,
    tokens: Option<std::collections::BTreeMap<String, String>>,
) -> Result<Value, String> {
    let layout = wizard_layout(&app, &window)?;
    setup::save(&layout, &settings)?;
    let typed: Vec<(String, String)> = tokens
        .unwrap_or_default()
        .into_iter()
        .filter(|(_, value)| !value.trim().is_empty())
        .collect();
    if !typed.is_empty() {
        let report = setup::check_without_agents(&layout)?;
        for (system, value) in typed {
            let name = setup::token_of(&report, &system).ok_or_else(|| format!("The systems saved here need no {system} token."))?;
            setup::store_secret(&layout, &report, &name, &value)?;
        }
    }
    if agents.unwrap_or(true) {
        setup::check(&layout)
    } else {
        setup::check_without_agents(&layout)
    }
}

/// Whether git finds a repository at the address (`setup reach`, REQ-017 AC5.2, ADR-nqp9).
#[tauri::command]
async fn probe_repository(app: AppHandle, window: tauri::WebviewWindow, url: String) -> Result<Value, String> {
    let layout = wizard_layout(&app, &window)?;
    setup::reach(&layout, &url)
}

/// Stores one token (`secrets set <name>`, value on standard input) and answers the new check. The
/// name is checked against `setup check --without-agents`, which runs no agent tool, so only the
/// check after the store waits for them (ADR-r3vr).
#[tauri::command]
async fn store_secret(app: AppHandle, window: tauri::WebviewWindow, name: String, value: String) -> Result<Value, String> {
    let layout = wizard_layout(&app, &window)?;
    let report = setup::check_without_agents(&layout)?;
    setup::store_secret(&layout, &report, &name, &value)?;
    setup::check(&layout)
}

/// Ends the wizard with `mode` (Demo or Production): stops a running backend first, so that nothing
/// changes when it does not stop; then saves the mode, remembers the wizard as done and opens the
/// factory, which starts the backend with the new settings.
#[tauri::command]
async fn finish_setup(app: AppHandle, window: tauri::WebviewWindow, mode: String) -> Result<(), String> {
    let layout = wizard_layout(&app, &window)?;
    if mode != "Demo" && mode != "Production" {
        return Err(format!("'{mode}' is not a mode."));
    }
    if !stop_backend(&layout).await {
        return Err(
            "The running backend did not stop, so nothing was changed. Choose \"Stop backend\" in the tray, then try again.".into(),
        );
    }
    setup::save(&layout, &json!({ "mode": mode }))?;
    let mut settings = DesktopSettings::read(&layout.state)?;
    settings.setup_done = true;
    settings.write(&layout.state)?;
    open(&app);
    Ok(())
}

/// "Stop backend" (AC6); the window shows the start page again.
fn stop(app: &AppHandle) {
    let Ok(Target::Local(layout)) = target(app) else { return };
    if let Some(info) = backend::running(&layout.state) {
        backend::stop(&info);
    }
    if let Some(window) = app.get_webview_window(WINDOW) {
        // Not `close()`: that would ask "Hide" or "Quit".
        let _ = window.destroy();
    }
}

/// Closing the factory's window asks "Hide" or "Quit" (AC9) in a small window over it
/// (`close.html`, ADR-0069); a second close request only brings that window to the front.
fn ask_on_close(app: &AppHandle) {
    if let Some(asking) = app.get_webview_window(CLOSE_WINDOW) {
        let _ = asking.unminimize();
        let _ = asking.show();
        let _ = asking.set_focus();
        return;
    }
    let local = !matches!(target(app), Ok(Target::Server(_)));
    let mut builder = WebviewWindowBuilder::new(app, CLOSE_WINDOW, WebviewUrl::App("close.html".into()))
        .title("Close Software Factory")
        .inner_size(460.0, 330.0)
        .resizable(false)
        .minimizable(false)
        .maximizable(false)
        .skip_taskbar(true)
        .center()
        .focused(true)
        .initialization_script(closing::script(local));
    if let Some(main) = app.get_webview_window(WINDOW) {
        builder = match builder.parent(&main) {
            Ok(owned) => owned,
            Err(e) => {
                eprintln!("The close window could not be put over the factory's window: {e}");
                return;
            }
        };
    }
    if let Err(e) = builder.build() {
        eprintln!("The close window could not open: {e}");
    }
}

/// The close window's answer (AC9): "hide", "quit", or anything else to keep the window.
#[tauri::command]
async fn close_choice(app: AppHandle, window: tauri::WebviewWindow, choice: String) -> Result<(), String> {
    if window.label() != CLOSE_WINDOW {
        return Err("Only the close window can answer.".into());
    }
    match closing::choice(&choice) {
        closing::Choice::Hide => {
            let _ = window.destroy();
            if let Some(main) = app.get_webview_window(WINDOW) {
                main.hide().map_err(|e| e.to_string())?;
            }
        }
        // The close window stays and says "Stopping the backend…" until the app exits.
        closing::Choice::Quit => {
            std::thread::spawn(move || quit(&app));
        }
        closing::Choice::Stay => {
            let _ = window.destroy();
        }
    }
    Ok(())
}

/// Looks for a newer version a little after the start and then every few hours (AC13). A version
/// found opens the update window once per run; after "Later" the tray keeps offering it.
fn look_for_updates_now_and_then(app: &AppHandle) {
    let app = app.clone();
    std::thread::spawn(move || {
        std::thread::sleep(update::FIRST_CHECK_AFTER);
        loop {
            if let update::Offer::Available { version, .. } = tauri::async_runtime::block_on(look_for_update(&app)) {
                let first = {
                    let updates = app.state::<Updates>();
                    let mut offered = updates.offered.lock().unwrap_or_else(|e| e.into_inner());
                    let first = update::opens_window(&version, offered.as_deref());
                    *offered = Some(version);
                    first
                };
                if first {
                    show_update(&app);
                }
            }
            std::thread::sleep(update::CHECK_EVERY);
        }
    });
}

/// Asks the release's `latest.json` for a newer, signed version; remembers one and names it in the
/// tray. A problem (offline, no release yet) is only reported to the caller.
async fn look_for_update(app: &AppHandle) -> update::Offer {
    let updater = match app.updater() {
        Ok(updater) => updater,
        Err(e) => return update::Offer::Problem(e.to_string()),
    };
    match updater.check().await {
        Ok(Some(found)) => {
            let offer = update::Offer::Available {
                version: found.version.clone(),
                notes: found.body.clone(),
            };
            if let Some(item) = app.try_state::<UpdateItem>() {
                let _ = item.0.set_text(update::menu_text(Some(&found.version)));
            }
            *app.state::<Updates>().found.lock().unwrap_or_else(|e| e.into_inner()) = Some(found);
            offer
        }
        Ok(None) => update::Offer::Latest,
        Err(e) => update::Offer::Problem(e.to_string()),
    }
}

/// The update window (`update.html`): what is new and "Update and restart", or, from the tray's
/// "Check for updates…", whether there is anything new.
fn show_update(app: &AppHandle) {
    if app.try_state::<Updates>().is_none() {
        return;
    }
    if let Some(window) = app.get_webview_window(UPDATE_WINDOW) {
        let _ = window.unminimize();
        let _ = window.show();
        let _ = window.set_focus();
        return;
    }
    let built = WebviewWindowBuilder::new(app, UPDATE_WINDOW, WebviewUrl::App("update.html".into()))
        .title("Update Software Factory")
        .inner_size(480.0, 400.0)
        .resizable(false)
        .minimizable(false)
        .maximizable(false)
        .center()
        .focused(true)
        // A link in the release notes opens in the system's browser (ADR-0080); the window itself
        // never leaves its page.
        .on_new_window(|url, _features| {
            if links::opens_outside(&url, None) {
                links::open_in_browser(&url);
            }
            NewWindowResponse::Deny
        })
        .on_navigation(|url| {
            if links::opens_outside(url, None) {
                links::open_in_browser(url);
                return false;
            }
            url.scheme() == "tauri" || url.host_str() == Some("tauri.localhost")
        })
        .build();
    if let Err(e) = built {
        eprintln!("The update window could not open: {e}");
    }
}

/// The update window's state: the version found, or a fresh look when none is known yet.
#[tauri::command]
async fn update_state(app: AppHandle, window: tauri::WebviewWindow) -> Result<Value, String> {
    if window.label() != UPDATE_WINDOW {
        return Err("Only the update window can ask.".into());
    }
    let updates = app.try_state::<Updates>().ok_or("This build does not update itself.")?;
    let known = updates.found.lock().unwrap_or_else(|e| e.into_inner()).clone();
    let offer = match known {
        Some(found) => update::Offer::Available {
            version: found.version,
            notes: found.body,
        },
        None => look_for_update(&app).await,
    };
    let local = matches!(target(&app), Ok(Target::Local(_)));
    Ok(update::state(&offer, &app.package_info().version.to_string(), local))
}

/// "Later" or "Close" in the update window; the tray keeps offering a version found.
#[tauri::command]
async fn close_update(window: tauri::WebviewWindow) -> Result<(), String> {
    if window.label() != UPDATE_WINDOW {
        return Err("Only the update window can close itself.".into());
    }
    window.destroy().map_err(|e| e.to_string())
}

/// "Update and restart" (AC13): stops a local backend first and waits for its process to end, so its
/// files can be replaced and the new version's backend starts; then downloads the update, checks its
/// signature, installs it and restarts the app. On Windows the installer takes over and starts the
/// app again itself. When the backend does not stop, nothing is downloaded; when the download or the
/// install fails, the backend starts again, and the window says so when it does not.
#[tauri::command]
async fn install_update(app: AppHandle, window: tauri::WebviewWindow) -> Result<(), String> {
    if window.label() != UPDATE_WINDOW {
        return Err("Only the update window can install.".into());
    }
    let updates = app.try_state::<Updates>().ok_or("This build does not update itself.")?;
    let found = updates.found.lock().unwrap_or_else(|e| e.into_inner()).clone();
    let found = found.ok_or("No new version is known; check again.")?;
    let local = match target(&app) {
        Ok(Target::Local(layout)) => Some(layout),
        _ => None,
    };
    if let Some(layout) = &local {
        if !stop_backend(layout).await {
            return Err("The backend did not stop, so nothing was installed. Choose \"Stop backend\" in the tray, then try again.".into());
        }
    }
    let progress = window.clone();
    let installing = window.clone();
    let mut downloaded: u64 = 0;
    let mut throttle = update::ProgressThrottle::default();
    let installed = found
        .download_and_install(
            move |chunk, total| {
                downloaded += chunk as u64;
                let percent = update::percent(downloaded, total);
                if throttle.tells(percent, Instant::now()) {
                    let _ = progress.eval(update::progress_script(percent, false));
                }
            },
            move || {
                let _ = installing.eval(update::progress_script(None, true));
            },
        )
        .await;
    if let Err(e) = installed {
        let problem = format!("The update could not be installed: {e}");
        if let Some(layout) = local {
            let started = tauri::async_runtime::spawn_blocking(move || backend::ensure_running(&layout, START_TIMEOUT))
                .await
                .map_err(|e| e.to_string())
                .and_then(|started| started);
            if let Err(start) = started {
                return Err(format!("{problem} The backend did not start again: {start}"));
            }
        }
        return Err(problem);
    }
    app.restart();
}

/// Stops a local backend and waits for its process to end (`backend::stop_and_wait`), off the async
/// runtime, which the wait would otherwise block.
async fn stop_backend(layout: &Layout) -> bool {
    let state = layout.state.clone();
    tauri::async_runtime::spawn_blocking(move || backend::stop_and_wait(&state, START_TIMEOUT))
        .await
        .unwrap_or(false)
}

/// "Quit" from the window or the tray (AC9): stops a local backend, then exits the app. With a team
/// server only the app exits.
fn quit(app: &AppHandle) {
    if let Ok(Target::Local(layout)) = target(app) {
        if let Some(info) = backend::running(&layout.state) {
            backend::stop(&info);
        }
    }
    app.exit(0);
}

fn target(app: &AppHandle) -> Result<Target, String> {
    let platform = paths::Platform::current();
    let env = |name: &str| std::env::var(name).ok();
    let state = paths::state_dir(platform, env).ok_or("no home folder")?;
    if let Some(url) = DesktopSettings::read(&state)?.server()? {
        return Ok(Target::Server(url.to_string()));
    }

    let data = paths::data_dir(platform, env).ok_or("no home folder")?;
    let resources = app.path().resource_dir().map_err(|e| e.to_string())?;
    let resources = PathBuf::from(paths::without_verbatim_prefix(&resources.to_string_lossy())).join("backend");
    Ok(Target::Local(Layout {
        executable: sidecar()?,
        resources,
        state,
        data,
    }))
}

/// Tauri puts the `externalBin` next to the app's executable, without the target triple.
fn sidecar() -> Result<PathBuf, String> {
    let app = std::env::current_exe().map_err(|e| e.to_string())?;
    let name = format!("factory-backend{}", std::env::consts::EXE_SUFFIX);
    Ok(app.parent().ok_or("no app folder")?.join(name))
}

/// The same page apart from the token fragment: the UI drops it once read (ADR-0030).
fn same_page(current: &Url, wanted: &Url) -> bool {
    current.origin() == wanted.origin() && current.scheme().starts_with("http")
}

fn show_problem(window: &tauri::WebviewWindow, problem: &str) {
    let text = serde_json::to_string(problem).unwrap_or_else(|_| "\"\"".into());
    let _ = window.eval(format!("window.showProblem && window.showProblem({text})"));
}
