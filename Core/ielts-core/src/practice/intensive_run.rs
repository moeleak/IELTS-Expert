use std::collections::HashMap;
use std::ops::Range;
use std::sync::{Arc, Mutex};

use super::audio_player::AudioChanges;
use super::{AudioPlayer, DictationWord, compare_dictation, sentence_at};
use crate::Num;
use crate::ffi::lock;
use crate::library::ContentLease;
use crate::model::{ExamUnit, Transcript, TranscriptSentence};

/// Listening to a recording sentence by sentence, with an optional dictation. Sentences are named by their index in the transcript.
///
/// Like every exercise it never changes its player while it holds its own lock.
#[derive(uniffi::Object)]
pub struct IntensiveRun {
    unit: ExamUnit,
    sentences: Vec<TranscriptSentence>,
    audio: Arc<AudioPlayer>,
    state: Mutex<State>,
}

/// What the screen shows, besides the player and the text that was typed.
#[derive(Debug, Clone, Default, PartialEq, uniffi::Record)]
pub struct IntensiveRunState {
    /// The current sentence. Recordings start with a few seconds of silence, which count towards the first one.
    pub current: Option<Num>,
    pub is_looping: bool,
    /// Dictation hides the text and plays one sentence at a time.
    pub is_dictating: bool,
    /// The results of the sentences that were checked.
    pub results: HashMap<Num, Vec<DictationWord>>,
}

struct State {
    shown: IntensiveRunState,
    revision: u64,
    /// What has been typed for each sentence.
    inputs: HashMap<Num, String>,
    /// Nothing after closing.
    content: Option<ContentLease>,
}

#[uniffi::export]
impl IntensiveRun {
    /// Grows with every change of [`Self::state`]. The player counts its own changes.
    pub fn revision(&self) -> u64 {
        lock(&self.state).revision
    }

    pub fn state(&self) -> IntensiveRunState {
        lock(&self.state).shown.clone()
    }

    pub fn unit(&self) -> ExamUnit {
        self.unit.clone()
    }

    pub fn audio(&self) -> Arc<AudioPlayer> {
        self.audio.clone()
    }

    /// All of the recording. They never change.
    #[uniffi::method(name = "sentences")]
    pub fn copy_of_sentences(&self) -> Vec<TranscriptSentence> {
        self.sentences.clone()
    }

    /// Plays from a sentence, or from one of its words.
    ///
    /// `start`: the start of the word in milliseconds.
    #[uniffi::method(default(start = None))]
    pub fn play(&self, sentence: Num, start: Option<Num>) {
        let Some(sentence) = self.sentence(sentence) else {
            return;
        };
        let (repeated, stop_time) = self.change(|shown| {
            shown.current = Some(sentence.index);
            let stop_time = shown.is_dictating.then(|| end(sentence));
            (self.repeated(shown), stop_time)
        });
        let start = start.unwrap_or(sentence.start) as f64 / 1000.0;
        self.audio.play_from(start, repeated, stop_time);
    }

    /// Playing in dictation repeats the current sentence.
    pub fn toggle(&self) {
        let is_dictating = lock(&self.state).shown.is_dictating;
        match self.current() {
            Some(sentence) if is_dictating && !self.audio.is_playing() => self.play(sentence, None),
            _ => self.audio.toggle(),
        }
    }

    pub fn repeat(&self) {
        if let Some(sentence) = self.current() {
            self.play(sentence, None);
        }
    }

    /// Plays the sentence that is `offset` sentences after the current one.
    pub fn move_by(&self, offset: Num) {
        let current = self.current();
        let mut sentences = self.sentences.iter();
        let position = sentences.position(|sentence| Some(sentence.index) == current);
        let target = position.and_then(|position| position.checked_add_signed(offset));
        if let Some(sentence) = target.and_then(|target| self.sentences.get(target)) {
            self.play(sentence.index, None);
        }
    }

    pub fn set_looping(&self, is_looping: bool) {
        self.set_mode(|shown| shown.is_looping = is_looping);
    }

    /// Stops the recording, and starts without a sentence that is repeated.
    pub fn set_dictating(&self, is_dictating: bool) {
        if lock(&self.state).shown.is_dictating == is_dictating {
            return;
        }
        self.audio.pause();
        self.audio.stop_at(None);
        self.set_mode(|shown| {
            shown.is_dictating = is_dictating;
            shown.is_looping &= !is_dictating;
        });
    }

