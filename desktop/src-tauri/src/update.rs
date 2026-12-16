//! The app updates itself from the repository's GitHub releases (REQ-017 AC13, ADR-42kt). A
//! release build carries the updater's settings (`plugins.updater` from `release.conf.json`); the
//! app then asks the release's `latest.json` a little after it starts and every few hours. A newer,
//! signed version is offered in a small window of the app's own (`dist/update.html`) and in the
//! tray; nothing is installed until the user chooses "Update and restart", because installing stops
//! a local backend and with it a run that may be going on. Only the rules live here; `lib.rs` asks,
//! shows the window and installs.

use serde_json::{json, Value};
use std::time::{Duration, Instant};

/// The first look, a little after the start, so that the window and the backend come first.
pub const FIRST_CHECK_AFTER: Duration = Duration::from_secs(20);

/// How often a running app looks again: it may stay in the tray for weeks.
pub const CHECK_EVERY: Duration = Duration::from_secs(6 * 60 * 60);

/// Whether this build can update itself: only a release build has the updater's settings (its
/// public key and where to ask). Other builds, local and CI ones, neither ask nor offer.
pub fn configured(plugins: &std::collections::HashMap<String, Value>) -> bool {
    plugins.get("updater").is_some_and(|updater| {
        updater
            .get("pubkey")
            .and_then(Value::as_str)
            .is_some_and(|key| !key.trim().is_empty())
    })
}

/// The tray item: what it does now.
pub fn menu_text(available: Option<&str>) -> String {
    match available {
        Some(version) => format!("Update to {version}…"),
        None => "Check for updates…".into(),
    }
}

/// What the update window is told, as `update_state` answers it.
#[derive(Debug, PartialEq, Eq)]
pub enum Offer {
    /// A newer version: its number and release notes.
    Available { version: String, notes: Option<String> },
    /// This is the newest version.
    Latest,
    /// The releases could not be asked, with the reason.
    Problem(String),
}

/// The answer for the page: `{ state, current, version?, notes?, problem?, localBackend }`.
pub fn state(offer: &Offer, current: &str, local_backend: bool) -> Value {
    match offer {
        Offer::Available { version, notes } => json!({
            "state": "available", "current": current, "version": version,
            "notes": notes.as_deref().map(str::trim).filter(|n| !n.is_empty()),
            "localBackend": local_backend
        }),
        Offer::Latest => json!({ "state": "latest", "current": current, "localBackend": local_backend }),
        Offer::Problem(problem) => {
            json!({ "state": "problem", "current": current, "problem": problem, "localBackend": local_backend })
        }
    }
}

/// Whether a version found by the periodic look opens the window: once per version and run, so a
/// "Later" is not undone every few hours; the tray keeps offering it.
pub fn opens_window(found: &str, already_offered: Option<&str>) -> bool {
    already_offered != Some(found)
}

/// How far the download is, in whole percent, when the size is known.
pub fn percent(downloaded: u64, total: Option<u64>) -> Option<u8> {
    match total {
        Some(total) if total > 0 => Some((downloaded.min(total) * 100 / total) as u8),
        _ => None,
    }
}

/// How often the window hears of a download whose size is unknown.
pub const PROGRESS_EVERY: Duration = Duration::from_millis(100);

/// Which of the download's many chunks the window hears of: one that brings a new whole percent,
/// or, when the size is unknown, one at most every `PROGRESS_EVERY`. Each one it hears of runs a
/// script in the window.
#[derive(Debug, Default)]
pub struct ProgressThrottle {
    percent: Option<u8>,
    told: Option<Instant>,
}

impl ProgressThrottle {
    /// Whether the window is told of `progress` now.
    pub fn tells(&mut self, progress: Option<u8>, now: Instant) -> bool {
        match progress {
            Some(_) if self.percent == progress => false,
            Some(_) => {
                self.percent = progress;
                true
            }
            None if self.told.is_some_and(|told| now.saturating_duration_since(told) < PROGRESS_EVERY) => false,
            None => {
                self.told = Some(now);
                true
            }
        }
    }
}

