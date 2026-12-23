use std::mem;
use std::sync::{Arc, Mutex};

use super::{AudioOutputFactory, AudioPlayer, SpellingDrill, SpellingEntry};
use crate::ffi::{self, lock};
use crate::library::{ContentLease, LibraryContent};
use crate::localization::text;
use crate::model::SpellingItem;
use crate::storage::RecordStore;
use crate::{Cancellation, Num, PackError};

/// A spelling drill with its audio and records.
#[derive(uniffi::Object)]
pub struct SpellingRun {
    title: String,
    audio_paths: Vec<String>,
    store: Arc<RecordStore>,
    factory: Arc<dyn AudioOutputFactory>,
    state: Mutex<State>,
}

/// What the screen shows.
#[derive(Debug, Clone, PartialEq, uniffi::Record)]
pub struct SpellingRunState {
    /// The word to spell; nothing at the end.
    pub current: Option<SpellingItem>,
    pub input: String,
    /// Whether the last answer is correct; nothing while an answer is expected.
    pub feedback: Option<bool>,
    pub total: Num,
    pub finished_count: Num,
    pub first_try_count: Num,
    pub audio_error: Option<String>,
}

struct State {
    drill: SpellingDrill,
    input: String,
    audio_error: Option<String>,
    revision: u64,
    sound: Sound,
    /// Nothing after closing.
    content: Option<ContentLease>,
}

/// There is one at most, and every new one replaces the one before.
#[derive(Default)]
enum Sound {
    #[default]
    None,
    Loading(Arc<Cancellation>),
    Ready(Arc<AudioPlayer>),
}

#[uniffi::export]
impl SpellingRun {
    /// Grows with every change of [`Self::state`].
    pub fn revision(&self) -> u64 {
        lock(&self.state).revision
    }

    pub fn state(&self) -> SpellingRunState {
        let state = lock(&self.state);
        let drill = &state.drill;
        SpellingRunState {
            current: drill.current().map(|entry| entry.item.clone()),
            input: state.input.clone(),
            feedback: drill.feedback(),
            total: drill.total(),
            finished_count: drill.finished_count(),
            first_try_count: drill.first_try_count(),
            audio_error: state.audio_error.clone(),
        }
    }

    pub fn title(&self) -> String {
        self.title.clone()
    }

    /// The online pack fetches the audio of the whole set first, so that moving on doesn't have to wait.
    pub fn audio_paths(&self) -> Vec<String> {
        self.audio_paths.clone()
    }

    pub fn set_input(&self, text: String) {
        let mut state = lock(&self.state);
        if state.input != text {
            state.input = text;
            state.revision += 1;
        }
    }

    /// Return checks first, then moves on.
    pub fn confirm(&self) {
        let mut state = lock(&self.state);
        if state.content.is_none() {
            return;
        }
        if state.drill.feedback().is_some() {
            state.drill.advance();
            state.input.clear();
            state.revision += 1;
        } else if !state.input.trim().is_empty() {
            let answer = state.input.clone();
            self.check(&mut state, &answer);
        }
    }

    /// Shows the answer, which counts as a mistake.
    pub fn reveal(&self) {
        let mut state = lock(&self.state);
        if state.content.is_some() {
            self.check(&mut state, "");
        }
    }

    /// Plays a sound of the pack and stops the one before. This returns as soon as it plays, or can't be played, or another one was chosen in the meantime.
    pub async fn play(self: Arc<Self>, path: String) {
        let cancellation = Arc::new(Cancellation::new());
        let (content, before) = {
            let mut state = lock(&self.state);
            let Some(content) = state.content.as_ref().map(|content| (**content).clone()) else {
                return;
            };
            let sound = Sound::Loading(cancellation.clone());
            (content, mem::replace(&mut state.sound, sound))
        };
        before.stop();
        let load = load(content, path, self.factory.clone());
        let result = ffi::call(Some(cancellation.clone()), load).await;
        self.loaded(&cancellation, result);
    }

