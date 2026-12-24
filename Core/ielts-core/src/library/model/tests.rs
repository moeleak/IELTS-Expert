//! Which question pack each edition opens, what the user can change, and what happens when several things are wanted at the same time.

use std::fs;
use std::future::ready;
use std::pin::pin;
use std::sync::OnceLock;

use futures_util::poll;
use tempfile::TempDir;

use super::*;
use crate::testing::{
    Bucket, Fault, FixedSpace, MemoryPreferences, PACK_ID, SlowFetcher, file_names, open_files,
    until, write_practice_pack,
};

/// Files on this computer and the settings of the app.
struct Files {
    directory: TempDir,
    preferences: Arc<MemoryPreferences>,
}

/// Keeps every state that the app was told about.
#[derive(Default)]
struct Recorder {
    model: OnceLock<Weak<LibraryModel>>,
    states: Mutex<Vec<LibraryState>>,
}

impl LibraryObserver for Recorder {
    fn changed(&self) {
        // Apps don't do this here, but it shows that nothing is locked.
        if let Some(model) = self.model.get().and_then(Weak::upgrade) {
            lock(&self.states).push(model.state());
        }
    }
}

impl Recorder {
    fn take(&self) -> Vec<LibraryState> {
        mem::take(&mut lock(&self.states))
    }
}

impl Files {
    fn new() -> Self {
        Self {
            directory: tempfile::tempdir().unwrap(),
            preferences: Arc::default(),
        }
    }

    fn path(&self, name: &str) -> String {
        let path = self.directory.path().join(name);
        path.to_str().unwrap().into()
    }

    /// A question pack whose id is its name.
    fn pack(&self, name: &str) -> String {
        write_practice_pack(Path::new(&self.path(name)), name, "1");
        self.path(name)
    }

    fn model(&self, bundled: Option<&str>, online: Option<PackLibrary>) -> Arc<LibraryModel> {
        self.recorded(bundled, online, None).0
    }

    fn recorded(
        &self,
        bundled: Option<&str>,
        online: Option<PackLibrary>,
        free: Option<u64>,
    ) -> (Arc<LibraryModel>, Arc<Recorder>) {
        let recorder = Arc::new(Recorder::default());
        let model = Arc::new(LibraryModel::with_library(
            bundled.map(String::from),
            online.map(Arc::new),
            self.preferences.clone(),
            Arc::new(FixedSpace(free)),
            recorder.clone(),
        ));
        assert!(recorder.model.set(Arc::downgrade(&model)).is_ok());
        (model, recorder)
    }

    /// The online pack without a network.
    fn offline(&self) -> Option<PackLibrary> {
        let connection = SlowFetcher::new(Bucket::fetcher());
        connection.break_down();
        Some(PackLibrary::new(
            "https://bucket.example.com/".into(),
            self.path("Packs").into(),
            "1.0.0".into(),
            Arc::new(connection),
        ))
    }
}

/// The online pack with a connection that the test controls.
struct Online {
    files: Files,
    bucket: Bucket,
    connection: Arc<SlowFetcher>,
    model: Arc<LibraryModel>,
    recorder: Arc<Recorder>,
}

impl Online {
    fn new() -> Self {
        Self::with_space(None)
    }

    fn with_space(free: Option<u64>) -> Self {
        let (files, bucket) = (Files::new(), Bucket::new());
        bucket.publish_practice("1");
        let connection = Arc::new(SlowFetcher::new(bucket.fetcher.clone()));
        let library = bucket.library_with(connection.clone());
        let (model, recorder) = files.recorded(None, Some(library), free);
        Self {
            files,
            bucket,
            connection,
            model,
            recorder,
        }
    }

    fn model(&self) -> Arc<LibraryModel> {
        self.model.clone()
    }

    async fn publish(&self, version: &str) -> PackRelease {
        self.bucket.publish_practice(version);
        let online = self.model.online().unwrap();
        online.latest_release().await.unwrap()
    }

    async fn stopped(&self) -> FullDownload {
        until("the end of the download", || {
            lock(&self.model.state).download.is_none()
        })
        .await;
        self.model.state().full_download
    }
}