/// The script that tells the update window how the download goes: a percentage, `null` when the
/// size is unknown, or `"installing"` once it is downloaded.
pub fn progress_script(progress: Option<u8>, installing: bool) -> String {
    let value = if installing {
        "\"installing\"".to_string()
    } else {
        progress.map_or("null".into(), |p| p.to_string())
    };
    format!("window.updateProgress && window.updateProgress({value})")
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::collections::HashMap;

    fn plugins(updater: Option<Value>) -> HashMap<String, Value> {
        updater.into_iter().map(|u| ("updater".to_string(), u)).collect()
    }

    #[test]
    fn configured_when_a_release_build_has_a_public_key_should_be_true() {
        assert!(configured(&plugins(Some(json!({ "pubkey": "RWQ…", "endpoints": ["https://x"] })))));
    }

    #[test]
    fn configured_without_the_updater_or_its_key_should_be_false() {
        assert!(!configured(&plugins(None)));
        assert!(!configured(&plugins(Some(json!({ "endpoints": ["https://x"] })))));
        assert!(!configured(&plugins(Some(json!({ "pubkey": "  " })))));
    }

    #[test]
    fn menu_text_should_name_the_new_version_or_offer_a_check() {
        assert_eq!(menu_text(Some("0.3.0")), "Update to 0.3.0…");
        assert_eq!(menu_text(None), "Check for updates…");
    }

    #[test]
    fn state_when_available_should_give_the_version_and_trimmed_notes() {
        let offer = Offer::Available {
            version: "0.3.0".into(),
            notes: Some("  Faster runs\n".into()),
        };
        assert_eq!(
            state(&offer, "0.2.1", true),
            json!({ "state": "available", "current": "0.2.1", "version": "0.3.0", "notes": "Faster runs", "localBackend": true })
        );
    }

    #[test]
    fn state_when_notes_are_empty_should_give_none() {
        let offer = Offer::Available {
            version: "0.3.0".into(),
            notes: Some(" ".into()),
        };
        assert_eq!(state(&offer, "0.2.1", false)["notes"], Value::Null);
    }

    #[test]
    fn state_when_latest_or_a_problem_should_say_so() {
        assert_eq!(state(&Offer::Latest, "0.2.1", true)["state"], "latest");
        let problem = state(&Offer::Problem("offline".into()), "0.2.1", false);
        assert_eq!(problem["state"], "problem");
        assert_eq!(problem["problem"], "offline");
        assert_eq!(problem["localBackend"], false);
    }

    #[test]
    fn opens_window_should_be_once_per_version() {
        assert!(opens_window("0.3.0", None));
        assert!(!opens_window("0.3.0", Some("0.3.0")));
        assert!(opens_window("0.3.1", Some("0.3.0")));
    }

    #[test]
    fn percent_should_be_whole_and_capped_and_none_without_a_size() {
        assert_eq!(percent(0, Some(200)), Some(0));
        assert_eq!(percent(99, Some(200)), Some(49));
        assert_eq!(percent(300, Some(200)), Some(100));
        assert_eq!(percent(10, None), None);
        assert_eq!(percent(10, Some(0)), None);
    }

    #[test]
    fn progress_script_should_pass_the_percentage_null_or_installing() {
        assert_eq!(
            progress_script(Some(42), false),
            "window.updateProgress && window.updateProgress(42)"
        );
        assert_eq!(progress_script(None, false), "window.updateProgress && window.updateProgress(null)");
        assert_eq!(
            progress_script(Some(100), true),
            "window.updateProgress && window.updateProgress(\"installing\")"
        );
    }

    #[test]
    fn progress_throttle_should_tell_each_new_percent_once() {
        let mut throttle = ProgressThrottle::default();
        let now = Instant::now();

        let told: Vec<bool> = [Some(0), Some(0), Some(1), Some(1), Some(1), Some(2)]
            .into_iter()
            .map(|p| throttle.tells(p, now))
            .collect();

        assert_eq!(told, [true, false, true, false, false, true]);
    }

    #[test]
    fn progress_throttle_without_a_size_should_tell_at_most_every_100_ms() {
        let mut throttle = ProgressThrottle::default();
        let start = Instant::now();

        assert!(throttle.tells(None, start));
        assert!(!throttle.tells(None, start + Duration::from_millis(50)));
        assert!(throttle.tells(None, start + Duration::from_millis(100)));
        assert!(!throttle.tells(None, start + Duration::from_millis(199)));
    }
}
