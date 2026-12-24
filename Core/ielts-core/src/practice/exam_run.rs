use std::collections::HashMap;
use std::sync::{Arc, Mutex};

use super::audio_player::AudioChanges;
use super::clock::PracticeClock;
use super::exam_notes::Sources;
use super::exam_session::SessionChanges;
use super::{
    AudioPlayer, Clock, ExamAppearance, ExamNotes, ExamSession, PersistentWrite, sentence_at,
};
use crate::Num;
use crate::ffi::lock;
use crate::grading::estimate_band;
use crate::library::ContentLease;
use crate::localization::{band_text, text};
use crate::model::Transcript;
use crate::storage::{Attempt, RecordStore};

/// Connects the answers, audio and storage of a listening or reading exercise: timing, autosaving and submitting.
///
/// It hears about the changes of its session and its player after they have finished their work, and then locks itself. So it never changes one of them while it holds its own lock.
#[derive(uniffi::Object)]
pub struct ExamRun {
    session: Arc<ExamSession>,
    audio: Option<Arc<AudioPlayer>>,
    transcripts: HashMap<String, Transcript>,
    title: String,
    pack_id: String,
    notes: Arc<ExamNotes>,
    store: Arc<RecordStore>,
    clock: Arc<dyn Clock>,
    state: Mutex<State>,
}

/// What a run needs before it can begin.
pub struct ExamRunParts {
    pub session: ExamSession,
    pub audio: Option<Arc<AudioPlayer>>,
    /// By the id of the unit; empty for reading.
    pub transcripts: HashMap<String, Transcript>,
    pub title: String,
    /// Nothing for a mistake that was opened for viewing only; it creates no record.
    pub attempt: Option<Attempt>,
    /// Whether the attempt comes from the store.
    pub is_stored: bool,
    pub store: Arc<RecordStore>,
    pub clock: Arc<dyn Clock>,
    pub content: ContentLease,
}

/// What the screen of an exercise shows, besides the session and the player.
#[derive(Debug, Clone, PartialEq, uniffi::Record)]
pub struct ExamRunState {
    /// The clock runs. In the exam style, listening starts with a click on Play. A mock exam whose recording failed has to be started again, and then continues where it stopped.
    pub has_started: bool,
    pub is_live_mock: bool,
    /// A single question opened from the mistakes list has no overall score.
    pub shows_score: bool,
    /// The estimated band in a review.
    pub band: Option<f64>,
    /// A mock exam that has begun can be saved or discarded; everything else closes at once.
    pub asks_before_leaving: bool,
    /// A mistake and a mock exam can't be done again from their review.
    pub can_retake: bool,
    /// The recording of a mock exam is playing. The exam style then shows this instead of the time.
    pub is_listening: bool,
    /// What the recording of a mock exam is doing, in the native appearance.
    pub recording_status: String,
    /// Progress, or the result in a review.
    pub summary: String,
    /// False while a submitted attempt waits for a disk with free space.
    pub is_saved: bool,
}

struct State {
    revision: u64,
    attempt: Option<Attempt>,
    is_stored: bool,
    has_started: bool,
    is_discarded: bool,
    is_closed: bool,
    clock: PracticeClock,
    submission: PersistentWrite,
    seconds_since_save: f64,
    /// Nothing after closing.
    content: Option<ContentLease>,
}

#[uniffi::export]
impl ExamRun {
    /// Grows with every change of [`Self::state`]. The session and the player count their own changes.
    pub fn revision(&self) -> u64 {
        lock(&self.state).revision
    }

    pub fn state(&self) -> ExamRunState {
        let state = lock(&self.state);
        let is_live_mock = self.is_live_mock();
        let shows_score = state.attempt.is_some() && self.session.is_review();
        let is_listening = is_live_mock && self.is_audio_playing();
        let score = self.session.score();
        let band = score
            .and_then(|(correct, total)| estimate_band(self.session.subject(), correct, total));
        ExamRunState {
            has_started: state.has_started,
            is_live_mock,
            shows_score,
            band,
            asks_before_leaving: is_live_mock && state.has_started,
            can_retake: shows_score && !self.session.is_mock(),
            is_listening,
            recording_status: self.recording_status(is_listening),
            summary: self.summary(score, shows_score, band),
            is_saved: state.submission.is_done(),
        }
    }

