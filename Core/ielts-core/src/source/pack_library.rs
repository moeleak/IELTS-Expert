use std::fs;
use std::io::ErrorKind;
use std::path::{Path, PathBuf};
use std::sync::Arc;
use std::time::Duration;

use tokio::sync::Mutex;

use super::local_cache::{LocalCache, ledger_path, partial_path};
use super::{HttpFetcher, HttpFetching, RemotePackSource, files};
use crate::PackError;
use crate::ffi::blocking;
use crate::format::PackReader;
use crate::model::json;
use crate::update::PackRelease;

const ACTIVE_FILE: &str = "active.json";

/// Manages the online pack: which version to open, checking for updates, and removing old caches.
///
/// Dropping a future cancels it.
#[derive(uniffi::Object)]
pub struct PackLibrary {
    folder: String,
    directory: PathBuf,
    app_version: String,
    fetcher: Arc<dyn HttpFetching>,
    pub(crate) retry_delay: Duration,
    /// Held while something opens, reads or changes the active version.
    changing: Arc<Mutex<()>>,
}

#[uniffi::export]
impl PackLibrary {
    /// `folder` is the address of the bucket, and `directory` the folder on this computer for everything that is downloaded.
    #[uniffi::constructor]
    pub fn new(
        folder: String,
        directory: String,
        app_version: String,
        fetcher: Arc<HttpFetcher>,
    ) -> Self {
        Self::with_fetcher(folder, directory.into(), app_version, fetcher)
    }
}

impl PackLibrary {
    pub fn with_fetcher(
        folder: String,
        directory: PathBuf,
        app_version: String,
        fetcher: Arc<dyn HttpFetching>,
    ) -> Self {
        Self {
            folder,
            directory,
            app_version,
            fetcher,
            retry_delay: RemotePackSource::RETRY_DELAY,
            changing: Arc::default(),
        }
    }

    pub fn directory(&self) -> &Path {
        &self.directory
    }

    /// Nothing before the first use.
    pub async fn active_release(&self) -> Result<Option<PackRelease>, PackError> {
        self.alone_on_disk(active_release).await
    }

    pub async fn latest_release(&self) -> Result<PackRelease, PackError> {
        let address = PackRelease::endpoint(&self.folder);
        let data = self.fetcher.fetch(&address, 64 << 10).await?;
        let release: PackRelease = serde_json::from_slice(&data)
            .map_err(|_| PackError::Corrupted(format!("can’t parse {}", PackRelease::FILE_NAME)))?;
        release.address_in(&self.folder)?;
        Ok(release)
    }

    /// Needs no network when there is a cache; the first use opens the latest version.
    pub async fn open(&self) -> Result<PackReader, PackError> {
        {
            // Nobody may delete its files before they are open.
            let _guard = self.changing.lock().await;
            if let Some(active) = self.on_disk(active_release).await? {
                return self.open_release(&active).await;
            }
        }
        self.install(&self.latest_release().await?).await
    }

    /// Switches to a new version, copying unchanged content from the old cache. The old version stays usable if this fails or is cancelled.
    ///
    /// Close readers of the old version afterwards; on Windows [`Self::remove_unused`] can delete their files only then.
    pub async fn install(&self, release: &PackRelease) -> Result<PackReader, PackError> {
        if !release.supports(&self.app_version) {
            return Err(PackError::AppUpdateRequired(
                release.minimum_app_version.clone(),
            ));
        }
        let previous = self.active_release().await?;
        let reader = self.open_release(release).await?;
        // This version of the app may not understand the new catalog. The pack can't be opened then, so keep the old one.
        reader.catalog().await?;
        let previous = previous.filter(|previous| previous.file != release.file);
        if let (Some(previous), Some(remote)) = (previous, reader.source().remote()) {
            let old = self.on_disk(move |directory| LocalCache::open(directory, &previous.file));
            if let Some(old) = old.await? {
                remote.reuse(old).await?;
            }
        }
        let release = release.clone();
        self.alone_on_disk(move |directory| {
            files::write_atomically(&directory.join(ACTIVE_FILE), &json::write(&release))?;
            remove(directory, Some(&release.file));
            Ok(())
        })
        .await?;
        Ok(reader)
    }

    /// Deletes everything that was downloaded.
    pub async fn clear(&self) -> Result<(), PackError> {
        self.alone_on_disk(|directory| {
            remove(directory, None);
            files::try_delete(&directory.join(ACTIVE_FILE));
            Ok(())
        })
        .await
    }

    /// Deletes the files of older versions.
    pub async fn remove_unused(&self) {
        // If the active version can't be read, they are deleted after the next update.
        let _ = self
            .alone_on_disk(|directory| {
                if let Some(active) = active_release(directory)? {
                    remove(directory, Some(&active.file));
                }
                Ok(())
            })
            .await;
    }

    async fn open_release(&self, release: &PackRelease) -> Result<PackReader, PackError> {
        let address = release.address_in(&self.folder)?;
        let complete = self.directory.join(&release.file);
        let is_complete = self.on_disk({
            let complete = complete.clone();
            move |_| Ok(complete.is_file())
        });
        if is_complete.await? {
            return PackReader::open_file(complete).await;
        }
        let source = RemotePackSource::open(
            address,
            &self.directory,
            self.fetcher.clone(),
            self.retry_delay,
        );
        PackReader::open(Arc::new(source.await?)).await
    }

    /// If the future is dropped, work that has begun still comes to its end. Whoever wants to know the active version then waits for it.
    async fn alone_on_disk<T: Send + 'static>(
        &self,
        work: impl FnOnce(&Path) -> Result<T, PackError> + Send + 'static,
    ) -> Result<T, PackError> {
        let guard = self.changing.clone().lock_owned().await;
        self.on_disk(move |directory| {
            let _guard = guard;
            work(directory)
        })
        .await
    }

    async fn on_disk<T: Send + 'static>(
        &self,
        work: impl FnOnce(&Path) -> Result<T, PackError> + Send + 'static,
    ) -> Result<T, PackError> {
        let directory = self.directory.clone();
        blocking(move || work(&directory)).await
    }
}

/// An error means that the file can't be read now. A damaged one counts as missing.
fn active_release(directory: &Path) -> Result<Option<PackRelease>, PackError> {
    match files::retry(|| fs::read(directory.join(ACTIVE_FILE))) {
        Ok(data) => Ok(serde_json::from_slice(&data).ok()),
        Err(error) if error.kind() == ErrorKind::NotFound => Ok(None),
        Err(error) => Err(error.into()),
    }
}

/// Deletes all packs except one.
fn remove(directory: &Path, except: Option<&str>) {
    let Ok(files) = fs::read_dir(directory) else {
        return;
    };
    let kept = except.map(|name| {
        let path = directory.join(name);
        [partial_path(&path), ledger_path(&path), path]
    });
    for file in files.flatten() {
        let path = file.path();
        let is_pack = file.file_name().to_string_lossy().contains(".ieltspack");
        if is_pack && !kept.iter().flatten().any(|kept| *kept == path) {
            files::try_delete(&path);
        }
    }
}
