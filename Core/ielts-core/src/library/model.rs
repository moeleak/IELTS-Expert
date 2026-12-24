use std::collections::HashSet;
use std::mem;
use std::path::{Path, absolute};
use std::sync::{Arc, Mutex, Weak};
use std::time::{Duration, Instant};

use tokio_util::sync::CancellationToken;

use super::{LibraryContent, LibraryRows};
use crate::app::{AppConfiguration, DiskSpace, Preferences};
use crate::ffi::{self, blocking, lock};
use crate::format::PackReader;
use crate::localization::{file_size, text};
use crate::navigation::SidebarSection;
use crate::source::{DownloadProgress, HttpFetcher, PackLibrary};
use crate::storage::RecordStore;
use crate::update::PackRelease;
use crate::{Cancellation, PackError};

/// Room that has to remain on the disk after downloading everything.
const SPARE_SPACE: u64 = 500 << 20;

/// A fast connection would report its progress thousands of times per second.
const REPORT_INTERVAL: Duration = Duration::from_millis(50);

#[derive(Debug, Clone, PartialEq, Eq, uniffi::Enum)]
pub enum LibraryPhase {
    Opening,
    /// Nothing has been chosen yet; only without a built-in pack.
    Choosing,
    Failed {
        message: String,
    },
    /// See [`LibraryModel::content`].
    Ready,
}

/// The download of the whole online pack.
#[derive(Debug, Clone, PartialEq, Eq, uniffi::Enum)]
pub enum FullDownload {
    Idle,
    Running {
        progress: DownloadProgress,
    },
    Paused {
        /// Why it stopped; nothing when the user paused it.
        message: Option<String>,
    },
}

/// Everything that the interface shows about the question pack.
#[derive(Debug, Clone, PartialEq, Eq, uniffi::Record)]
pub struct LibraryState {
    pub phase: LibraryPhase,
    pub full_download: FullDownload,
    pub downloaded_bytes: u64,
    pub missing_bytes: u64,
    /// True only while reading from the bucket with content still missing.
    pub is_streaming: bool,
    /// The file chosen by the user; nothing when using the online pack.
    pub custom_pack: Option<String>,
    pub uses_online_pack: bool,
    /// The version to compare with the bucket; nothing unless the online pack is open.
    pub online_pack_version: Option<String>,
    /// A new version of the online pack is being prepared. Downloads have to wait until it is open.
    pub is_installing: bool,
    /// Changes when there is another [`LibraryModel::content`].
    pub content_revision: u64,
    /// Changes when other units are entirely on this computer.
    pub downloads_revision: u64,
}

/// Learns that a [`LibraryModel`] has changed.
#[uniffi::export(foreign)]
pub trait LibraryObserver: Send + Sync {
    /// The library calls this on any thread, so it only asks the thread of the interface to look at the new state.
    fn changed(&self);
}

/// Learns how a download proceeds, on any thread.
#[uniffi::export(foreign)]
pub trait ProgressObserver: Send + Sync {
    fn progress(&self, received: u64, total: u64);
}

/// Decides where the question pack is opened from and handles downloads.
///
/// The offline edition always uses its built-in pack. In the standard edition the user chooses a file on this computer or the online pack, whose address is part of the app.
#[derive(uniffi::Object)]
pub struct LibraryModel {
    bundled: Option<String>,
    online: Option<Arc<PackLibrary>>,
    preferences: Arc<dyn Preferences>,
    disk: Arc<dyn DiskSpace>,
    observer: Arc<dyn LibraryObserver>,
    state: Mutex<State>,
    /// Held while writing to the settings.
    saving: Mutex<()>,
}

struct State {
    revision: u64,
    phase: Phase,
    full_download: FullDownload,
    downloaded_units: Arc<HashSet<String>>,
    downloaded_bytes: u64,
    missing_bytes: u64,
    custom_pack: Option<String>,
    uses_online_pack: bool,
    is_installing: bool,
    content_revision: u64,
    downloads_revision: u64,
    /// The number of the last request to open a pack, and of the one that decides which pack is shown.
    requests: u64,
    current: u64,
    /// Belongs to the current request. Only this one may change the pack, so the next one cancels it.
    opening: CancellationToken,
    download: Option<Download>,
    is_closed: bool,
}

enum Phase {
    Opening,
    Choosing,
    Failed(String),
    Ready(Arc<LibraryContent>),
}