    pub fn session(&self) -> Arc<ExamSession> {
        self.session.clone()
    }

    /// Nothing for reading.
    pub fn audio(&self) -> Option<Arc<AudioPlayer>> {
        self.audio.clone()
    }

    /// By the id of the unit; empty for reading. They never change.
    #[uniffi::method(name = "transcripts")]
    pub fn copy_of_transcripts(&self) -> HashMap<String, Transcript> {
        self.transcripts.clone()
    }

    pub fn title(&self) -> String {
        self.title.clone()
    }

    pub fn pack_id(&self) -> String {
        self.pack_id.clone()
    }

    /// The notes panel of the exam style.
    pub fn notes(&self) -> Arc<ExamNotes> {
        self.notes.clone()
    }

    // MARK: Progress

    /// Call this about once per second, also in a review. It counts the time, saves, and submits a mock exam when its time is up.
    pub fn tick(&self) {
        let now = self.clock.elapsed();
        let seconds = {
            let mut state = lock(&self.state);
            if state.is_closed {
                return;
            }
            if state.submission.tick(now) {
                state.is_stored = true;
                state.revision += 1;
            }
            state.clock.step(now)
        };
        if seconds <= 0.0 {
            return;
        }
        if self.session.advance(seconds) {
            self.submit();
            return;
        }
        let mut state = lock(&self.state);
        state.seconds_since_save += seconds;
        if state.seconds_since_save >= Self::SAVE_INTERVAL {
            self.save_attempt(&mut state, false);
        }
    }

    /// In the exam style a notice waits for a click on Play. Until then nothing below it reacts, and neither the clock nor the audio runs.
    pub fn is_waiting(&self, appearance: ExamAppearance) -> bool {
        appearance == ExamAppearance::Computer
            && self.audio.is_some()
            && !self.session.is_review()
            && !lock(&self.state).has_started
    }

    /// Whether buttons and shortcuts may use the player: not while the notice waits for Play, nor in a mock exam.
    pub fn can_control_audio(&self, appearance: ExamAppearance) -> bool {
        self.audio.is_some() && !self.is_waiting(appearance) && !self.is_live_mock()
    }

    /// The click on Play.
    pub fn play(&self) {
        let is_live_mock = self.is_live_mock();
        self.start();
        // Starting a mock exam also starts its audio; a practice starts here.
        if let Some(audio) = self.audio.as_ref().filter(|_| !is_live_mock) {
            audio.play();
        }
    }

    /// Starts the clock, and the audio of a mock exam from where it stopped the last time.
    pub fn start(&self) {
        {
            let mut state = lock(&self.state);
            let is_over = state.is_closed || state.is_discarded || self.session.is_review();
            if state.has_started || is_over {
                return;
            }
            state.has_started = true;
            state.revision += 1;
            if self.session.is_mock() {
                self.save_attempt(&mut state, true);
            }
            state.clock.start(self.clock.elapsed());
        }
        let Some(audio) = self.audio.as_ref().filter(|_| self.session.is_mock()) else {
            return;
        };
        let elapsed = self.session.elapsed();
        audio.seek_overall(elapsed);
        if elapsed < audio.total_duration() {
            audio.play();
        }
        // It may have been submitted or discarded by another thread in the meantime.
        if self.session.is_review() {
            self.show_audio_of_review();
        } else if lock(&self.state).is_discarded {
            audio.pause();
        }
    }

    /// A practice without answers leaves no record; a mock exam is saved from the start.
    pub fn save(&self) {
        self.save_attempt(&mut lock(&self.state), false);
    }

