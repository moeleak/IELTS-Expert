use std::sync::{Arc, Mutex, Weak};
use std::time::Duration;

use tokio_util::task::AbortOnDropHandle;

use super::{AppRelease, PackRelease, SemanticVersion};
use crate::PackError;
use crate::app::{AppConfiguration, Preferences};
use crate::ffi::{self, lock};
use crate::library::LibraryModel;
use crate::localization::text;
use crate::practice::{Clock, SystemClock};
use crate::source::{HttpFetcher, HttpFetching, PackLibrary};

const DAY: f64 = 24.0 * 60.0 * 60.0;

/// How often to look whether a day is over. Timers stand still while the computer sleeps, but the clock goes on.
const PATIENCE: Duration = Duration::from_secs(10 * 60);

/// A new version of the app.
#[derive(Debug, Clone, PartialEq, Eq, uniffi::Record)]
pub struct AppUpdate {
    pub version: String,
    pub notes: String,
    /// What to open in the browser. On Windows the same installer updates both editions. On the Mac the offline edition consists of several files, so this is the page with all of them.
    pub installer: String,
}

/// A new version of the online pack.
#[derive(Debug, Clone, PartialEq, Eq, uniffi::Record)]
pub struct PackUpdate {
    pub release: PackRelease,
    /// The new pack needs a newer app, which has to be updated first.
    pub requires_app_update: bool,
}

/// The result of a check by the user.
#[derive(Debug, Clone, PartialEq, Eq, uniffi::Enum)]
pub enum UpdateCheck {
    UpToDate,
    Found,
    /// One of the two checks failed. The other one may still have found something.
    Failed {
        message: String,
    },
}

#[derive(Debug, Clone, Default, PartialEq, Eq, uniffi::Record)]
pub struct UpdateState {
    pub app_update: Option<AppUpdate>,
    pub pack_update: Option<PackUpdate>,
    pub is_checking: bool,
}

/// Learns that an [`UpdateModel`] has changed.
#[uniffi::export(foreign)]
pub trait UpdateObserver: Send + Sync {
    /// The library calls this on any thread, so it only asks the thread of the interface to look at the new state.
    fn changed(&self);
}

/// Checks GitHub for new versions of the app, and the bucket for new versions of the online pack.
#[derive(uniffi::Object)]
pub struct UpdateModel {
    source: Source,
    packs: Option<Arc<PackLibrary>>,
    /// The version of the online pack in use; nothing when another pack is open.
    installed_pack: Box<dyn Fn() -> Option<String> + Send + Sync>,
    fetcher: Arc<dyn HttpFetching>,
    preferences: Arc<dyn Preferences>,
    observer: Arc<dyn UpdateObserver>,
    clock: Arc<dyn Clock>,
    state: Mutex<State>,
}

/// Where new versions of the app come from.
struct Source {
    app_version: String,
    repository: Option<String>,
    endpoint: Option<String>,
    installer: Installer,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
enum Installer {
    Windows,
    Mac,
    /// The page with the files of the offline edition for the Mac.
    MacOffline,
}

#[derive(Default)]
struct State {
    revision: u64,
    public: UpdateState,
    /// The version of the app that automatic checks don't offer.
    skipped: Option<String>,
    /// Ends when it is replaced or dropped.
    automatic_checks: Option<AbortOnDropHandle<()>>,
}

#[uniffi::export]
impl UpdateModel {
    #[uniffi::constructor]
    pub fn new(
        configuration: AppConfiguration,
        library: Arc<LibraryModel>,
        fetcher: Arc<HttpFetcher>,
        preferences: Arc<dyn Preferences>,
        observer: Arc<dyn UpdateObserver>,
    ) -> Self {
        let source = Source {
            endpoint: configuration.release_endpoint(),
            installer: if cfg!(windows) {
                Installer::Windows
            } else if configuration.is_offline_edition() {
                Installer::MacOffline
            } else {
                Installer::Mac
            },
            repository: configuration.repository,
            app_version: configuration.version,
        };
        let skipped = preferences.skipped_version();
        Self {
            source,
            packs: library.online().cloned(),
            installed_pack: Box::new(move || library.online_pack_version()),
            fetcher,
            preferences,
            observer,
            clock: Arc::new(SystemClock::default()),
            state: Mutex::new(State {
                skipped,
                ..State::default()
            }),
        }
    }

    /// Grows with every change that the interface shows.
    pub fn revision(&self) -> u64 {
        lock(&self.state).revision
    }

    pub fn state(&self) -> UpdateState {
        lock(&self.state).public.clone()
    }

    /// Checks now and then every 24 hours, unless the user has turned it off. Failures don't bother the user.
    ///
    /// Call this once the question pack is open, because its version is only known then.
    pub fn start_automatic_checks(self: Arc<Self>) {
        // Without another thread, the user can still check.
        let Ok(runtime) = ffi::runtime() else {
            return;
        };
        let checks = runtime.spawn(Self::check_every_day(Arc::downgrade(&self)));
        lock(&self.state).automatic_checks = Some(AbortOnDropHandle::new(checks));
    }

    pub fn stop_automatic_checks(&self) {
        let checks = lock(&self.state).automatic_checks.take();
        drop(checks);
    }

    /// Checks because the user asked for it, and also finds a version that was skipped before.
    ///
    /// Does nothing while another check is running, so disable the command then.
    pub async fn check(self: Arc<Self>) -> UpdateCheck {
        let check = ffi::call(None, async move { Ok(self.check_manually().await) });
        check.await.unwrap_or_else(|error| UpdateCheck::Failed {
            message: error.to_string(),
        })
    }

