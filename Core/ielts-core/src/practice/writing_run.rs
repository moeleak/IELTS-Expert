use std::sync::{Arc, Mutex};

use uuid::Uuid;

use super::clock::PracticeClock;
use super::exam_notes::Sources;
use super::mock_paper::MOCK_MINUTES;
use super::{Clock, ExamNotes, PersistentWrite};
use crate::Num;
use crate::ffi::lock;
use crate::library::ContentLease;
use crate::model::WritingTask;
use crate::storage::{Essay, RecordStore};
use crate::text::count_words;

/// A single writing practice, or a mock exam with Tasks 1 and 2.
#[derive(uniffi::Object)]
pub struct WritingRun {
    tasks: Arc<[WritingTask]>,
    is_mock: bool,
    pack_id: String,
    notes: Arc<ExamNotes>,
    store: Arc<RecordStore>,
    clock: Arc<dyn Clock>,
    state: Mutex<State>,
}

/// What the screen shows.
#[derive(Debug, Clone, PartialEq, uniffi::Record)]
pub struct WritingRunState {
    /// The task on the screen.
    pub index: Num,
    /// In seconds.
    pub elapsed: f64,
    /// In seconds. A practice may go over time; the value is negative then.
    pub remaining: f64,
    pub is_submitted: bool,
    /// False while a finished version waits for a disk with free space.
    pub is_saved: bool,
    /// One for each task.
    pub texts: Vec<String>,
    pub word_counts: Vec<Num>,
    pub can_submit: bool,
    /// The average completion of the word counts, up to 1.
    pub progress: f64,
}

struct State {
    revision: u64,
    index: usize,
    elapsed: f64,
    is_submitted: bool,
    is_discarded: bool,
    essays: Vec<Option<Essay>>,
    texts: Vec<String>,
    /// Counting is too slow to do it with every step of the clock.
    word_counts: Vec<Num>,
    clock: PracticeClock,
    /// The time of the clock when the text has to be saved.
    save_time: Option<f64>,
    /// The last attempt to save the drafts didn't work, so they are different from those on the disk.
    has_failed: bool,
    submission: PersistentWrite,
    /// Whether the version on the screen was the last one that had to wait in [`Self::submission`].
    is_waiting: bool,
    /// Nothing after closing.
    content: Option<ContentLease>,
}

#[uniffi::export]
impl WritingRun {
    /// Grows with every change of [`Self::state`].
    pub fn revision(&self) -> u64 {
        lock(&self.state).revision
    }

    pub fn state(&self) -> WritingRunState {
        let state = lock(&self.state);
        let counts = state.word_counts.iter().zip(self.tasks.iter());
        let completion = counts.map(|(count, task)| {
            let needed = task.minimum_words().max(1);
            (*count as f64 / needed as f64).min(1.0)
        });
        WritingRunState {
            index: state.index as Num,
            elapsed: state.elapsed,
            remaining: self.limit() - state.elapsed,
            is_submitted: state.is_submitted,
            is_saved: state.submission.is_done(),
            can_submit: state.texts.iter().any(|text| !text.is_empty()),
            progress: completion.sum::<f64>() / self.tasks.len() as f64,
            texts: state.texts.clone(),
            word_counts: state.word_counts.clone(),
        }
    }

    /// They never change.
    #[uniffi::method(name = "tasks")]
    pub fn copy_of_tasks(&self) -> Vec<WritingTask> {
        self.tasks.to_vec()
    }

    pub fn is_mock(&self) -> bool {
        self.is_mock
    }

    /// In seconds.
    pub fn limit(&self) -> f64 {
        let minutes = if self.is_mock {
            MOCK_MINUTES
        } else {
            self.tasks[0].minutes()
        };
        minutes as f64 * 60.0
    }

    pub fn pack_id(&self) -> String {
        self.pack_id.clone()
    }

    /// The notes panel of the exam style.
    pub fn notes(&self) -> Arc<ExamNotes> {
        self.notes.clone()
    }

    /// Call this about once per second. It counts the time, saves what was typed, and submits a mock exam when its time is up.
    pub fn tick(&self) {
        let now = self.clock.elapsed();
        let mut state = lock(&self.state);
        if state.content.is_none() {
            return;
        }
        state.revision += u64::from(state.submission.tick(now));
        let seconds = state.clock.step(now);
        if seconds > 0.0 {
            state.elapsed += seconds;
            state.revision += 1;
        }
        if self.is_mock && state.elapsed >= self.limit() {
            self.submit_essays(&mut state);
        } else if state.save_time.is_some_and(|time| now >= time) {
            self.save_essays(&mut state);
        }
    }

    pub fn set_index(&self, index: Num) {
        let mut state = lock(&self.state);
        let index = usize::try_from(index).ok();
        if let Some(index) =
            index.filter(|index| *index < self.tasks.len() && *index != state.index)
        {
            state.index = index;
            state.revision += 1;
        }
    }

    /// Changes the text of a task. It is saved once nothing was typed for a second.
    pub fn write(&self, text: String, index: Num) {
        let mut state = lock(&self.state);
        let Some(index) = usize::try_from(index).ok() else {
            return;
        };
        if state.is_submitted || state.texts.get(index).is_none_or(|before| *before == text) {
            return;
        }
        state.word_counts[index] = count_words(&text);
        state.texts[index] = text;
        state.save_time = Some(self.clock.elapsed() + Self::SAVE_DELAY);
        state.revision += 1;
    }

    /// A task without any text leaves no record.
    pub fn save(&self) {
        self.save_essays(&mut lock(&self.state));
    }