    /// Grades the answers and shows the review. When the record can't be saved, it is tried again until it works.
    pub fn submit(&self) {
        {
            let mut state = lock(&self.state);
            if state.is_closed || state.is_discarded {
                return;
            }
            let is_new = self.session.submit(|answers, grade| {
                state.clock.stop();
                let now = self.clock.now();
                let Some(attempt) = &mut state.attempt else {
                    return;
                };
                attempt.responses = answers.responses.clone();
                attempt.flagged = answers.flagged.iter().copied().collect();
                attempt.elapsed = answers.elapsed;
                attempt.updated_at = now;
                attempt.submitted_at = Some(now);
                attempt.correct = grade.correct();
                attempt.total = grade.total();
                let (attempt, grade) = (attempt.clone(), grade.clone());
                let (store, units) = (self.store.clone(), self.session.units().clone());
                state.is_stored |= state.submission.run(self.clock.elapsed(), move || {
                    store.submit(&attempt, units.iter(), &grade)
                });
            });
            if !is_new {
                return;
            }
            state.revision += 1;
        }
        self.show_audio_of_review();
    }

    /// Leaves without keeping anything.
    pub fn discard(&self) {
        {
            let mut state = lock(&self.state);
            if state.is_closed || state.is_discarded {
                return;
            }
            state.is_discarded = true;
            state.clock.stop();
            // A submitted attempt that still waits for free space must not appear later.
            state.revision += u64::from(state.submission.forget_last());
            if let Some(attempt) = state.attempt.as_ref().filter(|_| state.is_stored) {
                self.store.delete_attempt(attempt.id);
            }
        }
        if let Some(audio) = &self.audio {
            audio.pause();
        }
    }

    /// Saves and stops everything. Call it when the screen or the app closes.
    pub fn close(&self) {
        let content = {
            let mut state = lock(&self.state);
            if state.is_closed {
                return;
            }
            self.save_attempt(&mut state, false);
            let answers = self.session.unfinished_answers();
            let is_empty = answers.is_some_and(|answers| answers.is_empty());
            // The last answer was removed again. The empty record would hide the review of the attempt before it.
            if let Some(attempt) = &state.attempt
                && state.is_stored
                && !state.is_discarded
                && !self.session.is_mock()
                && is_empty
            {
                self.store.delete_attempt(attempt.id);
            }
            state.revision += u64::from(state.submission.retry());
            state.is_closed = true;
            state.clock.stop();
            state.content.take()
        };
        if let Some(audio) = &self.audio {
            audio.close();
        }
        // This may close the files of the pack.
        drop(content);
    }

    // MARK: Review

    /// Highlights the sentence with the answer; listening also starts playing from it.
    pub fn locate(&self, number: Num) {
        self.session.locate(number);
        let question = self.session.question(number);
        if let Some(range) = question.and_then(|question| question.evidence_range()) {
            self.play_sentence(range.first);
        }
    }

    /// Plays from a sentence of the unit on the screen.
    pub fn play_sentence(&self, index: Num) {
        let (Some(audio), Some(transcript)) = (&self.audio, self.transcript()) else {
            return;
        };
        let mut sentences = transcript.sentences();
        if let Some(sentence) = sentences.find(|sentence| sentence.index == index)
            && !self.is_live_mock()
        {
            audio.select(self.session.unit_index());
            audio.play_from(sentence.start as f64 / 1000.0, None, None);
        }
    }

    /// The index of the sentence in the transcript of the unit on the screen where the recording is now; nothing before the first one.
    pub fn current_sentence(&self) -> Option<Num> {
        let audio = self.audio.as_ref()?;
        let sentence = sentence_at(self.transcript()?.sentences(), audio.current_time())?;
        Some(sentence.index)
    }
}

impl ExamRun {
    /// In seconds.
    const SAVE_INTERVAL: f64 = 10.0;

    pub fn new(parts: ExamRunParts) -> Arc<Self> {
        let session = Arc::new(parts.session);
        let sources = Sources::Exam(session.units().clone());
        let run = Arc::new(Self {
            notes: Arc::new(ExamNotes::new(sources, parts.store.clone())),
            session,
            audio: parts.audio,
            transcripts: parts.transcripts,
            title: parts.title,
            pack_id: parts.content.pack_id(),
            store: parts.store,
            clock: parts.clock,
            state: Mutex::new(State {
                revision: 0,
                attempt: parts.attempt,
                is_stored: parts.is_stored,
                has_started: false,
                is_discarded: false,
                is_closed: false,
                clock: PracticeClock::default(),
                submission: PersistentWrite::default(),
                seconds_since_save: 0.0,
                content: Some(parts.content),
            }),
        });
        let owner = Arc::downgrade(&run);
        run.session.listen(move |changes| {
            if let Some(run) = owner.upgrade() {
                run.session_changed(changes);
            }
        });
        if let Some(audio) = &run.audio {
            if !run.is_live_mock() {
                audio.stop_after_each_track();
            }
            let owner = Arc::downgrade(&run);
            audio.listen(move |changes| {
                if let Some(run) = owner.upgrade() {
                    run.audio_changed(changes);
                }
            });
        }
        run
    }