/// The full download that is running.
#[derive(Clone)]
struct Download {
    pause: CancellationToken,
    /// Cancelled when nothing is downloaded any more and the state says so.
    ended: CancellationToken,
}

/// Where the question pack comes from.
enum Source {
    Bundled(String),
    Custom(String),
    Online(Arc<PackLibrary>),
    Undecided,
}

#[uniffi::export]
impl LibraryModel {
    /// Nothing is open before the first call of [`Self::open`].
    #[uniffi::constructor]
    pub fn new(
        configuration: AppConfiguration,
        fetcher: Arc<HttpFetcher>,
        preferences: Arc<dyn Preferences>,
        disk: Arc<dyn DiskSpace>,
        observer: Arc<dyn LibraryObserver>,
    ) -> Self {
        let online = configuration.pack_folder().map(|folder| {
            let downloads = configuration.downloads();
            let version = configuration.version.clone();
            Arc::new(PackLibrary::new(folder, downloads.into(), version, fetcher))
        });
        Self::with_library(
            configuration.bundled_pack,
            online,
            preferences,
            disk,
            observer,
        )
    }

    /// Grows with every change that the interface shows.
    pub fn revision(&self) -> u64 {
        lock(&self.state).revision
    }

    pub fn state(&self) -> LibraryState {
        lock(&self.state).public()
    }

    /// The open question pack. An exercise that begins with it holds a lease, because the library may change to another one at any time.
    pub fn content(&self) -> Option<Arc<LibraryContent>> {
        lock(&self.state).content().cloned()
    }

    pub fn can_choose_pack(&self) -> bool {
        self.bundled.is_none()
    }

    /// False in the offline edition, and when the app was built without the address of a bucket.
    pub fn has_online_pack(&self) -> bool {
        self.online.is_some()
    }

    /// The rows of a section of the sidebar. The content is that of the page, which may be older than the one that is open now.
    pub fn rows(
        &self,
        section: SidebarSection,
        content: &LibraryContent,
        store: &RecordStore,
    ) -> LibraryRows {
        let downloaded_units = lock(&self.state).downloaded_units.clone();
        LibraryRows::read(section, content, store, &downloaded_units)
    }

    // MARK: Opening

    /// Opens what the user has chosen, for the first time or again.
    pub async fn open(self: Arc<Self>) {
        self.run(|model| async move {
            let request = model.begin();
            model.open_chosen(&request).await;
        })
        .await;
    }

    /// Returns a message for the user when the file can't be used; the pack in use stays open then.
    pub async fn open_custom_pack(self: Arc<Self>, file: String) -> Option<String> {
        let work = async move { Ok(self.open_file(&file).await) };
        let result = ffi::call(None, work).await;
        result.unwrap_or_else(|error| Some(error.to_string()))
    }

    pub async fn open_online_pack(self: Arc<Self>) {
        if self.online.is_none() {
            return;
        }
        self.run(|model| async move {
            let request = model.change_if(|state| {
                if state.is_closed {
                    return None;
                }
                // The file must not pass for the online pack until that is open.
                let file = state.custom_pack.is_some();
                let previous = file.then(|| state.hide_content()).flatten();
                state.choose(None);
                Some((state.begin_next(), previous))
            });
            if let Some((request, previous)) = request {
                release(previous);
                model.save_choice();
                model.open_chosen(&request).await;
            }
        })
        .await;
    }

    /// Changes to a new version of the online pack. The version in use stays open meanwhile, and also if this fails. Choosing another pack cancels it.
    ///
    /// Returns whether the new version is in use now.
    pub async fn install(self: Arc<Self>, release: PackRelease) -> Result<bool, PackError> {
        ffi::call(None, async move { self.install_release(&release).await }).await
    }

    // MARK: Downloading

    /// Fetches the content of the online pack first; returns immediately for a pack on this computer.
    #[uniffi::method(default(progress = None, cancellation = None))]
    pub async fn prepare(
        self: Arc<Self>,
        paths: Vec<String>,
        progress: Option<Arc<dyn ProgressObserver>>,
        cancellation: Option<Arc<Cancellation>>,
    ) -> Result<(), PackError> {
        // The pack that is open now. The work begins on another thread, and until then the user may have chosen another pack.
        let content = self.content();
        ffi::call(cancellation, async move {
            let Some(remote) = content.as_ref().and_then(|content| content.remote()) else {
                return Ok(());
            };
            let report = throttled(move |value| {
                if let Some(progress) = &progress {
                    progress.progress(value.received, value.total);
                }
            });
            remote.prepare(&paths, &report).await?;
            self.change(State::read_downloads);
            Ok(())
        })
        .await
    }