    /// Finishes this version. When it can't be saved, it is tried again until it works.
    pub fn submit(&self) {
        self.submit_essays(&mut lock(&self.state));
    }

    /// Starts a new draft from a finished version; the old version stays in the history.
    pub fn start_new_draft(&self, keeps_text: bool) {
        let mut state = lock(&self.state);
        if !state.is_submitted || state.is_discarded || state.content.is_none() {
            return;
        }
        state.essays.fill(None);
        if !keeps_text {
            state.texts.fill(String::new());
            state.word_counts.fill(0);
        }
        state.elapsed = 0.0;
        state.is_submitted = false;
        state.is_waiting = false;
        state.clock.start(self.clock.elapsed());
        state.revision += 1;
    }

    /// Leaves without keeping anything.
    pub fn discard(&self) {
        let mut state = lock(&self.state);
        if state.is_discarded || state.content.is_none() {
            return;
        }
        state.is_discarded = true;
        state.clock.stop();
        // A finished version that still waits for free space must not appear later. Older ones are kept.
        if state.is_waiting {
            state.revision += u64::from(state.submission.forget_last());
        }
        let essays = state.essays.iter().flatten();
        let ids: Vec<Uuid> = essays.map(|essay| essay.id).collect();
        self.store.delete_essays(&ids);
    }

    /// Saves and stops everything. Call it when the screen or the app closes.
    pub fn close(&self) {
        let content = {
            let mut state = lock(&self.state);
            self.save_essays(&mut state);
            state.revision += u64::from(state.submission.retry());
            state.clock.stop();
            state.content.take()
        };
        // This may close the files of the pack.
        drop(content);
    }
}

impl WritingRun {
    /// In seconds.
    const SAVE_DELAY: f64 = 1.0;
    /// After a failure, for example because the disk is full.
    const RETRY_DELAY: f64 = 10.0;

    /// There has to be at least one task.
    pub fn new(
        tasks: Vec<WritingTask>,
        is_mock: bool,
        store: Arc<RecordStore>,
        clock: Arc<dyn Clock>,
        content: ContentLease,
    ) -> Arc<Self> {
        let draft = |task: &WritingTask| store.draft(task.id.clone()).filter(|_| !is_mock);
        let essays: Vec<_> = tasks.iter().map(draft).collect();
        let text = |essay: &Option<Essay>| essay.as_ref().map(|essay| essay.text.clone());
        let texts: Vec<_> = essays
            .iter()
            .map(|essay| text(essay).unwrap_or_default())
            .collect();
        let elapsed = essays.iter().flatten().map(|essay| essay.elapsed);
        let mut practice_clock = PracticeClock::default();
        practice_clock.start(clock.elapsed());
        let tasks: Arc<[_]> = tasks.into();
        Arc::new(Self {
            is_mock,
            pack_id: content.pack_id(),
            notes: Arc::new(ExamNotes::new(
                Sources::Writing(tasks.clone()),
                store.clone(),
            )),
            tasks,
            store,
            clock,
            state: Mutex::new(State {
                revision: 0,
                index: 0,
                elapsed: elapsed.fold(0.0, f64::max),
                is_submitted: false,
                is_discarded: false,
                essays,
                word_counts: texts.iter().map(|text| count_words(text)).collect(),
                texts,
                clock: practice_clock,
                save_time: None,
                has_failed: false,
                submission: PersistentWrite::default(),
                is_waiting: false,
                content: Some(content),
            }),
        })
    }

    fn save_essays(&self, state: &mut State) {
        state.save_time = None;
        if state.content.is_none() {
            return;
        }
        self.notes.save();
        if state.is_submitted || state.is_discarded {
            return;
        }
        let changed = self.update(state);
        state.has_failed = !self.store.save_essays(&changed);
        if state.has_failed {
            state.save_time = Some(self.clock.elapsed() + Self::RETRY_DELAY);
        }
    }

    fn submit_essays(&self, state: &mut State) {
        if state.is_submitted || state.is_discarded || state.content.is_none() {
            return;
        }
        state.save_time = None;
        state.clock.stop();
        self.update(state);
        let now = self.clock.now();
        for essay in state.essays.iter_mut().flatten() {
            essay.submitted_at = Some(now);
        }
        let submitted: Vec<_> = state.essays.iter().flatten().cloned().collect();
        let store = self.store.clone();
        let write = move || store.save_essays(&submitted);
        state.is_waiting = !state.submission.run(self.clock.elapsed(), write);
        state.is_submitted = true;
        state.revision += 1;
    }

    /// Brings the essays up to date and returns the ones that changed.
    fn update(&self, state: &mut State) -> Vec<Essay> {
        let now = self.clock.now();
        let mut changed = Vec::new();
        for ((essay, text), task) in state
            .essays
            .iter_mut()
            .zip(&state.texts)
            .zip(self.tasks.iter())
        {
            let is_current = match essay {
                Some(essay) => {
                    !state.has_failed && essay.text == *text && essay.elapsed == state.elapsed
                }
                None => text.is_empty(),
            };
            if is_current {
                continue;
            }
            let essay = essay.get_or_insert_with(|| Essay {
                id: Uuid::new_v4(),
                pack_id: self.pack_id.clone(),
                unit_id: task.id.clone(),
                text: String::new(),
                started_at: now,
                updated_at: now,
                submitted_at: None,
                elapsed: 0.0,
                is_mock: self.is_mock,
            });
            essay.text.clone_from(text);
            essay.elapsed = state.elapsed;
            essay.updated_at = now;
            changed.push(essay.clone());
        }
        changed
    }
}
