//! The Software Factory desktop app (REQ-017, ADR-0020, ADR-0038): it starts the backend when
//! none runs, shows the UI in a window, and keeps a tray icon with "Open", "Stop backend" and
//! "Quit". Closing the window, or quitting, leaves the backend running for the night.

pub mod backend;
pub mod http;
pub mod paths;
pub mod settings;

use backend::Layout;
use settings::DesktopSettings;
use std::path::PathBuf;
use std::time::Duration;
use tauri::menu::{Menu, MenuItem};
use tauri::tray::{TrayIcon, TrayIconBuilder};
use tauri::{AppHandle, Manager, RunEvent, Url, WebviewUrl, WebviewWindowBuilder};

const WINDOW: &str = "main";
const TRAY: &str = "factory";
const START_TIMEOUT: Duration = Duration::from_secs(60);

/// Where the window goes: a team server, or the local backend.
enum Target {
    Server(String),
    Local(Layout),
}

pub fn run() {
    tauri::Builder::default()
        // A second start of the app opens the first one's window instead (AC8 for the app).
        .plugin(tauri_plugin_single_instance::init(|app, _args, _cwd| open(app)))
        .setup(|app| {
            tray(app.handle())?;
            open(app.handle());
            Ok(())
        })
        .build(tauri::generate_context!())
        .expect("the desktop app could not start")
        .run(|_app, event| {
            // The last window closed: stay in the tray. "Quit" exits with a code and is let through.
            if let RunEvent::ExitRequested { code: None, api, .. } = event {
                api.prevent_exit();
            }
        });
}

fn tray(app: &AppHandle) -> tauri::Result<TrayIcon> {
    let open_item = MenuItem::with_id(app, "open", "Open", true, None::<&str>)?;
    let stop_item = MenuItem::with_id(app, "stop", "Stop backend", true, None::<&str>)?;
    let quit_item = MenuItem::with_id(app, "quit", "Quit (the backend keeps running)", true, None::<&str>)?;
    let menu = Menu::with_items(app, &[&open_item, &stop_item, &quit_item])?;
    let mut builder = TrayIconBuilder::with_id(TRAY)
        .menu(&menu)
        .tooltip("Software Factory")
        .on_menu_event(|app, event| match event.id().as_ref() {
            "open" => open(app),
            "stop" => stop(app),
            "quit" => app.exit(0),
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
        }
        std::thread::sleep(Duration::from_secs(5));
    });
    Ok(tray)
}

/// Shows the window, starting the backend first when none runs (AC2).
fn open(app: &AppHandle) {
    let window = match app.get_webview_window(WINDOW) {
        Some(window) => window,
        None => match WebviewWindowBuilder::new(app, WINDOW, WebviewUrl::App("index.html".into()))
            .title("Software Factory")
            .inner_size(1280.0, 860.0)
            .build()
        {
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

/// "Stop backend" (AC6); the window shows the start page again.
fn stop(app: &AppHandle) {
    let Ok(Target::Local(layout)) = target(app) else { return };
    if let Some(info) = backend::running(&layout.state) {
        backend::stop(&info);
    }
    if let Some(window) = app.get_webview_window(WINDOW) {
        let _ = window.close();
    }
}

fn target(app: &AppHandle) -> Result<Target, String> {
    let platform = paths::Platform::current();
    let env = |name: &str| std::env::var(name).ok();
    let state = paths::state_dir(platform, env).ok_or("no home folder")?;
    if let Some(url) = DesktopSettings::read(&state)?.server()? {
        return Ok(Target::Server(url.to_string()));
    }

    let data = paths::data_dir(platform, env).ok_or("no home folder")?;
    let resources = app.path().resource_dir().map_err(|e| e.to_string())?.join("backend");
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
