use std::ops::Range;
use std::sync::OnceLock;
use std::sync::atomic::{AtomicUsize, Ordering};

use async_trait::async_trait;
use serde_json::json;

use super::*;
use crate::library::LibraryObserver;
use crate::practice::ManualClock;
use crate::testing::{Bucket, FixedSpace, MemoryPreferences, Settings, SlowFetcher, until};

const INSTALLED: &str = "2026.12.22";

type Answer = Result<String, PackError>;

/// Returns prepared responses by address, without the network.
struct Responses {
    github: Answer,
    latest: Answer,
    count: AtomicUsize,
}

#[async_trait]
impl HttpFetching for Responses {
    async fn fetch_range(
        &self,
        _: &str,
        _: Range<u64>,
        _: Option<u64>,
        _: &(dyn Fn(u64) + Send + Sync),
    ) -> Result<Vec<u8>, PackError> {
        Err(PackError::RangeNotSupported)
    }

    async fn fetch(&self, address: &str, _: u64) -> Result<Vec<u8>, PackError> {
        self.count.fetch_add(1, Ordering::SeqCst);
        let is_pack = address == "https://bucket.example.com/ielts/latest.json";
        let answer = if is_pack { &self.latest } else { &self.github };
        assert!(is_pack || address == AppRelease::endpoint("owner/repo"));
        answer.clone().map(String::into_bytes)
    }
}

/// Reads the state whenever it hears of a change.
#[derive(Default)]
struct Recorder {
    model: OnceLock<Weak<UpdateModel>>,
    states: Mutex<Vec<UpdateState>>,
}

impl UpdateObserver for Recorder {
    fn changed(&self) {
        // Apps don't do this here, but it shows that nothing is locked.
        if let Some(model) = self.model.get().and_then(Weak::upgrade) {
            lock(&self.states).push(model.state());
        }
    }
}

struct Fixture {
    responses: Arc<Responses>,
    connection: Arc<SlowFetcher>,
    preferences: Arc<MemoryPreferences>,
    clock: Arc<ManualClock>,
    /// The version of the online pack in use.
    installed: Arc<Mutex<Option<String>>>,
    recorder: Arc<Recorder>,
    model: Arc<UpdateModel>,
}

impl Fixture {
    fn new(github: Answer, latest: Answer) -> Self {
        Self::with_installer(github, latest, Installer::Windows)
    }

    fn with_installer(github: Answer, latest: Answer, installer: Installer) -> Self {
        let responses = Arc::new(Responses {
            github,
            latest,
            count: AtomicUsize::new(0),
        });
        let connection = Arc::new(SlowFetcher::new(responses.clone()));
        let packs = PackLibrary::with_fetcher(
            "https://bucket.example.com/ielts/".into(),
            "unused".into(),
            "1.9.0".into(),
            connection.clone(),
        );
        let preferences = Arc::new(MemoryPreferences::default());
        let clock = Arc::new(ManualClock::default());
        let installed = Arc::new(Mutex::new(Some(INSTALLED.into())));
        let recorder = Arc::new(Recorder::default());
        let model = Arc::new(UpdateModel {
            source: Source {
                app_version: "1.9.0".into(),
                repository: Some("owner/repo".into()),
                endpoint: Some(AppRelease::endpoint("owner/repo")),
                installer,
            },
            packs: Some(Arc::new(packs)),
            installed_pack: Box::new({
                let installed = installed.clone();
                move || lock(&installed).clone()
            }),
            fetcher: connection.clone(),
            preferences: preferences.clone(),
            observer: recorder.clone(),
            clock: clock.clone(),
            state: Mutex::default(),
        });
        assert!(recorder.model.set(Arc::downgrade(&model)).is_ok());
        Self {
            responses,
            connection,
            preferences,
            clock,
            installed,
            recorder,
            model,
        }
    }

    async fn check(&self) -> UpdateCheck {
        self.model.clone().check().await
    }

    fn requests(&self) -> usize {
        self.responses.count.load(Ordering::SeqCst)
    }
}

fn release(tag: &str) -> Answer {
    other_release(tag, "owner/repo", false, false)
}

fn other_release(tag: &str, repository: &str, draft: bool, prerelease: bool) -> Answer {
    let version = tag.trim_start_matches('v');
    let assets = [".dmg", "-Setup.exe"].map(|end| format!("IELTS-Expert-{version}{end}"));
    let offline = format!("IELTS-Expert-Offline-{version}.dmg");
    let assets = assets.into_iter().chain([offline]).map(|name| {
        let folder = format!("https://github.com/{repository}/releases/download/{tag}");
        let address = format!("{folder}/{name}");
        json!({"name": name, "size": 10, "browser_download_url": address})
    });
    let release = json!({
        "tag_name": tag, "body": "Release notes", "draft": draft, "prerelease": prerelease,
        "assets": assets.collect::<Vec<_>>(),
    });
    Ok(release.to_string())
}