fn pack_id(model: &LibraryModel) -> Option<String> {
    model.content().map(|content| content.pack_id())
}

fn units(model: &LibraryModel) -> usize {
    lock(&model.state).downloaded_units.len()
}

/// The unit can be read from the pack that is open.
async fn assert_readable(model: &LibraryModel) {
    let content = model.content().unwrap();
    let unit = content.reader().exam("r1").await.unwrap();
    assert_eq!(unit.questions().count(), 2);
}

fn is_running(download: &FullDownload) -> bool {
    matches!(download, FullDownload::Running { .. })
}

// MARK: Choosing

#[tokio::test]
async fn the_offline_edition_always_uses_its_own_pack() {
    let files = Files::new();
    let (bundled, other) = (
        files.pack("bundled.ieltspack"),
        files.pack("other.ieltspack"),
    );
    // Chosen earlier in the standard edition, which shares the settings.
    let standard = files.model(None, None);
    assert_eq!(standard.open_custom_pack(other.clone()).await, None);

    let model = files.model(Some(&bundled), files.offline());
    assert!(!model.can_choose_pack() && !model.has_online_pack());
    assert_eq!(model.state().custom_pack, None);
    model.clone().open().await;
    assert_eq!(pack_id(&model).as_deref(), Some("bundled.ieltspack"));
    assert!(
        model
            .clone()
            .open_custom_pack(other.clone())
            .await
            .is_some()
    );
    assert_eq!(pack_id(&model).as_deref(), Some("bundled.ieltspack"));
    model.clone().open_online_pack().await;
    model.clone().clear_downloads().await;
    assert_eq!(pack_id(&model).as_deref(), Some("bundled.ieltspack"));
    assert_eq!(files.preferences.get().custom_pack, Some(other));
}

#[tokio::test]
async fn the_standard_edition_asks_first_and_remembers_the_file() {
    let files = Files::new();
    let file = files.pack("mine.ieltspack");
    let model = files.model(None, files.offline());
    assert_eq!(model.state().phase, LibraryPhase::Opening);
    assert!(model.can_choose_pack() && model.has_online_pack());
    model.clone().open().await;
    assert_eq!(model.state().phase, LibraryPhase::Choosing);
    assert_eq!(model.clone().open_custom_pack(file.clone()).await, None);
    assert_eq!(pack_id(&model).as_deref(), Some("mine.ieltspack"));
    let state = model.state();
    assert_eq!(state.phase, LibraryPhase::Ready);
    assert_eq!(
        (state.online_pack_version, state.is_streaming),
        (None, false)
    );

    let relaunched = files.model(None, files.offline());
    assert_eq!(relaunched.state().custom_pack, Some(file));
    relaunched.clone().open().await;
    assert_eq!(pack_id(&relaunched).as_deref(), Some("mine.ieltspack"));
}

#[tokio::test]
async fn a_missing_file_is_reported_instead_of_using_another_pack() {
    let files = Files::new();
    let file = files.pack("mine.ieltspack");
    let model = files.model(None, files.offline());
    model.clone().open_custom_pack(file.clone()).await;
    // The app doesn't prevent the user from moving the file, even while it is open.
    fs::rename(&file, files.path("elsewhere")).unwrap();
    model.clone().open().await;
    let LibraryPhase::Failed { message } = model.state().phase else {
        panic!(
            "the file is gone, but the phase is {:?}",
            model.state().phase
        );
    };
    assert!(message.contains("mine.ieltspack"), "{message}");
    assert!(model.content().is_none());

    fs::rename(files.path("elsewhere"), &file).unwrap();
    model.clone().open().await;
    assert_readable(&model).await;
}

