use std::fs;
use std::path::PathBuf;
use std::sync::Arc;
use std::time::Duration;

use tempfile::TempDir;

use super::{PACK_ID, RangeServer, file_names, write_pack_with_catalog, write_practice_pack};
use crate::model::{Catalog, json};
use crate::source::{HttpFetcher, HttpFetching, PackLibrary, ProxyResolver, RemotePackSource};
use crate::update::PackRelease;

/// A server for question packs and a folder for downloads.
pub struct Bucket {
    directory: TempDir,
    pub server: RangeServer,
    pub fetcher: Arc<HttpFetcher>,
}

/// The proxies of this computer don't know the server.
struct NoProxies;

impl ProxyResolver for NoProxies {
    fn proxy(&self, _: String) -> Option<String> {
        None
    }
}

impl Bucket {
    pub fn new() -> Self {
        let directory = tempfile::tempdir().unwrap();
        let bucket = directory.path().join("bucket");
        fs::create_dir(&bucket).unwrap();
        Self {
            directory,
            server: RangeServer::start(bucket),
            fetcher: Self::fetcher(),
        }
    }

    pub fn fetcher() -> Arc<HttpFetcher> {
        Arc::new(HttpFetcher::new("1.0.0".into(), Some(Arc::new(NoProxies))))
    }

    /// The path of a file on the server.
    pub fn file(&self, name: &str) -> PathBuf {
        self.directory.path().join("bucket").join(name)
    }

    pub fn downloads(&self) -> PathBuf {
        self.directory.path().join("cache")
    }

    pub fn downloaded_files(&self) -> Vec<String> {
        file_names(&self.downloads())
    }

    /// Adds `pack-<version>.ieltspack` and makes it the latest one.
    pub fn publish(&self, version: &str, media: &[(String, Vec<u8>)]) {
        let catalog = json::write(&Catalog::default());
        self.publish_with(version, media, "1.0", catalog);
    }

    pub fn publish_with(
        &self,
        version: &str,
        media: &[(String, Vec<u8>)],
        minimum_app_version: &str,
        catalog: Vec<u8>,
    ) {
        let file = format!("pack-{version}.ieltspack");
        let media: Vec<_> = media
            .iter()
            .map(|(path, data)| (path.as_str(), data.clone()))
            .collect();
        write_pack_with_catalog(&self.file(&file), version, &media, catalog);
        self.announce(version, file, minimum_app_version);
    }

    /// Adds a pack with exercises and makes it the latest one.
    pub fn publish_practice(&self, version: &str) {
        let file = format!("pack-{version}.ieltspack");
        write_practice_pack(&self.file(&file), PACK_ID, version);
        self.announce(version, file, "1.0.0");
    }

    fn announce(&self, version: &str, file: String, minimum_app_version: &str) {
        let release = PackRelease {
            pack_id: PACK_ID.into(),
            version: version.into(),
            size: fs::metadata(self.file(&file)).unwrap().len(),
            file,
            minimum_app_version: minimum_app_version.into(),
        };
        fs::write(self.file(PackRelease::FILE_NAME), json::write(&release)).unwrap();
    }

    pub fn library(&self) -> PackLibrary {
        self.library_with(self.fetcher.clone())
    }

    /// The library with another connection to the server.
    pub fn library_with(&self, fetcher: Arc<dyn HttpFetching>) -> PackLibrary {
        let mut library = PackLibrary::with_fetcher(
            self.server.address(),
            self.downloads(),
            "1.0.0".into(),
            fetcher,
        );
        library.retry_delay = RETRY_DELAY;
        library
    }

    pub async fn open(&self, version: &str) -> RemotePackSource {
        let address = format!("{}/pack-{version}.ieltspack", self.server.address());
        let directory = self.downloads();
        RemotePackSource::open(address, &directory, self.fetcher.clone(), RETRY_DELAY)
            .await
            .unwrap()
    }
}

const RETRY_DELAY: Duration = Duration::from_millis(5);