fn pack(version: &str) -> Answer {
    pack_for(version, "1.0.0")
}

fn pack_for(version: &str, minimum_app_version: &str) -> Answer {
    let pack = json!({
        "packID": "p", "version": version, "file": format!("P-{version}.ieltspack"), "size": 10,
        "minimumAppVersion": minimum_app_version,
    });
    Ok(pack.to_string())
}

fn offline() -> Answer {
    Err(PackError::Network("offline".into()))
}

fn failed(message: impl Into<String>) -> UpdateCheck {
    UpdateCheck::Failed {
        message: message.into(),
    }
}

#[tokio::test]
async fn versions_are_compared_as_numbers() {
    let fixture = Fixture::new(release("v1.10.0"), pack(INSTALLED));
    assert_eq!(fixture.check().await, UpdateCheck::Found);
    let update = AppUpdate {
        version: "1.10.0".into(),
        notes: "Release notes".into(),
        installer:
            "https://github.com/owner/repo/releases/download/v1.10.0/IELTS-Expert-1.10.0-Setup.exe"
                .into(),
    };
    let expected = UpdateState {
        app_update: Some(update),
        ..UpdateState::default()
    };
    assert_eq!(fixture.model.state(), expected);

    let states = std::mem::take(&mut *lock(&fixture.recorder.states));
    assert!(states[0].is_checking);
    assert_eq!(
        states.last(),
        Some(&expected),
        "the last change was reported"
    );
    assert_eq!(fixture.model.revision(), states.len() as u64);
}

#[tokio::test]
async fn other_releases_are_no_update() {
    for (tag, draft, prerelease) in [
        ("v1.9.0", false, false),
        ("v1.8.5", false, false),
        ("1.9", false, false),
        ("v2.0", true, false),
        ("v2.0", false, true),
    ] {
        let release = other_release(tag, "owner/repo", draft, prerelease);
        let fixture = Fixture::new(release, pack(INSTALLED));
        assert_eq!(fixture.check().await, UpdateCheck::UpToDate, "{tag}");
        assert_eq!(fixture.model.state(), UpdateState::default());
    }
}

#[tokio::test]
async fn each_app_gets_its_own_installer() {
    let releases = "https://github.com/owner/repo/releases";
    for (installer, expected) in [
        (
            Installer::Windows,
            "download/v2.0.0/IELTS-Expert-2.0.0-Setup.exe",
        ),
        (Installer::Mac, "download/v2.0.0/IELTS-Expert-2.0.0.dmg"),
        (Installer::MacOffline, "tag/v2.0.0"),
    ] {
        let fixture = Fixture::with_installer(release("v2.0.0"), pack(INSTALLED), installer);
        fixture.check().await;
        let update = fixture.model.state().app_update.unwrap();
        assert_eq!(update.installer, format!("{releases}/{expected}"));
    }
}

#[tokio::test]
async fn an_installer_from_another_repository_is_rejected() {
    let release = other_release("v2.0.0", "someone/else", false, false);
    let fixture = Fixture::new(release, pack(INSTALLED));
    let message = "Version 2.0.0 is available, but no matching installer was found.";
    assert_eq!(fixture.check().await, failed(message));
    assert_eq!(fixture.model.state().app_update, None);
}

#[tokio::test]
async fn failures_are_explained() {
    let check = async |github| Fixture::new(github, pack(INSTALLED)).check().await;
    let none = check(Err(PackError::Http(404))).await;
    assert_eq!(none, UpdateCheck::UpToDate, "there is no release yet");
    for status in [403, 429] {
        assert_eq!(
            check(Err(PackError::Http(status))).await,
            failed("GitHub is limiting requests right now. Try again later.")
        );
    }
    assert_eq!(
        check(Ok("<html>".into())).await,
        failed("GitHub returned an unexpected response.")
    );
    let error = PackError::Network("offline".into());
    assert_eq!(check(offline()).await, failed(error.to_string()));

    let fixture = Fixture::new(release("v2.0.0"), offline());
    assert_eq!(fixture.check().await, failed(error.to_string()));
    assert!(fixture.model.state().app_update.is_some());
}