    /// Downloads the rest of the pack in the background.
    pub fn start_full_download(self: Arc<Self>) {
        let Some(online) = &self.online else {
            return;
        };
        let folder = online.directory().to_string_lossy().into_owned();
        let free = self.disk.available(folder);
        let started = self.change_if(|state| {
            let content = state.content().filter(|content| content.remote().is_some());
            let content = content.cloned()?;
            if state.download.is_some() || state.is_installing {
                return None;
            }
            let missing = state.missing_bytes;
            if let Some(free) = free.filter(|free| *free < missing.saturating_add(SPARE_SPACE)) {
                let message = text!(
                    "Not enough disk space: %@ left to download, %@ available.",
                    file_size(missing as i64),
                    file_size(free as i64)
                );
                state.full_download = FullDownload::Paused {
                    message: Some(message),
                };
                return Some(None);
            }
            state.full_download = FullDownload::Running {
                progress: DownloadProgress {
                    received: 0,
                    total: missing,
                },
            };
            let download = Download {
                pause: CancellationToken::new(),
                ended: CancellationToken::new(),
            };
            state.download = Some(download.clone());
            Some(Some((content, download)))
        });
        let Some(Some((content, download))) = started else {
            return;
        };
        let mut ending = DownloadEnd {
            model: Arc::downgrade(&self),
            result: FullDownload::Paused { message: None },
            download,
        };
        match ffi::runtime() {
            Ok(runtime) => drop(runtime.spawn(download_all(content, ending))),
            Err(error) => {
                ending.result = FullDownload::Paused {
                    message: Some(error.to_string()),
                }
            }
        }
    }

    pub fn pause_full_download(&self) {
        lock(&self.state).pause_download();
    }

    /// Deletes everything that was downloaded and opens the online pack again.
    pub async fn clear_downloads(self: Arc<Self>) {
        let Some(online) = self.online.clone() else {
            return;
        };
        self.run(|model| async move {
            let request = {
                let mut state = lock(&model.state);
                if state.is_installing {
                    return;
                }
                state.begin_next()
            };
            let closed = model.change_after_download(&request, State::hide_content);
            let Some(content) = closed.await else {
                return;
            };
            release(content);
            // What can't be deleted now is deleted after the next update.
            let _ = online.clear().await;
            model.open_chosen(&request).await;
        })
        .await;
    }

    /// Ends downloads and closes the question pack at the end of the app. Nothing can be opened after that.
    pub fn close(&self) {
        let content = {
            let mut state = lock(&self.state);
            state.is_closed = true;
            state.opening.cancel();
            state.pause_download();
            state.revision += 1;
            state.hide_content()
        };
        release(content);
    }
}

impl LibraryModel {
    pub(crate) fn with_library(
        bundled: Option<String>,
        online: Option<Arc<PackLibrary>>,
        preferences: Arc<dyn Preferences>,
        disk: Arc<dyn DiskSpace>,
        observer: Arc<dyn LibraryObserver>,
    ) -> Self {
        // Both editions share their settings, so ignore what was chosen in the other one.
        let can_choose = bundled.is_none();
        let online = online.filter(|_| can_choose);
        let custom_pack = preferences.custom_pack().filter(|_| can_choose);
        let uses_online_pack =
            custom_pack.is_none() && online.is_some() && preferences.uses_online_pack();
        Self {
            bundled,
            online,
            preferences,
            disk,
            observer,
            state: Mutex::new(State {
                revision: 0,
                phase: Phase::Opening,
                full_download: FullDownload::Idle,
                downloaded_units: Arc::default(),
                downloaded_bytes: 0,
                missing_bytes: 0,
                custom_pack,
                uses_online_pack,
                is_installing: false,
                content_revision: 0,
                downloads_revision: 0,
                requests: 0,
                current: 0,
                opening: CancellationToken::new(),
                download: None,
                is_closed: false,
            }),
            saving: Mutex::default(),
        }
    }

    pub(crate) fn online(&self) -> Option<&Arc<PackLibrary>> {
        self.online.as_ref()
    }

