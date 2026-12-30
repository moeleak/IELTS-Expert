use std::fmt;

use crate::localization::{error_text, text};

/// An error of the core library. Its text is in the interface language, so the apps can show it as it is.
#[derive(Debug, Clone, PartialEq, Eq, uniffi::Error)]
#[uniffi(flat_error)]
pub enum PackError {
    NotAPack,
    UnsupportedVersion {
        major: u16,
        minor: u16,
    },
    /// The reason is one of the keys in `Shared/Strings/PackError.xcstrings`.
    Corrupted(String),
    ChecksumMismatch(String),
    EntryNotFound(String),
    InvalidPath(String),
    DuplicatePath(String),
    Io(String),
    /// The server ignored the Range request; carrying on would download the whole file.
    RangeNotSupported,
    RemoteChanged,
    Http(u16),
    /// The reason is one of the keys in `Shared/Strings/PackError.xcstrings`, or comes from the system.
    Network(String),
    AppUpdateRequired(String),
    InvalidInstaller,
    InstallerUnavailable,
    /// The computer can't play sound at all.
    Audio(String),
    /// Its record was deleted in the meantime.
    AttemptNotFound,
    /// The caller gave up. Nobody shows this.
    Cancelled,
}

impl fmt::Display for PackError {
    fn fmt(&self, formatter: &mut fmt::Formatter<'_>) -> fmt::Result {
        let message = match self {
            Self::NotAPack => error_text!("This is not a valid .ieltspack file."),
            Self::UnsupportedVersion { major, minor } => error_text!(
                "This question pack uses the newer format version %@. Update the app first.",
                format!("{major}.{minor}")
            ),
            Self::Corrupted(reason) => {
                error_text!("The question pack is damaged: %@", error_text!(reason))
            }
            Self::ChecksumMismatch(path) => {
                error_text!("The question pack failed its integrity check: %@", path)
            }
            Self::EntryNotFound(path) => error_text!("Missing from the question pack: %@", path),
            Self::InvalidPath(path) => {
                error_text!("The question pack contains an invalid path: %@", path)
            }
            Self::DuplicatePath(path) => {
                error_text!("The question pack contains a duplicate path: %@", path)
            }
            Self::Io(reason) => error_text!("Can’t read or write the file: %@", reason),
            Self::RangeNotSupported => {
                error_text!("The question pack server doesn’t support partial downloads.")
            }
            Self::RemoteChanged => {
                error_text!("The question pack on the server has changed. Check for updates again.")
            }
            Self::Http(status) => error_text!(
                "The question pack server returned an error (HTTP %@).",
                *status
            ),
            Self::Network(reason) => {
                error_text!("The network connection failed: %@", error_text!(reason))
            }
            Self::AppUpdateRequired(version) => error_text!(
                "This question pack needs version %@ of the app or later.",
                version
            ),
            Self::InvalidInstaller => {
                error_text!("The app update couldn’t be verified. Nothing was installed.")
            }
            Self::InstallerUnavailable => {
                error_text!("The app update couldn’t be downloaded. Try again later.")
            }
            Self::AttemptNotFound => text!("This attempt no longer exists."),
            Self::Audio(reason) => text!("Can’t play the audio: %@", reason),
            Self::Cancelled => error_text!("the request was cancelled"),
        };
        formatter.write_str(&message)
    }
}

impl std::error::Error for PackError {}

impl From<std::io::Error> for PackError {
    fn from(error: std::io::Error) -> Self {
        Self::Io(system_message(&error))
    }
}

/// What the system says about an error, without the number that Rust adds: "(os error 2)" tells users nothing.
pub(crate) fn system_message(error: &dyn fmt::Display) -> String {
    let mut text = error.to_string();
    if let Some((message, number)) = text.rsplit_once(" (os error ")
        && number
            .strip_suffix(')')
            .is_some_and(|number| number.parse::<i32>().is_ok())
    {
        text.truncate(message.len());
    }
    text
}

#[cfg(test)]
mod tests {
    use std::io;

    use super::*;

    #[test]
    fn errors_of_the_system_have_no_number() {
        let missing = std::fs::read("missing/file").unwrap_err();
        assert!(missing.to_string().ends_with(')'));
        let PackError::Io(message) = PackError::from(missing) else {
            panic!("another error");
        };
        assert!(!message.is_empty() && !message.contains("os error"));
        let other = io::Error::other("full (os error of a disk)");
        assert_eq!(system_message(&other), "full (os error of a disk)");
    }
}