#[tokio::test]
async fn a_damaged_file_does_not_replace_the_one_in_use() {
    let files = Files::new();
    let file = files.pack("mine.ieltspack");
    let text = "This is not a question pack, but it is long enough to have a header if it were one. It has more than 64 bytes.";
    fs::write(files.path("text.ieltspack"), text).unwrap();
    let model = files.model(None, files.offline());
    model.clone().open_custom_pack(file.clone()).await;
    for other in ["text.ieltspack", "missing.ieltspack"] {
        let message = model.clone().open_custom_pack(files.path(other)).await;
        assert!(message.unwrap().contains(other));
    }
    assert_eq!(pack_id(&model).as_deref(), Some("mine.ieltspack"));
    assert_eq!(model.state().custom_pack.as_ref(), Some(&file));
    assert_eq!(files.preferences.get().custom_pack, Some(file));
    assert_readable(&model).await;
}

#[tokio::test]
async fn choosing_the_online_pack_is_remembered_and_can_be_changed() {
    let files = Files::new();
    let file = files.pack("mine.ieltspack");
    let model = files.model(None, files.offline());
    model.clone().open_custom_pack(file.clone()).await;
    model.clone().open_online_pack().await;
    // There is no network, but the choice stays, so that trying again uses the online pack.
    let state = model.state();
    assert!(matches!(state.phase, LibraryPhase::Failed { .. }));
    assert!(state.uses_online_pack && state.custom_pack.is_none());
    let relaunched = || files.model(None, files.offline()).state();
    assert!(relaunched().uses_online_pack);

    model.clone().open_custom_pack(file).await;
    assert!(!model.state().uses_online_pack);
    assert_eq!(pack_id(&model).as_deref(), Some("mine.ieltspack"));
    assert!(!relaunched().uses_online_pack);
}

#[tokio::test]
async fn without_a_bucket_only_files_can_be_opened() {
    let files = Files::new();
    let model = files.model(None, None);
    model.clone().open_online_pack().await;
    model.clone().open().await;
    model.clone().start_full_download();
    assert_eq!(model.state().phase, LibraryPhase::Choosing);
    assert_eq!(model.state().full_download, FullDownload::Idle);
}

/// A file named on the command line is relative to the folder of the console.
#[tokio::test]
async fn a_chosen_file_is_found_from_another_folder() {
    let files = Files::new();
    let file = files.pack("mine.ieltspack");
    let model = files.model(None, files.offline());
    let here = std::env::current_dir().unwrap();
    let up: std::path::PathBuf = here.components().skip(1).map(|_| "..").collect();
    let relative = up.join(
        Path::new(&file)
            .strip_prefix("/")
            .unwrap_or(Path::new(&file)),
    );
    let relative = relative.to_str().unwrap().to_owned();
    assert_eq!(model.clone().open_custom_pack(relative).await, None);
    let saved = files.preferences.get().custom_pack.unwrap();
    assert!(Path::new(&saved).is_absolute());
    assert_eq!(
        fs::canonicalize(saved).unwrap(),
        fs::canonicalize(file).unwrap()
    );
}

// MARK: Online

#[tokio::test]
async fn the_online_pack_downloads_what_is_needed_and_then_everything() {
    let online = Online::new();
    let model = &online.model;
    online.model().open_online_pack().await;
    let state = model.state();
    assert_eq!(pack_id(model).as_deref(), Some(PACK_ID));
    assert_eq!(state.online_pack_version.as_deref(), Some("1"));
    assert!(state.is_streaming);
    assert_eq!(units(model), 0);

    let paths = model.content().unwrap().paths("l1");
    online.model().prepare(paths, None, None).await.unwrap();
    assert_eq!(*lock(&model.state).downloaded_units, ["l1".into()].into());
    let prepared = model.state();
    assert!(prepared.missing_bytes > 0 && prepared.missing_bytes < state.missing_bytes);
    assert!(prepared.downloaded_bytes > state.downloaded_bytes);
    assert_ne!(prepared.downloads_revision, state.downloads_revision);

    // What is on this computer is known as soon as the pack is shown, because the list is created at once.
    online.recorder.take();
    online.model().open().await;
    online.model().clear_downloads().await;
    let shown = online.recorder.take().into_iter();
    let shown: Vec<_> = shown
        .filter(|state| state.phase == LibraryPhase::Ready)
        .map(|state| (state.is_streaming, state.downloaded_bytes))
        .collect();
    let bytes = (prepared.downloaded_bytes, state.downloaded_bytes);
    assert_eq!(shown, [(true, bytes.0), (true, bytes.1)]);
    assert_eq!(units(model), 0);

    online.model().start_full_download();
    assert_eq!(online.stopped().await, FullDownload::Idle);
    let progress: Vec<_> = online.recorder.take();
    assert!(is_running(&progress[0].full_download));
    let state = model.state();
    assert_eq!((state.missing_bytes, state.is_streaming), (0, false));
    assert_eq!(units(model), 4);

    // Everything is on this computer now, so the pack opens without a network.
    model.close();
    online.connection.break_down();
    let library = online.bucket.library_with(online.connection.clone());
    let offline = online.files.model(None, Some(library));
    offline.clone().open().await;
    assert_eq!(pack_id(&offline).as_deref(), Some(PACK_ID));
}