    /// See [`LibraryState::online_pack_version`].
    pub fn online_pack_version(&self) -> Option<String> {
        lock(&self.state).online_pack_version()
    }

    /// Runs work that can't fail on the threads of the library.
    async fn run<Work: Future<Output = ()> + Send + 'static>(
        self: Arc<Self>,
        work: impl FnOnce(Arc<Self>) -> Work,
    ) {
        let work = work(self.clone());
        let result = ffi::call(None, async move {
            work.await;
            Ok(())
        });
        if let Err(error) = result.await {
            let request = self.begin();
            self.show(&request, Phase::Failed(error.to_string()));
        }
    }

    // MARK: Changing the state

    /// Makes a change and tells the app about it.
    fn change<T>(&self, change: impl FnOnce(&mut State) -> T) -> T {
        let result = {
            let mut state = lock(&self.state);
            state.revision += 1;
            change(&mut state)
        };
        self.observer.changed();
        result
    }

    /// Makes a change that may turn out to be unnecessary.
    fn change_if<T>(&self, change: impl FnOnce(&mut State) -> Option<T>) -> Option<T> {
        let result = {
            let mut state = lock(&self.state);
            let result = change(&mut state)?;
            state.revision += 1;
            result
        };
        self.observer.changed();
        Some(result)
    }

    /// Pauses the full download, waits until it has stopped, and then makes a change. Does nothing when another request came in meanwhile.
    async fn change_after_download<T>(
        &self,
        request: &CancellationToken,
        change: impl FnOnce(&mut State) -> T,
    ) -> Option<T> {
        loop {
            let ended = {
                let mut state = lock(&self.state);
                // The next request may have started a download of its own by now.
                if request.is_cancelled() {
                    return None;
                }
                match &state.download {
                    Some(download) => {
                        download.pause.cancel();
                        download.ended.clone()
                    }
                    None => {
                        state.revision += 1;
                        let result = change(&mut state);
                        drop(state);
                        self.observer.changed();
                        return Some(result);
                    }
                }
            };
            ended.cancelled().await;
        }
    }

    fn begin(&self) -> CancellationToken {
        lock(&self.state).begin_next()
    }

    /// Writes the choice of the user to the settings. When two choices overlap, the last one to come here writes what is in use, and not what it has chosen itself.
    fn save_choice(&self) {
        let _saving = lock(&self.saving);
        let (custom_pack, uses_online_pack) = {
            let state = lock(&self.state);
            (state.custom_pack.clone(), state.uses_online_pack)
        };
        self.preferences.set_custom_pack(custom_pack);
        self.preferences.set_uses_online_pack(uses_online_pack);
    }

    // MARK: Opening

    async fn open_chosen(&self, request: &CancellationToken) {
        let closed = self.change_after_download(request, |state| {
            let source = match (&self.bundled, &state.custom_pack, &self.online) {
                (Some(file), _, _) => Source::Bundled(file.clone()),
                (_, Some(file), _) => Source::Custom(file.clone()),
                (_, _, Some(online)) if state.uses_online_pack => Source::Online(online.clone()),
                _ => Source::Undecided,
            };
            (source, state.hide_content())
        });
        let Some((source, content)) = closed.await else {
            return;
        };
        release(content);
        if let Some(phase) = ffi::unless_cancelled(request, read(source)).await {
            let phase = phase.unwrap_or_else(|error| Phase::Failed(error.to_string()));
            self.show(request, phase);
        }
    }

    /// Returns false when another request came in before.
    fn show(&self, request: &CancellationToken, phase: Phase) -> bool {
        let shown = self.change_if(|state| {
            let is_current = !request.is_cancelled();
            is_current.then(|| state.show(phase))
        });
        let is_shown = shown.is_some();
        release(shown.flatten());
        is_shown
    }

    async fn open_file(&self, file: &str) -> Option<String> {
        if !self.can_choose_pack() {
            return Some(text!(
                "The offline edition always uses its built-in question pack."
            ));
        }
        // A file given on the command line is relative to a folder that is another one at the next start.
        let path = absolute(file).unwrap_or_else(|_| file.into());
        let number = {
            let mut state = lock(&self.state);
            state.requests += 1;
            state.requests
        };
        // This reads the catalog too, which may be damaged. The pack in use is not affected.
        let content = match read_file(&path).await {
            Ok(content) => content,
            Err(error) => {
                let is_current = number >= lock(&self.state).current;
                let message = text!("Can’t open “%@”: %@", name(&path), error.to_string());
                return is_current.then_some(message);
            }
        };
        let request = {
            let mut state = lock(&self.state);
            // Another pack was chosen while this one was opening.
            if number < state.current {
                return None;
            }
            state.begin(number)
        };
        let shown = self.change_after_download(&request, |state| {
            state.choose(Some(path.to_string_lossy().into_owned()));
            state.show(Phase::Ready(content))
        });
        if let Some(previous) = shown.await {
            self.save_choice();
            release(previous);
        }
        None
    }

    async fn install_release(self: &Arc<Self>, release: &PackRelease) -> Result<bool, PackError> {
        let Some(online) = &self.online else {
            return Ok(false);
        };
        let request = self.change_if(|state| {
            // Updates are only offered for the online pack that is open. While it is opening, a failed update would leave nothing open.
            if state.is_installing || state.is_closed || state.online_pack_version().is_none() {
                return None;
            }
            state.is_installing = true;
            Some((state.begin_next(), state.download.is_some()))
        });
        let Some((request, was_downloading)) = request else {
            return Ok(false);
        };
        let _installation = Installation {
            model: self,
            was_downloading,
        };
        let work = async {
            self.change_after_download(&request, |_| ()).await;
            let reader = online.install(release).await?;
            LibraryContent::open(reader).await
        };
        let content = match ffi::unless_cancelled(&request, work).await {
            None => return Ok(false),
            Some(content) => content?,
        };
        if !self.show(&request, Phase::Ready(content)) {
            return Ok(false);
        }
        // The files of the old version could not be deleted while they were open.
        online.remove_unused().await;
        Ok(!request.is_cancelled())
    }
}