#[tokio::test]
async fn a_pack_update_survives_a_failure_of_github() {
    let fixture = Fixture::new(offline(), pack("2027.1.3"));
    assert!(matches!(fixture.check().await, UpdateCheck::Failed { .. }));
    let update = fixture.model.state().pack_update.unwrap();
    assert_eq!(update.release.version, "2027.1.3");
    assert!(!update.requires_app_update);
    fixture.model.pack_installed();
    assert_eq!(fixture.model.state().pack_update, None);
}

#[tokio::test]
async fn a_pack_may_require_a_newer_app() {
    let fixture = Fixture::new(release("v1.9.0"), pack_for("2027.1.3", "1.10"));
    assert_eq!(fixture.check().await, UpdateCheck::Found);
    let update = fixture.model.state().pack_update.unwrap();
    assert!(update.requires_app_update);
}

#[tokio::test]
async fn other_packs_have_no_updates() {
    let fixture = Fixture::new(release("v1.9.0"), pack("2027.1.3"));
    lock(&fixture.installed).take();
    assert_eq!(fixture.check().await, UpdateCheck::UpToDate);
    assert_eq!(fixture.requests(), 1);
}

#[tokio::test]
async fn a_skipped_version_stays_hidden_until_the_user_checks() {
    let fixture = Fixture::new(release("v2.0.0"), pack(INSTALLED));
    fixture.check().await;
    let update = || fixture.model.state().app_update;
    fixture.model.skip(update().unwrap().version);
    assert_eq!(update(), None);
    let saved = fixture.preferences.get().skipped_version;
    assert_eq!(saved.as_deref(), Some("2.0.0"));
    fixture.model.check_automatically().await;
    assert_eq!(update(), None);
    assert_eq!(fixture.requests(), 4);
    fixture.check().await;
    assert_eq!(update().unwrap().version, "2.0.0");
}

#[tokio::test]
async fn a_pack_update_is_only_offered_for_the_pack_still_in_use() {
    for changes_pack in [false, true] {
        let fixture = Fixture::new(release("v1.9.0"), pack("2027.1.3"));
        fixture.connection.hold();
        let checking = tokio::spawn(fixture.model.clone().check());
        until("the request", || fixture.connection.arrived() > 0).await;
        if changes_pack {
            lock(&fixture.installed).take();
        }
        fixture.connection.release();
        checking.await.unwrap();
        let version = fixture.model.state().pack_update;
        let version = version.map(|update| update.release.version);
        let expected = (!changes_pack).then_some("2027.1.3");
        assert_eq!(version.as_deref(), expected);
    }
}

#[tokio::test]
async fn only_one_check_runs_at_a_time() {
    let fixture = Fixture::new(release("v2.0.0"), pack(INSTALLED));
    fixture.connection.hold();
    let checking = tokio::spawn(fixture.model.clone().check());
    until("the request", || fixture.connection.arrived() > 0).await;
    assert!(fixture.model.state().is_checking);
    assert_eq!(fixture.check().await, UpdateCheck::UpToDate);
    assert!(fixture.model.state().is_checking);
    fixture.connection.release();
    assert_eq!(checking.await.unwrap(), UpdateCheck::Found);
    assert_eq!(fixture.requests(), 2);
    assert!(!fixture.model.state().is_checking);
}

/// Both models as an app creates them.
#[tokio::test]
async fn an_app_updates_its_pack_and_remembers_a_skipped_version() {
    struct Silent;
    impl LibraryObserver for Silent {
        fn changed(&self) {}
    }
    impl UpdateObserver for Silent {
        fn changed(&self) {}
    }

    let bucket = Bucket::new();
    bucket.publish_practice("1");
    std::fs::write(bucket.file("release.json"), release("v2.0.0").unwrap()).unwrap();
    let configuration = AppConfiguration {
        version: "1.9.0".into(),
        folder: bucket.downloads().to_string_lossy().into_owned(),
        repository: Some("owner/repo".into()),
        test_pack_address: Some(bucket.server.address()),
        test_release_address: Some(format!("{}/release.json", bucket.server.address())),
        ..AppConfiguration::default()
    };
    let preferences = Arc::new(MemoryPreferences::default());
    let launch = async || {
        let library = Arc::new(LibraryModel::new(
            configuration.clone(),
            bucket.fetcher.clone(),
            preferences.clone(),
            Arc::new(FixedSpace(None)),
            Arc::new(Silent),
        ));
        library.clone().open().await;
        let updates = Arc::new(UpdateModel::new(
            configuration.clone(),
            library.clone(),
            bucket.fetcher.clone(),
            preferences.clone(),
            Arc::new(Silent),
        ));
        (library, updates)
    };

    let (library, updates) = launch().await;
    library.clone().open_online_pack().await;
    bucket.publish_practice("2");
    assert_eq!(updates.clone().check().await, UpdateCheck::Found);
    let state = updates.state();
    updates.skip(state.app_update.unwrap().version);
    let update = state.pack_update.unwrap().release;
    assert_eq!(library.clone().install(update).await, Ok(true));
    updates.pack_installed();
    assert_eq!(updates.state(), UpdateState::default());
    library.close();

    let (library, updates) = launch().await;
    let version = library.state().online_pack_version;
    assert_eq!(version.as_deref(), Some("2"));
    updates.check_automatically().await;
    assert_eq!(updates.state(), UpdateState::default());
    assert_eq!(updates.clone().check().await, UpdateCheck::Found);
    assert!(updates.state().app_update.is_some());
}

