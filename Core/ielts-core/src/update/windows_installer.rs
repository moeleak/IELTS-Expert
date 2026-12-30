//! The two Windows editions use the same per-user installer. Only the publisher can
//! authorize an executable, even when the release or a cached file has been replaced.

use std::fs::{self, File};
use std::io::Read;
use std::path::{Path, PathBuf};
use std::sync::Arc;

use base64::{Engine as _, engine::general_purpose::STANDARD};
use ring::{digest, signature};
use serde::Deserialize;

use super::{AppUpdate, SemanticVersion, semantic_version::is_newer};
use crate::app::AppConfiguration;
use crate::library::ProgressObserver;
use crate::source::{HttpFetcher, HttpFetching, files};
use crate::{Cancellation, PackError, ffi};

const SIGNER: &str = include_str!("../../../../Shared/WindowsUpdateSigner.sha256");
const MAX_SIZE: u64 = 512 * 1024 * 1024;

#[derive(Deserialize)]
#[serde(deny_unknown_fields)]
struct Manifest {
    file: String,
    size: u64,
    sha256: String,
    signer: String,
    signature: String,
}

fn hex(bytes: &[u8]) -> String {
    use std::fmt::Write;
    let mut text = String::with_capacity(bytes.len() * 2);
    for byte in bytes {
        write!(text, "{byte:02x}").unwrap();
    }
    text
}

impl Manifest {
    fn message(&self) -> String {
        format!(
            "IELTS Expert Windows update\n{}\n{}\n{}\n",
            self.file, self.size, self.sha256
        )
    }

    fn verify(data: &[u8], file: &str, pin: &str) -> Result<Self, PackError> {
        let invalid = |_| PackError::InvalidInstaller;
        let value: Self = serde_json::from_slice(data).map_err(|_| PackError::InvalidInstaller)?;
        let signer = STANDARD.decode(&value.signer).map_err(invalid)?;
        let sig = STANDARD.decode(&value.signature).map_err(invalid)?;
        if value.file != file
            || !(1..=MAX_SIZE).contains(&value.size)
            || value.sha256.len() != 64
            || !value.sha256.bytes().all(|b| b.is_ascii_hexdigit())
            || hex(digest::digest(&digest::SHA256, &signer).as_ref()) != pin.trim()
        {
            return Err(PackError::InvalidInstaller);
        }
        signature::UnparsedPublicKey::new(&signature::ED25519, signer)
            .verify(value.message().as_bytes(), &sig)
            .map_err(|_| PackError::InvalidInstaller)?;
        Ok(value)
    }

    // Hold the verified file open without write or delete sharing through Process.Start.
    fn open(&self, path: PathBuf) -> Result<WindowsInstaller, PackError> {
        let mut options = File::options();
        options.read(true);
        #[cfg(windows)]
        {
            use std::os::windows::fs::OpenOptionsExt;
            use windows_sys::Win32::Storage::FileSystem::FILE_SHARE_READ;
            options.share_mode(FILE_SHARE_READ);
        }
        let mut file = files::retry(|| options.open(&path))?;
        if file.metadata()?.len() != self.size {
            return Err(PackError::InvalidInstaller);
        }
        let mut hash = digest::Context::new(&digest::SHA256);
        let mut buf = vec![0; 128 * 1024];
        loop {
            let n = file.read(&mut buf)?;
            if n == 0 {
                break;
            }
            hash.update(&buf[..n]);
        }
        if hex(hash.finish().as_ref()) != self.sha256 {
            return Err(PackError::InvalidInstaller);
        }
        Ok(WindowsInstaller { path, _file: file })
    }
}

#[derive(uniffi::Object)]
pub struct WindowsInstaller {
    path: PathBuf,
    _file: File,
}

#[uniffi::export]
impl WindowsInstaller {
    pub fn path(&self) -> String {
        self.path.to_string_lossy().into_owned()
    }
}

fn release(
    configuration: &AppConfiguration,
    update: &AppUpdate,
) -> Result<(String, String), PackError> {
    let repo = configuration
        .repository
        .as_deref()
        .ok_or(PackError::InvalidInstaller)?;
    let version = &update.version;
    let file = format!("IELTS-Expert-{version}-Setup.exe");
    let base = format!("https://github.com/{repo}/releases/download/v{version}");
    if !version.bytes().all(|b| b.is_ascii_digit() || b == b'.')
        || !is_newer(version, &configuration.version)
        || update.installer != format!("{base}/{file}")
    {
        return Err(PackError::InvalidInstaller);
    }
    Ok((base, file))
}

/// Leave newer downloads alone: they can be reused after a cancelled installation.
pub(super) fn remove_installed(configuration: &AppConfiguration) {
    let Ok(current) = configuration.version.parse::<SemanticVersion>() else {
        return;
    };
    let folder = Path::new(&configuration.folder).join("Updates");
    let Ok(entries) = fs::read_dir(folder) else {
        return;
    };
    for entry in entries.flatten() {
        let name = entry.file_name();
        let version = name
            .to_str()
            .and_then(|name| name.strip_prefix("IELTS-Expert-"))
            .and_then(|name| name.strip_suffix("-Setup.exe"))
            .and_then(|version| version.parse::<SemanticVersion>().ok());
        if version.is_some_and(|version| version <= current) {
            files::try_delete(&entry.path());
        }
    }
}

/// The caller can only obtain a handle to bytes that match this release's signed manifest.
#[uniffi::export]
pub async fn download_windows_installer(
    configuration: AppConfiguration,
    update: AppUpdate,
    fetcher: Arc<HttpFetcher>,
    progress: Arc<dyn ProgressObserver>,
    cancellation: Arc<Cancellation>,
) -> Result<Arc<WindowsInstaller>, PackError> {
    let (base, file) = release(&configuration, &update)?;
    let folder = Path::new(&configuration.folder).join("Updates");
    ffi::call(Some(cancellation), async move {
        let result = prepare(&fetcher, &base, &file, folder, SIGNER, &*progress).await?;
        Ok(Arc::new(result))
    })
    .await
}

async fn prepare(
    fetcher: &HttpFetcher,
    base: &str,
    file: &str,
    folder: PathBuf,
    pin: &str,
    progress: &dyn ProgressObserver,
) -> Result<WindowsInstaller, PackError> {
    let data = fetcher
        .fetch(&format!("{base}/windows-update.json"), 8192)
        .await
        .map_err(|_| PackError::InstallerUnavailable)?;
    let manifest = Manifest::verify(&data, file, pin)?;
    let path = folder.join(file);
    let (manifest, path, cached) = ffi::blocking(move || {
        fs::create_dir_all(&folder)?;
        let cached = if path.is_file() {
            manifest.open(path.clone()).ok()
        } else {
            None
        };
        Ok((manifest, path, cached))
    })
    .await?;
    if let Some(installer) = cached {
        return Ok(installer);
    }
    let (temp, output) = files::TemporaryFile::create_for(&path)?;
    progress.progress(0, manifest.size);
    fetcher
        .download_file(
            &format!("{base}/{file}"),
            output,
            manifest.size,
            &|received| progress.progress(received, manifest.size),
        )
        .await?;
    ffi::blocking(move || {
        temp.replace(&path)?;
        manifest
            .open(path.clone())
            .inspect_err(|_| files::try_delete(&path))
    })
    .await
}

#[cfg(test)]
mod tests;