impl Drop for LibraryModel {
    fn drop(&mut self) {
        self.close();
    }
}

impl State {
    /// Starts a request to open a pack, which cancels the one before.
    fn begin_next(&mut self) -> CancellationToken {
        self.requests += 1;
        self.begin(self.requests)
    }

    fn begin(&mut self, number: u64) -> CancellationToken {
        self.current = number;
        self.opening.cancel();
        self.opening = CancellationToken::new();
        if self.is_closed {
            self.opening.cancel();
        }
        self.opening.clone()
    }

    /// A file, or the online pack.
    fn choose(&mut self, file: Option<String>) {
        self.uses_online_pack = file.is_none();
        self.custom_pack = file;
    }

    fn content(&self) -> Option<&Arc<LibraryContent>> {
        match &self.phase {
            Phase::Ready(content) => Some(content),
            _ => None,
        }
    }

    fn online_pack_version(&self) -> Option<String> {
        let content = self.content().filter(|_| self.uses_online_pack)?;
        Some(content.manifest().content_version.clone())
    }

    /// Returns the content that was open before. It has to be released once the state is unlocked.
    #[must_use]
    fn show(&mut self, phase: Phase) -> Option<Arc<LibraryContent>> {
        let previous = match mem::replace(&mut self.phase, phase) {
            Phase::Ready(content) => Some(content),
            _ => None,
        };
        if previous.is_some() || self.content().is_some() {
            self.content_revision += 1;
        }
        // The views for the new pack are created at once, and need to know what is already on this computer.
        self.read_downloads();
        self.full_download = FullDownload::Idle;
        previous
    }

    #[must_use]
    fn hide_content(&mut self) -> Option<Arc<LibraryContent>> {
        self.show(Phase::Opening)
    }

    fn pause_download(&self) {
        if let Some(download) = &self.download {
            download.pause.cancel();
        }
    }

    fn read_downloads(&mut self) {
        let content = self.content().cloned();
        let remote = content.as_ref().and_then(|content| content.remote());
        let units = match (&content, remote) {
            (Some(content), Some(remote)) => {
                let exams = content.catalog().exams.iter();
                remote.available(exams.map(|exam| (exam.id.clone(), content.paths(&exam.id))))
            }
            _ => HashSet::new(),
        };
        self.downloaded_bytes = remote.map_or(0, |remote| remote.downloaded_bytes());
        self.missing_bytes = remote.map_or(0, |remote| remote.missing_bytes());
        if units != *self.downloaded_units {
            self.downloaded_units = Arc::new(units);
            self.downloads_revision += 1;
        }
    }