    /// Doesn't offer this version again, except when the user checks.
    pub fn skip(&self, version: String) {
        self.change(|state| {
            state.skipped = Some(version.clone());
            state.public.app_update = None;
        });
        self.preferences.set_skipped_version(Some(version));
    }

    /// The new version is in use now, or the user has chosen another pack. Updates are only offered for the online pack.
    pub fn pack_installed(&self) {
        self.change(|state| state.public.pack_update = None);
    }
}

impl UpdateModel {
    /// The model ends the checks, so they don't keep it alive.
    async fn check_every_day(model: Weak<Self>) {
        while let Some(model) = model.upgrade() {
            model.check_automatically().await;
            let clock = model.clock.clone();
            drop(model);
            wait_for_a_day(&*clock).await;
        }
    }

    async fn check_automatically(&self) {
        if self.preferences.checks_for_updates() {
            // It will be tried again.
            let _ = self.run_check(false).await;
        }
    }

    async fn check_manually(&self) -> UpdateCheck {
        if let Err(message) = self.run_check(true).await {
            return UpdateCheck::Failed { message };
        }
        let state = self.state();
        if state.app_update.is_none() && state.pack_update.is_none() {
            UpdateCheck::UpToDate
        } else {
            UpdateCheck::Found
        }
    }

    /// The results are in the state. The error is a message for the user.
    async fn run_check(&self, includes_skipped: bool) -> Result<(), String> {
        let is_checking = {
            let mut state = lock(&self.state);
            std::mem::replace(&mut state.public.is_checking, true)
        };
        if is_checking {
            return Ok(());
        }
        let _checking = Checking(self);
        self.change(|_| ());

        let installed = (self.installed_pack)();
        // The two checks are independent: if one fails, the result of the other still counts.
        let app = self.find_app_update().await;
        if let Ok(update) = &app {
            self.change(|state| {
                let is_offered = |update: &&AppUpdate| {
                    includes_skipped || state.skipped.as_ref() != Some(&update.version)
                };
                state.public.app_update = update.as_ref().filter(is_offered).cloned();
            });
        }
        let pack = self.find_pack_update(installed.as_deref()).await;
        if let Ok(update) = &pack {
            self.change(|state| {
                // The user may have changed to another pack in the meantime.
                let is_in_use = (self.installed_pack)() == installed;
                state.public.pack_update = update.as_ref().filter(|_| is_in_use).cloned();
            });
        }
        app?;
        pack.map_err(|error| error.to_string())?;
        Ok(())
    }

    async fn find_app_update(&self) -> Result<Option<AppUpdate>, String> {
        let (Some(repository), Some(endpoint)) = (&self.source.repository, &self.source.endpoint)
        else {
            return Ok(None);
        };
        let data = match self.fetcher.fetch(endpoint, 1 << 20).await {
            Ok(data) => data,
            // The repository has no published release yet.
            Err(PackError::Http(404)) => return Ok(None),
            Err(PackError::Http(403 | 429)) => {
                return Err(text!(
                    "GitHub is limiting requests right now. Try again later."
                ));
            }
            Err(error) => return Err(error.to_string()),
        };
        let release: AppRelease = serde_json::from_slice(&data)
            .map_err(|_| text!("GitHub returned an unexpected response."))?;
        let version = release.tag.parse::<SemanticVersion>();
        let Some(version) = version
            .ok()
            .filter(|_| release.is_newer(&self.source.app_version))
        else {
            return Ok(None);
        };
        let installer = match self.source.installer {
            Installer::Windows => release.windows_installer(repository).map(String::from),
            Installer::Mac => release.mac_installer(repository).map(String::from),
            Installer::MacOffline => release.mac_offline_page(repository),
        };
        let version = version.to_string();
        let Some(installer) = installer else {
            return Err(text!(
                "Version %@ is available, but no matching installer was found.",
                version
            ));
        };
        Ok(Some(AppUpdate {
            version,
            notes: release.changes(),
            installer,
        }))
    }

    async fn find_pack_update(
        &self,
        installed: Option<&str>,
    ) -> Result<Option<PackUpdate>, PackError> {
        let (Some(packs), Some(installed)) = (&self.packs, installed) else {
            return Ok(None);
        };
        let release = packs.latest_release().await?;
        let is_newer = release.is_newer(installed);
        Ok(is_newer.then(|| PackUpdate {
            requires_app_update: !release.supports(&self.source.app_version),
            release,
        }))
    }

    fn change(&self, change: impl FnOnce(&mut State)) {
        {
            let mut state = lock(&self.state);
            state.revision += 1;
            change(&mut state);
        }
        self.observer.changed();
    }
}

/// A check is running until this is dropped.
struct Checking<'a>(&'a UpdateModel);

impl Drop for Checking<'_> {
    fn drop(&mut self) {
        self.0.change(|state| state.public.is_checking = false);
    }
}

async fn wait_for_a_day(clock: &dyn Clock) {
    let (elapsed, time) = (clock.elapsed(), clock.now());
    loop {
        tokio::time::sleep(PATIENCE).await;
        let passed = clock.now().duration_since(time);
        let passed = passed.map_or(0.0, |passed| passed.as_secs_f64());
        // Somebody may also have set the clock back.
        if passed.max(clock.elapsed() - elapsed) >= DAY {
            return;
        }
    }
}

#[cfg(test)]
mod tests;