#[tokio::test]
async fn a_new_version_replaces_the_old_one_while_it_is_open() {
    let online = Online::new();
    online.model().open_online_pack().await;
    let release = online.publish("2").await;
    assert_eq!(online.model().install(release).await, Ok(true));
    let version = || online.model.state().online_pack_version;
    assert_eq!(version().as_deref(), Some("2"));
    let files = online.bucket.downloaded_files();
    assert!(
        !files.iter().any(|file| file.contains("pack-1")),
        "{files:?}"
    );

    online.model().clear_downloads().await;
    assert_eq!(version().as_deref(), Some("2"));
    assert_eq!(units(&online.model), 0);
}

#[tokio::test]
async fn an_exercise_goes_on_while_the_old_version_is_replaced() {
    let online = Online::new();
    online.model().open_online_pack().await;
    let old = online.model.content().unwrap();
    let exercise = old.lease();
    let release = online.publish("2").await;
    assert_eq!(online.model().install(release).await, Ok(true));
    let version = online.model.state().online_pack_version;
    assert_eq!(version.as_deref(), Some("2"));
    assert_eq!(old.reader().exam("r1").await.unwrap().id, "r1");
    drop(exercise);
    let result = old.reader().exam("r1").await;
    assert_eq!(result, Err(PackError::Cancelled));
    assert_readable(&online.model).await;
}

#[tokio::test]
async fn a_failed_update_keeps_the_version_in_use() {
    let online = Online::new();
    online.model().open_online_pack().await;
    let release = online.publish("2").await;
    fs::remove_file(online.bucket.file("pack-2.ieltspack")).unwrap();
    let result = online.model().install(release).await;
    assert_eq!(result, Err(PackError::Http(404)));
    let state = online.model.state();
    assert_eq!(state.online_pack_version.as_deref(), Some("1"));
    assert!(!state.is_installing);
    assert_readable(&online.model).await;
}

/// It would take the place of the request that opens the pack, and nothing would be open after a failure.
#[tokio::test]
async fn an_update_needs_a_version_in_use() {
    let online = Online::new();
    online.model().open_online_pack().await;
    let release = online.publish("2").await;
    fs::remove_file(online.bucket.file("pack-2.ieltspack")).unwrap();
    online.bucket.publish_practice("1");
    online.connection.hold();
    let clearing = tokio::spawn(online.model().clear_downloads());
    until("the request", || online.connection.arrived() > 0).await;
    let installing = tokio::spawn(online.model().install(release));
    tokio::time::sleep(Duration::from_millis(20)).await;
    online.connection.release();
    assert_eq!(installing.await.unwrap(), Ok(false));
    clearing.await.unwrap();
    let version = online.model.state().online_pack_version;
    assert_eq!(version.as_deref(), Some("1"));
    assert_readable(&online.model).await;
}

#[tokio::test]
async fn a_file_opened_during_a_slow_connection_stays() {
    for is_working in [true, false] {
        let online = Online::new();
        online.connection.hold();
        let connecting = tokio::spawn(online.model().open_online_pack());
        until("the request", || online.connection.arrived() > 0).await;
        let file = online.files.pack("mine.ieltspack");
        assert_eq!(online.model().open_custom_pack(file).await, None);
        if is_working {
            online.connection.release();
        } else {
            online.connection.break_down();
        }
        connecting.await.unwrap();
        assert_eq!(pack_id(&online.model).as_deref(), Some("mine.ieltspack"));
        assert!(!online.model.state().uses_online_pack);
        assert_readable(&online.model).await;
    }
}