    fn public(&self) -> LibraryState {
        LibraryState {
            phase: match &self.phase {
                Phase::Opening => LibraryPhase::Opening,
                Phase::Choosing => LibraryPhase::Choosing,
                Phase::Failed(message) => LibraryPhase::Failed {
                    message: message.clone(),
                },
                Phase::Ready(_) => LibraryPhase::Ready,
            },
            full_download: self.full_download.clone(),
            downloaded_bytes: self.downloaded_bytes,
            missing_bytes: self.missing_bytes,
            // Nothing is missing from a pack on this computer.
            is_streaming: self.missing_bytes > 0,
            custom_pack: self.custom_pack.clone(),
            uses_online_pack: self.uses_online_pack,
            online_pack_version: self.online_pack_version(),
            is_installing: self.is_installing,
            content_revision: self.content_revision,
            downloads_revision: self.downloads_revision,
        }
    }
}

/// A new version is being installed until this is dropped.
struct Installation<'a> {
    model: &'a Arc<LibraryModel>,
    was_downloading: bool,
}

impl Drop for Installation<'_> {
    fn drop(&mut self) {
        self.model.change(|state| state.is_installing = false);
        if self.was_downloading {
            self.model.clone().start_full_download();
        }
    }
}

/// Dropped at the end of a download, whatever the reason is.
struct DownloadEnd {
    /// The download doesn't keep the model alive.
    model: Weak<LibraryModel>,
    result: FullDownload,
    download: Download,
}

impl Drop for DownloadEnd {
    fn drop(&mut self) {
        if let Some(model) = self.model.upgrade() {
            model.change(|state| {
                state.full_download = self.result.clone();
                state.download = None;
                state.read_downloads();
            });
        }
        self.download.ended.cancel();
    }
}

async fn download_all(content: Arc<LibraryContent>, mut end: DownloadEnd) {
    let Some(remote) = content.remote() else {
        return;
    };
    let model = end.model.clone();
    let report = throttled(move |value| {
        let Some(model) = model.upgrade() else {
            return;
        };
        model.change_if(|state| match &mut state.full_download {
            // The reports of parallel requests may come in another order.
            FullDownload::Running { progress } if value.received > progress.received => {
                *progress = value;
                Some(())
            }
            _ => None,
        });
    });
    let work = remote.download_all(&report);
    match end.download.pause.run_until_cancelled(work).await {
        // The user paused it, or the pack was closed.
        None | Some(Err(PackError::Cancelled)) => {}
        Some(Ok(())) => end.result = FullDownload::Idle,
        Some(Err(error)) => {
            end.result = FullDownload::Paused {
                message: Some(error.to_string()),
            }
        }
    }
}

/// Passes on the first and the last report and enough of those between them.
fn throttled(
    report: impl Fn(DownloadProgress) + Send + Sync,
) -> impl Fn(DownloadProgress) + Send + Sync {
    let last = Mutex::new(None::<Instant>);
    move |progress| {
        {
            let mut last = lock(&last);
            let is_early = last.is_some_and(|last| last.elapsed() < REPORT_INTERVAL);
            if is_early && progress.received < progress.total {
                return;
            }
            *last = Some(Instant::now());
        }
        report(progress);
    }
}

async fn read(source: Source) -> Result<Phase, PackError> {
    let content = match source {
        Source::Undecided => return Ok(Phase::Choosing),
        Source::Bundled(file) => read_file(Path::new(&file)).await?,
        Source::Custom(file) => {
            // The disk may be on a network that isn't connected, where this takes a long time.
            let path = Path::new(&file).to_owned();
            if !blocking(move || Ok(path.is_file())).await? {
                let name = name(Path::new(&file));
                return Ok(Phase::Failed(text!(
                    "“%@” was moved or deleted, or its disk is not connected.",
                    name
                )));
            }
            read_file(Path::new(&file)).await?
        }
        Source::Online(online) => LibraryContent::open(online.open().await?).await?,
    };
    Ok(Phase::Ready(content))
}

async fn read_file(path: &Path) -> Result<Arc<LibraryContent>, PackError> {
    LibraryContent::open(PackReader::open_file(path).await?).await
}

/// What the user calls a file.
fn name(path: &Path) -> String {
    let name = path.file_name().unwrap_or(path.as_os_str());
    name.to_string_lossy().into_owned()
}

fn release(content: Option<Arc<LibraryContent>>) {
    if let Some(content) = content {
        content.release();
    }
}

#[cfg(test)]
mod tests;
