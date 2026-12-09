//! `desktop.json` in the state folder: the app's own settings (REQ-017 AC7).

use serde::{Deserialize, Serialize};
use std::fs;
use std::path::Path;

pub const FILE_NAME: &str = "desktop.json";

/// With `serverUrl` set the app shows that team server (REQ-018) instead of a local backend.
#[derive(Clone, Debug, Default, Deserialize, Serialize, PartialEq, Eq)]
#[serde(rename_all = "camelCase")]
pub struct DesktopSettings {
    #[serde(default, skip_serializing_if = "Option::is_none")]
    pub server_url: Option<String>,
}

impl DesktopSettings {
    pub fn read(state: &Path) -> Result<Self, String> {
        match fs::read_to_string(state.join(FILE_NAME)) {
            Ok(text) => {
                let settings: Self = serde_json::from_str(&text).map_err(|e| format!("{FILE_NAME}: {e}"))?;
                settings.server()?;
                Ok(settings)
            }
            Err(e) if e.kind() == std::io::ErrorKind::NotFound => Ok(Self::default()),
            Err(e) => Err(format!("{FILE_NAME}: {e}")),
        }
    }

    /// The team server's address; a server serves HTTPS only (REQ-018 AC2).
    pub fn server(&self) -> Result<Option<&str>, String> {
        match self.server_url.as_deref().map(str::trim).filter(|u| !u.is_empty()) {
            None => Ok(None),
            Some(url) if url.starts_with("https://") => Ok(Some(url)),
            Some(url) => Err(format!("{FILE_NAME}: serverUrl must start with https:// (\"{url}\")")),
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn read_when_there_is_no_file_should_use_the_local_backend() {
        let state = tempfile::tempdir().unwrap();
        assert_eq!(DesktopSettings::read(state.path()).unwrap().server().unwrap(), None);
    }

    #[test]
    fn read_when_a_server_is_named_should_return_it() {
        let state = tempfile::tempdir().unwrap();
        fs::write(state.path().join(FILE_NAME), r#"{ "serverUrl": "https://factory.corp.example" }"#).unwrap();

        let settings = DesktopSettings::read(state.path()).unwrap();

        assert_eq!(settings.server().unwrap(), Some("https://factory.corp.example"));
    }

    #[test]
    fn read_when_the_server_is_not_https_should_refuse() {
        let state = tempfile::tempdir().unwrap();
        fs::write(state.path().join(FILE_NAME), r#"{ "serverUrl": "http://factory.corp.example" }"#).unwrap();

        assert!(DesktopSettings::read(state.path()).unwrap_err().contains("https://"));
    }
}
