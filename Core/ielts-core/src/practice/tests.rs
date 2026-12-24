//! Exercises with real packs, records in the memory, a clock that only moves when a test says so, and outputs that make no sound.

mod audio_player;
mod exam_run;
mod exam_session;
mod intensive_run;
mod mock_exam;
mod opening;
mod spelling_run;
mod threads;
mod writing_run;

use std::sync::{Arc, Mutex, Weak};

use tempfile::TempDir;

use super::*;
use crate::Num;
use crate::ffi::lock;
use crate::format::PackReader;
use crate::library::LibraryContent;
use crate::model::Subject;
use crate::storage::{Attempt, RecordDatabase, RecordStore};
use crate::testing::{PACK_ID, SilentAudio, write_practice_pack};

/// What an app calls again and again while an exercise is open.
trait Ticking: Send + Sync {
    fn tick(&self);
    fn player(&self) -> Option<Arc<AudioPlayer>>;
}

impl Ticking for ExamRun {
    fn tick(&self) {
        self.tick();
    }

    fn player(&self) -> Option<Arc<AudioPlayer>> {
        self.audio()
    }
}

impl Ticking for WritingRun {
    fn tick(&self) {
        self.tick();
    }

    fn player(&self) -> Option<Arc<AudioPlayer>> {
        None
    }
}

impl Ticking for IntensiveRun {
    fn tick(&self) {}

    fn player(&self) -> Option<Arc<AudioPlayer>> {
        Some(self.audio())
    }
}

/// Lets time pass as in an app.
#[derive(Default)]
struct Stage {
    clock: Arc<ManualClock>,
    sounds: Arc<SilentAudio>,
    runs: Mutex<Vec<Weak<dyn Ticking>>>,
    /// Milliseconds since the start.
    time: Mutex<u64>,
}

impl Stage {
    fn new() -> Self {
        let clock = Arc::new(ManualClock::default());
        Self {
            sounds: Arc::new(SilentAudio::new(clock.clone())),
            clock,
            ..Self::default()
        }
    }

    fn watch<T: Ticking + 'static>(&self, run: Arc<T>) -> Arc<T> {
        let weak = Arc::downgrade(&run);
        lock(&self.runs).push(weak);
        run
    }

    fn runs(&self) -> Vec<Arc<dyn Ticking>> {
        lock(&self.runs).iter().filter_map(Weak::upgrade).collect()
    }

    /// Players are asked every 10 milliseconds while they play, and exercises every full second.
    fn advance(&self, seconds: f64) {
        let mut time = lock(&self.time);
        let target = *time + (seconds * 1000.0).round() as u64;
        self.sounds.deliver();
        while *time < target {
            let is_playing = self
                .sounds
                .outputs()
                .iter()
                .any(|output| output.is_playing());
            let step = if is_playing { 10 } else { 1000 };
            let next = ((*time / step + 1) * step).min(target);
            self.clock.advance((next - *time) as f64 / 1000.0);
            *time = next;
            self.sounds.deliver();
            for run in self.runs() {
                if let Some(player) = run.player() {
                    player.tick();
                }
                if next.is_multiple_of(1000) {
                    run.tick();
                }
            }
        }
        self.sounds.deliver();
    }

    /// The computer slept: time passed, and everything is called only once.
    fn jump(&self, seconds: f64) {
        *lock(&self.time) += (seconds * 1000.0).round() as u64;
        self.clock.advance(seconds);
        for run in self.runs() {
            run.tick();
        }
        self.sounds.deliver();
    }
}

/// An open pack with everything that an exercise needs.
struct Fixture {
    stage: Stage,
    content: Arc<LibraryContent>,
    store: Arc<RecordStore>,
    database: Arc<RecordDatabase>,
    context: Arc<PracticeContext>,
    directory: TempDir,
}