    /// What has been typed for a sentence. This isn't part of the state, because only the field of the sentence shows it.
    pub fn input(&self, sentence: Num) -> String {
        let state = lock(&self.state);
        state.inputs.get(&sentence).cloned().unwrap_or_default()
    }

    pub fn set_input(&self, sentence: Num, text: String) {
        lock(&self.state).inputs.insert(sentence, text);
    }

    /// Compares what has been typed with a sentence.
    pub fn check(&self, sentence: Num) {
        let Some(sentence) = self.sentence(sentence) else {
            return;
        };
        let result = compare_dictation(&self.input(sentence.index), &sentence.text);
        self.change(|shown| shown.results.insert(sentence.index, result));
    }

    /// Removes the result of a sentence and plays it again.
    pub fn retry(&self, sentence: Num) {
        self.change(|shown| shown.results.remove(&sentence));
        self.play(sentence, None);
    }

    /// Stops everything. Call it when the screen or the app closes.
    pub fn close(&self) {
        let content = lock(&self.state).content.take();
        self.audio.close();
        // This may close the files of the pack.
        drop(content);
    }
}

impl IntensiveRun {
    pub fn new(
        unit: ExamUnit,
        transcript: &Transcript,
        audio: Arc<AudioPlayer>,
        content: ContentLease,
    ) -> Arc<Self> {
        let sentences: Vec<_> = transcript.sentences().cloned().collect();
        let run = Arc::new(Self {
            state: Mutex::new(State {
                shown: IntensiveRunState {
                    current: sentences.first().map(|sentence| sentence.index),
                    ..IntensiveRunState::default()
                },
                revision: 0,
                inputs: HashMap::new(),
                content: Some(content),
            }),
            unit,
            sentences,
            audio,
        });
        let owner = Arc::downgrade(&run);
        run.audio.listen(move |changes: AudioChanges| {
            if let Some(run) = owner.upgrade().filter(|_| changes.time) {
                run.time_changed();
            }
        });
        run
    }

    /// Happens with every tick of the player, so it doesn't compare the results of the dictation as [`Self::change`] does.
    fn time_changed(&self) {
        let mut state = lock(&self.state);
        let before = state.shown.current;
        self.follow(&mut state.shown);
        state.revision += u64::from(state.shown.current != before);
    }

    fn sentence(&self, index: Num) -> Option<&TranscriptSentence> {
        let mut sentences = self.sentences.iter();
        sentences.find(|sentence| sentence.index == index)
    }

    fn current(&self) -> Option<Num> {
        lock(&self.state).shown.current
    }

    /// While looping or in dictation, the user decides which sentence is current. Otherwise it follows the recording.
    fn follow(&self, shown: &mut IntensiveRunState) {
        if shown.is_looping || shown.is_dictating {
            return;
        }
        let playing = sentence_at(&self.sentences, self.audio.current_time());
        let sentence = playing.or(self.sentences.first());
        shown.current = sentence.map(|sentence| sentence.index);
    }

    fn set_mode(&self, action: impl FnOnce(&mut IntensiveRunState)) {
        let repeated = self.change(|shown| {
            action(shown);
            let repeated = self.repeated(shown);
            self.follow(shown);
            repeated
        });
        self.audio.repeat(repeated);
    }

    fn repeated(&self, shown: &IntensiveRunState) -> Option<Range<f64>> {
        let sentence = self.sentence(shown.current.filter(|_| shown.is_looping)?)?;
        Some(sentence.start as f64 / 1000.0..end(sentence))
    }

    fn change<R>(&self, action: impl FnOnce(&mut IntensiveRunState) -> R) -> R {
        let mut state = lock(&self.state);
        let before = state.shown.clone();
        let result = action(&mut state.shown);
        state.revision += u64::from(state.shown != before);
        result
    }
}

/// Leave a little extra at the end of a sentence so that the last sound isn't cut off.
fn end(sentence: &TranscriptSentence) -> f64 {
    sentence.end.max(sentence.start + 200) as f64 / 1000.0 + 0.15
}
