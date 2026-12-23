//! What the library has to know from the app that uses it.

use std::fs;
use std::path::{Path, PathBuf};
use std::time::SystemTime;

use crate::update::AppRelease;

/// What the app was built with and where it keeps its data.
#[derive(Debug, Clone, Default, PartialEq, Eq, uniffi::Record)]
pub struct AppConfiguration {
    /// The version of the app, such as 1.0.0.
    pub version: String,
    /// The folder for the records and everything that is downloaded.
    pub folder: String,
    /// The question pack that came with the app, which makes it the offline edition. The program itself is identical in both editions.
    #[uniffi(default)]
    pub bundled_pack: Option<String>,
    /// The bucket with the online pack, as the build names it. Only HTTPS is accepted.
    #[uniffi(default)]
    pub pack_address: Option<String>,
    /// The repository whose releases are checked for updates, such as owner/repo.
    #[uniffi(default)]
    pub repository: Option<String>,
    /// Replaces the bucket in tests, also with one on this computer. Apps for users never set it.
    #[uniffi(default)]
    pub test_pack_address: Option<String>,
    /// Replaces GitHub in tests.
    #[uniffi(default)]
    pub test_release_address: Option<String>,
}

#[uniffi::export]
impl AppConfiguration {
    pub fn is_offline_edition(&self) -> bool {
        self.bundled_pack.is_some()
    }

    /// The bucket of the online pack. Nothing when the app was built without one.
    pub fn pack_folder(&self) -> Option<String> {
        let is_secure = |address: &&String| address.starts_with("https://");
        let built_in = self.pack_address.as_ref().filter(is_secure);
        self.test_pack_address.as_ref().or(built_in).cloned()
    }

    /// Where GitHub reports the latest release.
    pub fn release_endpoint(&self) -> Option<String> {
        let repository = self.repository.as_deref().filter(|name| !name.is_empty());
        let endpoint = || repository.map(AppRelease::endpoint);
        self.test_release_address.clone().or_else(endpoint)
    }

    /// The file with the records.
    pub fn records(&self) -> String {
        self.path("Records.sqlite")
    }

    /// The folder for the online pack.
    pub fn downloads(&self) -> String {
        self.path("Packs")
    }
}

impl AppConfiguration {
    fn path(&self, name: &str) -> String {
        let path = Path::new(&self.folder).join(name);
        path.to_string_lossy().into_owned()
    }
}

/// Finds the question pack next to the program. The installer keeps the name of the download, which contains the version, so there may be several.
#[uniffi::export]
pub fn newest_pack(folder: &str) -> Option<String> {
    let files = fs::read_dir(folder).ok()?.flatten();
    let packs = files.filter_map(|file| {
        let path = file.path();
        let is_pack = path.extension()?.eq_ignore_ascii_case("ieltspack");
        let changed = file.metadata().and_then(|data| data.modified());
        is_pack.then(|| (changed.unwrap_or(SystemTime::UNIX_EPOCH), path))
    });
    let (_, newest): (_, PathBuf) = packs.max()?;
    Some(newest.to_string_lossy().into_owned())
}

/// The settings that the library uses. The app keeps them, and both editions share them.
///
/// The library calls these functions on any thread, and other threads may wait for the result. So they return at once and never call the library.
#[uniffi::export(foreign)]
pub trait Preferences: Send + Sync {
    /// The path of the question pack chosen by the user; nothing when using the online pack.
    fn custom_pack(&self) -> Option<String>;
    fn set_custom_pack(&self, path: Option<String>);
    fn uses_online_pack(&self) -> bool;
    fn set_uses_online_pack(&self, value: bool);
    /// On until the user turns it off.
    fn checks_for_updates(&self) -> bool;
    /// The version of the app that the user doesn't want to hear about any more.
    fn skipped_version(&self) -> Option<String>;
    fn set_skipped_version(&self, version: Option<String>);
}

/// Tells how much room there is. Each system has its own idea of it: macOS can delete files that it only keeps for speed.
#[uniffi::export(foreign)]
pub trait DiskSpace: Send + Sync {
    /// The free bytes on the disk of a folder, which may not exist yet. Nothing when the system can't tell, for example in a network.
    fn available(&self, folder: String) -> Option<u64>;
}

#[cfg(test)]
mod tests {
    use std::fs::File;
    use std::time::Duration;

    use super::*;

    #[test]
    fn only_secure_buckets_are_accepted() {
        let configuration = |address: &str| AppConfiguration {
            pack_address: Some(address.into()),
            ..AppConfiguration::default()
        };
        let bucket = "https://bucket.example.com/ielts/";
        let secure = configuration(bucket);
        assert_eq!(secure.pack_folder().as_deref(), Some(bucket));
        for address in ["http://bucket.example.com/", "file:///packs/", ""] {
            assert_eq!(configuration(address).pack_folder(), None);
        }
        assert_eq!(AppConfiguration::default().pack_folder(), None);

        let server = "http://127.0.0.1:8000/";
        let tested = AppConfiguration {
            test_pack_address: Some(server.into()),
            ..secure
        };
        assert_eq!(tested.pack_folder().as_deref(), Some(server));
    }

    #[test]
    fn releases_come_from_the_repository() {
        let mut configuration = AppConfiguration {
            repository: Some("owner/repo".into()),
            ..AppConfiguration::default()
        };
        assert_eq!(
            configuration.release_endpoint(),
            Some(AppRelease::endpoint("owner/repo"))
        );
        configuration.test_release_address = Some("http://127.0.0.1:8000/latest".into());
        assert_eq!(
            configuration.release_endpoint(),
            configuration.test_release_address
        );
        let without = AppConfiguration {
            repository: Some(String::new()),
            ..AppConfiguration::default()
        };
        assert_eq!(without.release_endpoint(), None);
    }

    #[test]
    fn a_bundled_pack_makes_the_offline_edition() {
        let folder = tempfile::tempdir().unwrap();
        let path = |name: &str| folder.path().join(name).to_str().unwrap().to_owned();
        assert_eq!(newest_pack(&path("missing")), None);
        assert_eq!(newest_pack(&path("")), None);

        let add = |name: &str, age: u64| {
            let file = File::create(path(name)).unwrap();
            let time = SystemTime::now() - Duration::from_secs(age);
            file.set_modified(time).unwrap();
        };
        add("IELTS-Expert-2027.1.3.ieltspack", 60);
        add("IELTS-Expert-2026.12.22.ieltspack", 600);
        add("IELTSExpert.exe", 0);
        let configuration = AppConfiguration {
            folder: path(""),
            bundled_pack: newest_pack(&path("")),
            ..AppConfiguration::default()
        };
        assert!(configuration.is_offline_edition());
        assert!(!AppConfiguration::default().is_offline_edition());
        let newest = path("IELTS-Expert-2027.1.3.ieltspack");
        assert_eq!(configuration.bundled_pack, Some(newest));
        assert_eq!(configuration.records(), path("Records.sqlite"));
        assert_eq!(configuration.downloads(), path("Packs"));
    }
}
