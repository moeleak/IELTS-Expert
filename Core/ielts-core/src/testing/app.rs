use std::sync::Mutex;
use std::time::Duration;

use crate::app::{DiskSpace, Preferences};
use crate::ffi::lock;

/// Settings that several models share, as if the app had started again.
#[derive(Default)]
pub struct MemoryPreferences(Mutex<Settings>);

#[derive(Debug, Clone, Default, PartialEq, Eq)]
pub struct Settings {
    pub custom_pack: Option<String>,
    pub uses_online_pack: bool,
    pub ignores_updates: bool,
    pub skipped_version: Option<String>,
}

impl MemoryPreferences {
    pub fn get(&self) -> Settings {
        lock(&self.0).clone()
    }

    pub fn change(&self, change: impl FnOnce(&mut Settings)) {
        change(&mut lock(&self.0));
    }
}

impl Preferences for MemoryPreferences {
    fn custom_pack(&self) -> Option<String> {
        self.get().custom_pack
    }

    fn set_custom_pack(&self, path: Option<String>) {
        self.change(|settings| settings.custom_pack = path);
    }

    fn uses_online_pack(&self) -> bool {
        self.get().uses_online_pack
    }

    fn set_uses_online_pack(&self, value: bool) {
        self.change(|settings| settings.uses_online_pack = value);
    }

    fn checks_for_updates(&self) -> bool {
        !self.get().ignores_updates
    }

    fn skipped_version(&self) -> Option<String> {
        self.get().skipped_version
    }

    fn set_skipped_version(&self, version: Option<String>) {
        self.change(|settings| settings.skipped_version = version);
    }
}

/// A disk with this much room, or one that can't tell.
pub struct FixedSpace(pub Option<u64>);

impl DiskSpace for FixedSpace {
    fn available(&self, _: String) -> Option<u64> {
        self.0
    }
}

/// Waits for something that happens in the background.
pub async fn until(what: &str, condition: impl Fn() -> bool) {
    for _ in 0..5000 {
        if condition() {
            return;
        }
        tokio::time::sleep(Duration::from_millis(2)).await;
    }
    panic!("never happened: {what}");
}