#[tokio::test]
async fn choosing_a_file_cancels_an_update() {
    let online = Online::new();
    online.model().open_online_pack().await;
    let state = online.model.state();
    assert_eq!(state.online_pack_version.as_deref(), Some("1"), "{state:?}");
    let release = online.publish("2").await;
    online.connection.hold();
    let installing = tokio::spawn(online.model().install(release.clone()));
    until("the request", || online.connection.arrived() > 0).await;
    assert!(online.model.state().is_installing);
    assert_eq!(online.model().install(release).await, Ok(false));
    let file = online.files.pack("mine.ieltspack");
    online.model().open_custom_pack(file).await;
    online.connection.release();
    assert_eq!(installing.await.unwrap(), Ok(false));
    assert_eq!(pack_id(&online.model).as_deref(), Some("mine.ieltspack"));
    assert!(!online.model.state().is_installing);
    online.model().open_online_pack().await;
    let state = online.model.state();
    assert_eq!(state.online_pack_version.as_deref(), Some("1"), "{state:?}");
}

/// When all steps are quick, the update could go on to its end although nobody wants it any more.
#[tokio::test]
async fn a_cancelled_update_changes_nothing_afterwards() {
    for steps in 0.. {
        let online = Online::new();
        online.model().open_online_pack().await;
        let release = online.publish("2").await;
        let packs = online.model.online().unwrap();
        let mut installing = pin!(online.model.install_release(&release));
        for _ in 0..steps {
            if poll!(&mut installing).is_ready() {
                return;
            }
            // The next step is ready then.
            tokio::time::sleep(Duration::from_millis(5)).await;
        }
        let active = packs.active_release().await;
        online.model.begin();
        let _ = poll!(&mut installing);
        assert_eq!(packs.active_release().await, active, "after {steps} steps");
    }
}

#[tokio::test]
async fn the_full_download_goes_on_with_the_new_version() {
    let online = Online::new();
    online.model().open_online_pack().await;
    let release = online.publish("2").await;
    online.connection.hold();
    online.model().start_full_download();
    until("the requests", || online.connection.arrived() > 0).await;
    assert!(is_running(&online.model.state().full_download));
    let installing = tokio::spawn(online.model().install(release));
    assert!(!is_running(&online.stopped().await));
    // The rest of the old version isn't needed any more.
    online.model().start_full_download();
    let state = online.model.state();
    assert!(!is_running(&state.full_download));
    assert_eq!(state.online_pack_version.as_deref(), Some("1"));
    assert!(state.is_installing);
    online.connection.release();
    assert_eq!(installing.await.unwrap(), Ok(true));
    assert_eq!(online.stopped().await, FullDownload::Idle);
    let state = online.model.state();
    assert_eq!(state.online_pack_version.as_deref(), Some("2"));
    assert_eq!(state.missing_bytes, 0);
    assert_eq!(units(&online.model), 4);
}

#[tokio::test]
async fn changes_of_the_source_are_reported() {
    let online = Online::new();
    online.model().open_online_pack().await;
    let seen = || {
        let mut states = online.recorder.take();
        let versions = states
            .iter()
            .map(|state| state.online_pack_version.as_deref());
        assert!(versions.flatten().all(|version| version == "1"));
        let state = states.pop().unwrap();
        assert_eq!(state, online.model.state(), "the last change was reported");
        let version = state.online_pack_version;
        (state.custom_pack, state.uses_online_pack, version)
    };
    let file = online.files.path("mine.ieltspack");
    write_practice_pack(Path::new(&file), "mine", "7");
    let revision = online.model.revision();
    online.model().open_custom_pack(file.clone()).await;
    assert_eq!(seen(), (Some(file), false, None));
    assert!(online.model.revision() > revision);
    online.model().open_online_pack().await;
    assert_eq!(seen(), (None, true, Some("1".into())));
}