#[tokio::test]
async fn automatic_checks_begin_at_once_and_end_with_the_model() {
    let fixture = Fixture::new(release("v2.0.0"), pack(INSTALLED));
    fixture.model.clone().start_automatic_checks();
    until("an update", || fixture.model.state().app_update.is_some()).await;
    let model = Arc::downgrade(&fixture.model);
    drop(fixture);
    until("the end", || model.strong_count() == 0).await;
}

#[tokio::test]
async fn automatic_checks_can_be_turned_off_and_stopped() {
    let fixture = Fixture::new(release("v2.0.0"), pack(INSTALLED));
    fixture
        .preferences
        .change(|settings| settings.ignores_updates = true);
    fixture.model.check_automatically().await;
    assert_eq!(fixture.requests(), 0);

    fixture
        .preferences
        .change(|settings| settings.ignores_updates = false);
    fixture.connection.hold();
    fixture.model.clone().start_automatic_checks();
    until("the request", || fixture.connection.arrived() > 0).await;
    fixture.model.stop_automatic_checks();
    until("the end", || !fixture.model.state().is_checking).await;
    fixture.connection.release();
    assert_eq!(fixture.model.state(), UpdateState::default());
    assert_eq!(fixture.requests(), 0);
}

#[tokio::test(start_paused = true)]
async fn checks_happen_every_day_unless_turned_off() {
    let fixture = Fixture::new(release("v2.0.0"), pack(INSTALLED));
    let ignore = |ignores| {
        let change = |settings: &mut Settings| settings.ignores_updates = ignores;
        fixture.preferences.change(change);
    };
    ignore(true);
    let model = Arc::downgrade(&fixture.model);
    let checks = tokio::spawn(UpdateModel::check_every_day(model));
    let wait = || tokio::time::sleep(PATIENCE * 2);
    wait().await;
    assert_eq!(fixture.requests(), 0);
    ignore(false);
    wait().await;
    assert_eq!(fixture.requests(), 0);
    fixture.clock.advance(86_401.0);
    wait().await;
    assert!(fixture.model.state().app_update.is_some());
    assert_eq!(fixture.requests(), 2);
    fixture.clock.advance(80_000.0);
    wait().await;
    assert_eq!(fixture.requests(), 2);
    checks.abort();
}

/// Timers stand still while the computer sleeps, so the time of the clock counts as well.
#[tokio::test(start_paused = true)]
async fn the_next_check_comes_after_a_day() {
    /// The clock of a computer that has slept: time has passed, but the program hasn't noticed.
    struct Slept(Arc<ManualClock>);
    impl Clock for Slept {
        fn elapsed(&self) -> f64 {
            0.0
        }
        fn now(&self) -> std::time::SystemTime {
            self.0.now()
        }
    }
    /// Somebody set the clock back.
    struct SetBack(Arc<ManualClock>);
    impl Clock for SetBack {
        fn elapsed(&self) -> f64 {
            self.0.elapsed()
        }
        fn now(&self) -> std::time::SystemTime {
            std::time::SystemTime::UNIX_EPOCH
        }
    }

    let manual = Arc::new(ManualClock::default());
    let clocks: [Arc<dyn Clock>; 3] = [
        manual.clone(),
        Arc::new(Slept(manual.clone())),
        Arc::new(SetBack(manual.clone())),
    ];
    for clock in clocks {
        let waiting = tokio::spawn(async move { wait_for_a_day(&*clock).await });
        tokio::time::sleep(PATIENCE * 3).await;
        manual.advance(86_300.0);
        tokio::time::sleep(PATIENCE * 3).await;
        assert!(!waiting.is_finished());
        manual.advance(101.0);
        waiting.await.unwrap();
    }
}