impl Fixture {
    async fn new() -> Self {
        let directory = TempDir::new().unwrap();
        let file = directory.path().join("pack.ieltspack");
        write_practice_pack(&file, PACK_ID, "1");
        let reader = PackReader::open_file(file).await.unwrap();
        let content = LibraryContent::open(reader).await.unwrap();
        let stage = Stage::new();
        let database = Arc::new(RecordDatabase::new(":memory:".into()).unwrap());
        let store = RecordStore::with_clock(database.clone(), PACK_ID.into(), stage.clock.clone());
        let store = Arc::new(store);
        let clock = stage.clock.clone();
        let context = PracticeContext::with_clock(content.clone(), store.clone(), clock);
        Self {
            stage,
            content,
            store,
            database,
            context: Arc::new(context),
            directory,
        }
    }

    fn sounds(&self) -> Arc<SilentAudio> {
        self.stage.sounds.clone()
    }

    fn advance(&self, seconds: f64) {
        self.stage.advance(seconds);
    }

    async fn exercise(&self, unit: &str) -> Arc<ExamRun> {
        let run = self
            .context
            .clone()
            .exercise(unit.into(), self.sounds(), None);
        self.stage.watch(run.await.unwrap())
    }

    async fn practice(&self, unit: &str) -> Arc<ExamRun> {
        let run = self
            .context
            .clone()
            .practice(unit.into(), self.sounds(), None);
        self.stage.watch(run.await.unwrap())
    }

    /// A mock exam with both units of a subject.
    async fn mock(&self, subject: Subject) -> Arc<ExamRun> {
        let units = if subject == Subject::Listening {
            ["l1", "l2"]
        } else {
            ["r1", "r2"]
        };
        let units = units.map(String::from).to_vec();
        let run = self
            .context
            .clone()
            .mock(subject, units, self.sounds(), None);
        self.stage.watch(run.await.unwrap())
    }

    async fn resume(&self, attempt: &Attempt) -> Arc<ExamRun> {
        let run = self.context.clone().resume(attempt.id, self.sounds(), None);
        self.stage.watch(run.await.unwrap())
    }

    async fn mistake(&self, unit: &str, number: Num, response: &str) -> Arc<ExamRun> {
        let context = self.context.clone();
        let run = context.mistake(unit.into(), number, response.into(), self.sounds(), None);
        self.stage.watch(run.await.unwrap())
    }

    async fn intensive(&self, unit: &str) -> Arc<IntensiveRun> {
        let run = self
            .context
            .clone()
            .intensive(unit.into(), self.sounds(), None);
        self.stage.watch(run.await.unwrap())
    }

    async fn writing(&self, is_mock: bool, tasks: &[&str]) -> Arc<WritingRun> {
        let tasks = tasks.iter().map(ToString::to_string).collect();
        let run = self.context.clone().writing(tasks, is_mock, None);
        self.stage.watch(run.await.unwrap())
    }

    async fn spelling(&self) -> Arc<SpellingRun> {
        let run = self
            .context
            .clone()
            .spelling("s1".into(), self.sounds(), None);
        run.await.unwrap()
    }

    /// The only attempt in the store.
    fn attempt(&self) -> Attempt {
        let [attempt] = self.store.attempts().try_into().unwrap();
        attempt
    }

    /// From now on saving fails, as on a full disk.
    fn block_writes(&self) {
        for (table, change) in Self::triggers() {
            self.database.execute(&format!(
                "CREATE TRIGGER block_{table}_{change} BEFORE {change} ON {table} BEGIN SELECT RAISE(ABORT, 'full'); END"
            ));
        }
    }

    fn allow_writes(&self) {
        for (table, change) in Self::triggers() {
            let trigger = format!("DROP TRIGGER block_{table}_{change}");
            self.database.execute(&trigger);
        }
    }

    fn triggers() -> impl Iterator<Item = (&'static str, &'static str)> {
        let changes = ["INSERT", "UPDATE"];
        let tables = ["attempts", "essays", "annotations"].into_iter();
        tables.flat_map(move |table| changes.map(|change| (table, change)))
    }
}

/// Whether something is different since the last call. An app decides with this what to draw again.
struct Changes<F>(F, u64);

impl<F: Fn() -> u64> Changes<F> {
    fn of(revision: F) -> Self {
        let current = revision();
        Self(revision, current)
    }

    /// The number of changes since the last call.
    fn take(&mut self) -> u64 {
        let before = std::mem::replace(&mut self.1, self.0());
        self.1 - before
    }
}