#[tokio::test]
async fn the_full_download_needs_enough_space() {
    let online = Online::with_space(Some(100 << 20));
    online.model().open_online_pack().await;
    online.connection.hold();
    online.model().start_full_download();
    let FullDownload::Paused { message } = online.model.state().full_download else {
        panic!("there is not enough space");
    };
    let sizes = [online.model.state().missing_bytes, 100 << 20];
    for size in sizes.map(|bytes| file_size(bytes as i64)) {
        assert!(message.as_ref().unwrap().contains(&size));
    }
    assert_eq!(online.connection.arrived(), 0);
}

#[tokio::test]
async fn a_paused_download_goes_on() {
    let online = Online::new();
    online.model().open_online_pack().await;
    online.connection.hold();
    online.model().start_full_download();
    until("the requests", || online.connection.arrived() > 0).await;
    online.model.pause_full_download();
    let paused = FullDownload::Paused { message: None };
    assert_eq!(online.stopped().await, paused);
    // Nobody can pause it twice.
    online.model.pause_full_download();

    online.connection.break_down();
    online.model().start_full_download();
    let FullDownload::Paused { message } = online.stopped().await else {
        panic!("there is no connection");
    };
    let error = PackError::Network("timed out".into());
    assert_eq!(message, Some(error.to_string()));

    online.connection.release();
    online.model().start_full_download();
    online.model().start_full_download();
    assert_eq!(online.stopped().await, FullDownload::Idle);
    assert_eq!(online.model.state().missing_bytes, 0);
}

#[tokio::test]
async fn preparing_reports_its_progress_and_can_be_cancelled() {
    #[derive(Default)]
    struct Reports(Mutex<Vec<(u64, u64)>>);
    impl ProgressObserver for Reports {
        fn progress(&self, received: u64, total: u64) {
            lock(&self.0).push((received, total));
        }
    }

    let online = Online::new();
    online.model().open_online_pack().await;
    let paths = online.model.content().unwrap().paths("l1");
    let reports = Arc::new(Reports::default());
    let prepared = online
        .model()
        .prepare(paths, Some(reports.clone()), None)
        .await;
    prepared.unwrap();
    let reports = mem::take(&mut *lock(&reports.0));
    let total = reports[0].1;
    assert_eq!(reports[0], (0, total));
    assert_eq!(*reports.last().unwrap(), (total, total));

    online.connection.hold();
    let cancellation = Arc::new(Cancellation::new());
    let paths = online.model.content().unwrap().paths("l2");
    let waiting = online
        .model()
        .prepare(paths, None, Some(cancellation.clone()));
    let waiting = tokio::spawn(waiting);
    until("the request", || online.connection.arrived() > 0).await;
    cancellation.cancel();
    assert_eq!(waiting.await.unwrap(), Err(PackError::Cancelled));

    let missing = online.model().prepare(vec!["missing".into()], None, None);
    let error = PackError::EntryNotFound("missing".into());
    assert_eq!(missing.await, Err(error));
}

#[tokio::test]
async fn preparing_ends_with_the_pack_that_was_open_at_the_start() {
    let online = Online::new();
    online.model().open_online_pack().await;
    let paths = online.model.content().unwrap().paths("l1");
    online.connection.hold();
    let mut preparing = pin!(online.model().prepare(paths, None, None));
    // Starts the call and goes on at once.
    tokio::select! {
        biased;
        result = &mut preparing => panic!("{result:?}"),
        () = ready(()) => {}
    }
    online.model.close();
    assert_eq!(preparing.await, Err(PackError::Cancelled));
}

#[test]
fn reports_that_come_too_fast_are_left_out() {
    let reports = Mutex::new(Vec::new());
    let report = throttled(|progress| lock(&reports).push(progress.received));
    let total = 1000;
    for received in 0..=total {
        report(DownloadProgress { received, total });
    }
    let reports = mem::take(&mut *lock(&reports));
    assert_eq!((reports[0], *reports.last().unwrap()), (0, total));
    assert!(reports.len() < 100);
}

// MARK: At the same time