    fn is_live_mock(&self) -> bool {
        self.session.is_mock() && !self.session.is_review()
    }

    fn is_audio_playing(&self) -> bool {
        self.audio.as_ref().is_some_and(|audio| audio.is_playing())
    }

    /// Of the unit on the screen.
    fn transcript(&self) -> Option<&Transcript> {
        self.transcripts.get(&self.session.unit().id)
    }

    fn recording_status(&self, is_listening: bool) -> String {
        if !is_listening {
            return text!("The recording has ended. Check your answers.");
        }
        match self.audio.as_ref().and_then(|audio| audio.current_unit()) {
            Some(unit) => text!("Playing Part %lld", unit + 1),
            None => text!("Playing the instructions"),
        }
    }

    fn summary(&self, score: Option<(Num, Num)>, shows_score: bool, band: Option<f64>) -> String {
        let Some((correct, total)) = score else {
            return text!(
                "%@ %lld, %lld / %lld answered",
                self.session.subject().part_name(),
                self.session.unit().part,
                self.session.answered_count(),
                self.session.numbers().len() as Num
            );
        };
        if !shows_score {
            return text!("Explanations");
        }
        let mut summary = text!("%lld / %lld correct", correct, total);
        if let Some(band) = band {
            summary += &text!(", estimated band %@", band_text(band));
        }
        summary
    }

    fn save_attempt(&self, state: &mut State, is_forced: bool) {
        if state.is_closed {
            return;
        }
        // They belong to the unit and stay when the attempt is discarded.
        self.notes.save();
        if state.is_discarded {
            return;
        }
        let (Some(attempt), Some(answers)) =
            (&mut state.attempt, self.session.unfinished_answers())
        else {
            return;
        };
        state.seconds_since_save = 0.0;
        let is_begun_mock = self.session.is_mock() && state.has_started;
        if !state.is_stored && !is_forced && answers.is_empty() && !is_begun_mock {
            return;
        }
        attempt.responses = answers.responses;
        attempt.flagged = answers.flagged.into_iter().collect();
        attempt.elapsed = answers.elapsed;
        attempt.updated_at = self.clock.now();
        state.is_stored |= self.store.save_attempt(attempt);
    }

    /// The recording of an exam moves on by itself; the ones of a review are played one by one.
    fn show_audio_of_review(&self) {
        if let Some(audio) = &self.audio {
            audio.stop_after_each_track();
            audio.pause();
            audio.select(self.session.unit_index());
        }
    }

    fn session_changed(&self, changes: SessionChanges) {
        if changes.answers || changes.unit {
            let mut state = lock(&self.state);
            state.revision += 1;
            if changes.answers {
                self.save_attempt(&mut state, false);
            }
        }
        if let Some(audio) = &self.audio
            && changes.unit
            && self.session.is_review()
        {
            audio.select(self.session.unit_index());
        }
    }

    fn audio_changed(&self, changes: AudioChanges) {
        let Some(audio) = &self.audio else { return };
        if !(changes.track || changes.playback || changes.error) {
            return;
        }
        {
            let mut state = lock(&self.state);
            state.revision += 1;
            // Without the clock, the time stays the same as the position in the recording. Nothing is lost when it goes on.
            if changes.error
                && audio.error().is_some()
                && state.has_started
                && self.is_live_mock()
                && self.session.elapsed() < audio.total_duration()
            {
                state.clock.stop();
                self.save_attempt(&mut state, false);
                state.has_started = false;
            }
        }
        // The questions follow the recording of a mock exam.
        if changes.track
            && self.is_live_mock()
            && let Some(unit) = audio.current_unit()
        {
            self.session.show_unit(unit);
        }
    }
}
