/// An error of the core library. Its text is in the interface language, so the apps can show it as it is.
#[derive(Debug, Clone, PartialEq, Eq, thiserror::Error, uniffi::Error)]
#[uniffi(flat_error)]
pub enum PackError {
    #[error("This is not a valid .ieltspack file.")]
    NotAPack,
    #[error(
        "This question pack uses the newer format version {major}.{minor}. Update the app first."
    )]
    UnsupportedVersion { major: u16, minor: u16 },
    /// The reason is one of the keys in `Shared/Strings/PackError.xcstrings`.
    #[error("The question pack is damaged: {0}")]
    Corrupted(String),
    #[error("The question pack failed its integrity check: {0}")]
    ChecksumMismatch(String),
    #[error("Missing from the question pack: {0}")]
    EntryNotFound(String),
    #[error("The question pack contains an invalid path: {0}")]
    InvalidPath(String),
    #[error("The question pack contains a duplicate path: {0}")]
    DuplicatePath(String),
    #[error("Can’t read or write the file: {0}")]
    Io(String),
    /// The server ignored the Range request; carrying on would download the whole file.
    #[error("The question pack server doesn’t support partial downloads.")]
    RangeNotSupported,
    #[error("The question pack on the server has changed. Check for updates again.")]
    RemoteChanged,
    #[error("The question pack server returned an error (HTTP {0}).")]
    Http(u16),
    #[error("The network connection failed: {0}")]
    Network(String),
    #[error("This question pack needs version {0} of the app or later.")]
    AppUpdateRequired(String),
    /// The computer can't play sound at all.
    #[error("Can’t play the audio: {0}")]
    Audio(String),
    /// The caller gave up. Nobody shows this.
    #[error("the request was cancelled")]
    Cancelled,
}

impl From<std::io::Error> for PackError {
    fn from(error: std::io::Error) -> Self {
        Self::Io(error.to_string())
    }
}