/// The last wish wins, whatever the others are doing at that moment.
#[tokio::test(flavor = "multi_thread", worker_threads = 4)]
async fn requests_at_the_same_time_end_with_one_pack() {
    let online = Online::new();
    let (first, second) = (
        online.files.pack("first.ieltspack"),
        online.files.pack("second.ieltspack"),
    );
    online.model().open_online_pack().await;
    let release = online.publish("2").await;
    for round in 0..40 {
        let pause = async move |step: u64| {
            tokio::time::sleep(Duration::from_micros((round * step * 97) % 4000)).await;
        };
        let model = || online.model();
        tokio::join!(
            async {
                pause(1).await;
                model().open_custom_pack(first.clone()).await;
            },
            async {
                pause(2).await;
                model().open_online_pack().await;
            },
            async {
                pause(3).await;
                model().start_full_download();
                let _ = model().install(release.clone()).await;
            },
            async {
                pause(5).await;
                model().clear_downloads().await;
            },
            async {
                pause(7).await;
                model().open_custom_pack(second.clone()).await;
                model().pause_full_download();
            },
        );
        let state = online.model.state();
        assert_eq!(state.phase, LibraryPhase::Ready, "round {round}");
        assert!(!state.is_installing);
        let settings = online.files.preferences.get();
        assert_eq!(settings.custom_pack, state.custom_pack);
        assert_eq!(settings.uses_online_pack, state.uses_online_pack);
        let expected = match &state.custom_pack {
            Some(file) => name(Path::new(file)),
            None => PACK_ID.into(),
        };
        assert_eq!(pack_id(&online.model), Some(expected));
        assert_readable(&online.model).await;
        // The packs that were not shown are closed.
        until("closed files", || {
            open_files(online.files.directory.path())
                == usize::from(!state.uses_online_pack && cfg!(target_os = "linux"))
        })
        .await;
    }
}

#[tokio::test]
async fn the_request_that_came_later_wins() {
    let online = Online::new();
    online.model().open_online_pack().await;
    online.connection.hold();
    let clearing = tokio::spawn(online.model().clear_downloads());
    until("the request", || online.connection.arrived() > 0).await;
    let opening = tokio::spawn(online.model().open());
    until("the next request", || online.connection.arrived() > 1).await;
    clearing.await.unwrap();
    // The one that was cancelled leaves the state alone.
    assert_eq!(online.model.state().phase, LibraryPhase::Opening);
    online.connection.release();
    opening.await.unwrap();
    assert_readable(&online.model).await;
}

#[tokio::test]
async fn nothing_happens_after_the_end() {
    let online = Online::new();
    online.model().open_online_pack().await;
    let content = online.model.content().unwrap();
    online.connection.hold();
    online.model().start_full_download();
    until("the requests", || online.connection.arrived() > 0).await;
    online.model.close();
    assert_eq!(content.reader().exam("r1").await, Err(PackError::Cancelled));
    until("closed files", || {
        open_files(&online.bucket.downloads()) == 0
    })
    .await;

    online.connection.release();
    let file = online.files.pack("mine.ieltspack");
    let release = online.publish("2").await;
    online.model.close();
    online.model().open().await;
    online.model().open_online_pack().await;
    assert_eq!(online.model().open_custom_pack(file).await, None);
    assert_eq!(online.model().install(release).await, Ok(false));
    online.model().clear_downloads().await;
    online.model().start_full_download();
    online
        .model()
        .prepare(vec!["x".into()], None, None)
        .await
        .unwrap();
    assert!(online.model.content().is_none());
    assert_eq!(online.model.state().phase, LibraryPhase::Opening);
    assert!(online.files.preferences.get().uses_online_pack);
}

#[tokio::test]
async fn a_download_does_not_keep_the_model() {
    let online = Online::new();
    online.model().open_online_pack().await;
    online.bucket.server.fail(Fault::Stall);
    online.model().start_full_download();
    let Online { model, bucket, .. } = online;
    drop(model);
    until("closed files", || open_files(&bucket.downloads()) == 0).await;
    let left = [
        "active.json",
        "pack-1.ieltspack.have",
        "pack-1.ieltspack.partial",
    ];
    assert_eq!(file_names(&bucket.downloads()), left);
}