    /// Stops the sound, also one that isn't loaded yet.
    pub fn stop(&self) {
        let sound = mem::take(&mut lock(&self.state).sound);
        sound.stop();
    }

    /// Stops everything. Call it when the screen or the app closes.
    pub fn close(&self) {
        let (sound, content) = {
            let mut state = lock(&self.state);
            (mem::take(&mut state.sound), state.content.take())
        };
        sound.stop();
        // This may close the files of the pack.
        drop(content);
    }
}

impl SpellingRun {
    pub fn new(
        title: String,
        entries: Vec<SpellingEntry>,
        store: Arc<RecordStore>,
        factory: Arc<dyn AudioOutputFactory>,
        content: ContentLease,
    ) -> Arc<Self> {
        let audio = entries.iter().flat_map(|entry| {
            let item = &entry.item;
            [&item.sentence_audio, &item.word_audio]
        });
        Arc::new(Self {
            title,
            audio_paths: audio.flatten().cloned().collect(),
            store,
            factory,
            state: Mutex::new(State {
                drill: SpellingDrill::new(entries),
                input: String::new(),
                audio_error: None,
                revision: 0,
                sound: Sound::None,
                content: Some(content),
            }),
        })
    }

    fn check(&self, state: &mut State, answer: &str) {
        let Some(is_correct) = state.drill.check(answer) else {
            return;
        };
        state.revision += 1;
        if let Some(entry) = state.drill.current() {
            let (unit, item) = (entry.unit_id.clone(), entry.item.id.clone());
            self.store.record_spelling(unit, item, is_correct);
        }
    }

    fn loaded(
        self: &Arc<Self>,
        cancellation: &Arc<Cancellation>,
        result: Result<Arc<AudioPlayer>, PackError>,
    ) {
        let player = {
            let mut state = lock(&self.state);
            if !matches!(&state.sound, Sound::Loading(current) if Arc::ptr_eq(current, cancellation))
            {
                return;
            }
            match result {
                Ok(player) => {
                    state.sound = Sound::Ready(player.clone());
                    state.set_error(None);
                    player
                }
                Err(error) => {
                    state.sound = Sound::None;
                    state.set_error(Some(match error {
                        // It has the same words around the reason.
                        PackError::Audio(_) => error.to_string(),
                        error => text!("Can’t play the audio: %@", error.to_string()),
                    }));
                    return;
                }
            }
        };
        let (owner, source) = (Arc::downgrade(self), Arc::downgrade(&player));
        player.listen(move |changes| {
            if let (Some(run), Some(player)) = (owner.upgrade(), source.upgrade())
                && changes.error
                && let Some(reason) = player.error()
            {
                run.failed(&player, &reason);
            }
        });
        player.play();
    }

    fn failed(&self, player: &Arc<AudioPlayer>, reason: &str) {
        let mut state = lock(&self.state);
        if matches!(&state.sound, Sound::Ready(current) if Arc::ptr_eq(current, player)) {
            state.set_error(Some(text!("Can’t play the audio: %@", reason)));
        }
    }
}

impl Sound {
    fn stop(self) {
        match self {
            Self::None => {}
            Self::Loading(cancellation) => cancellation.cancel(),
            Self::Ready(player) => player.close(),
        }
    }
}

impl State {
    fn set_error(&mut self, error: Option<String>) {
        self.revision += u64::from(self.audio_error != error);
        self.audio_error = error;
    }
}

async fn load(
    content: Arc<LibraryContent>,
    path: String,
    factory: Arc<dyn AudioOutputFactory>,
) -> Result<Arc<AudioPlayer>, PackError> {
    let track = content.track(&path, None).await?;
    // The system may take a moment to prepare the sound.
    ffi::blocking(move || AudioPlayer::new(vec![track], &*factory)).await
}
