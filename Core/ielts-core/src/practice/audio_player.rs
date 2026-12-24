use std::ops::Range;
use std::sync::{Arc, Mutex};

use super::listener::Listener;
use super::{AudioEvents, AudioFormat, AudioOutput, AudioOutputFactory};
use crate::ffi::lock;
use crate::{Num, PackError};

/// One of the sounds that are played in order.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct AudioTrack {
    pub data: Vec<u8>,
    /// Path inside the pack, for error messages.
    pub path: String,
    /// The unit that it belongs to; nothing for the opening and the ending of a mock exam.
    pub unit_index: Option<Num>,
}

/// The speeds to choose from. The voice keeps its pitch.
#[uniffi::export]
pub fn audio_rates() -> Vec<f64> {
    vec![0.5, 0.75, 0.9, 1.0, 1.1, 1.25, 1.5, 2.0]
}

/// Plays one or more tracks in order. A practice has one; a mock exam has an opening, its parts and an ending. All times are in seconds.
///
/// The outputs are only used with the lock held, so that their state and this one can't differ.
#[derive(uniffi::Object)]
pub struct AudioPlayer {
    state: Mutex<State>,
    listener: Listener<AudioChanges>,
}

/// What a player shows.
#[derive(Debug, Clone, PartialEq, uniffi::Record)]
pub struct AudioPlayerState {
    pub track_index: Num,
    /// The unit of the current track; nothing for the opening and the ending of a mock exam.
    pub current_unit: Option<Num>,
    pub current_time: f64,
    /// Of the current track.
    pub duration: f64,
    pub is_playing: bool,
    /// Why nothing can be heard; nothing when everything is fine.
    pub error: Option<String>,
    /// 1 is the normal speed.
    pub rate: f64,
}

/// What is different after an action.
#[derive(Debug, Clone, Copy, Default, PartialEq, Eq)]
pub(super) struct AudioChanges {
    pub track: bool,
    pub time: bool,
    pub playback: bool,
    pub error: bool,
}

#[derive(Default)]
struct State {
    tracks: Vec<Track>,
    shown: Shown,
    revision: u64,
    /// The range to repeat.
    repeated: Option<Range<f64>>,
    stop_time: Option<f64>,
    stops_after_track: bool,
    is_closed: bool,
}

struct Track {
    unit_index: Option<Num>,
    duration: f64,
    /// Nothing after the player was closed.
    output: Option<Arc<dyn AudioOutput>>,
}

#[derive(Debug, Clone, PartialEq)]
struct Shown {
    track: usize,
    time: f64,
    is_playing: bool,
    error: Option<String>,
    rate: f64,
}

impl Default for Shown {
    fn default() -> Self {
        Self {
            track: 0,
            time: 0.0,
            is_playing: false,
            error: None,
            rate: 1.0,
        }
    }
}

#[uniffi::export]
impl AudioPlayer {
    /// Grows with every change of [`Self::state`].
    pub fn revision(&self) -> u64 {
        lock(&self.state).revision
    }

    pub fn state(&self) -> AudioPlayerState {
        let state = lock(&self.state);
        let shown = &state.shown;
        AudioPlayerState {
            track_index: shown.track as Num,
            current_unit: state.current_unit(),
            current_time: shown.time,
            duration: state.duration(),
            is_playing: shown.is_playing,
            error: shown.error.clone(),
            rate: shown.rate,
        }
    }

    /// Call this about every 20 milliseconds while the player is playing. It follows the position, and decides when a sentence stops or starts over.
    pub fn tick(&self) {
        self.change(State::tick);
    }

    /// After the end it starts from the beginning.
    pub fn play(&self) {
        self.change(State::play);
    }

    pub fn pause(&self) {
        self.change(State::pause);
    }

    pub fn toggle(&self) {
        self.change(|state| {
            if state.shown.is_playing {
                state.pause();
            } else {
                state.play();
            }
        });
    }

    pub fn seek(&self, position: f64) {
        self.change(|state| state.seek(position));
    }

    pub fn skip(&self, seconds: f64) {
        self.change(|state| state.seek(state.shown.time + seconds));
    }

    /// 1 is the normal speed. It applies to all tracks.
    pub fn set_rate(&self, rate: f64) {
        self.change(|state| state.set_rate(rate));
    }
}

impl AudioPlayer {
    pub fn new(
        tracks: Vec<AudioTrack>,
        factory: &dyn AudioOutputFactory,
    ) -> Result<Arc<Self>, PackError> {
        let player = Arc::new(Self {
            state: Mutex::default(),
            listener: Listener::default(),
        });
        for (index, track) in tracks.into_iter().enumerate() {
            let format = AudioFormat::read(&track.data)
                .ok_or_else(|| PackError::Corrupted(format!("can’t parse {}", track.path)))?;
            let events = AudioEvents {
                player: Arc::downgrade(&player),
                track: index,
            };
            let output = factory.create(track.data, format.clone(), Arc::new(events))?;
            let duration = output.duration();
            let is_known = duration.is_finite() && duration >= 0.0;
            lock(&player.state).tracks.push(Track {
                unit_index: track.unit_index,
                duration: if is_known { duration } else { format.duration },
                output: Some(output),
            });
        }
        Ok(player)
    }

    pub(super) fn listen(&self, tell: impl Fn(AudioChanges) + Send + Sync + 'static) {
        self.listener.set(tell);
    }

    pub fn current_time(&self) -> f64 {
        lock(&self.state).shown.time
    }

    pub fn is_playing(&self) -> bool {
        lock(&self.state).shown.is_playing
    }

    pub fn error(&self) -> Option<String> {
        lock(&self.state).shown.error.clone()
    }

    pub fn current_unit(&self) -> Option<Num> {
        lock(&self.state).current_unit()
    }

    pub fn total_duration(&self) -> f64 {
        let state = lock(&self.state);
        state.tracks.iter().map(|track| track.duration).sum()
    }

    /// Switches to the audio of a unit; does nothing if it is already current.
    pub fn select(&self, unit: Num) {
        self.change(|state| {
            let mut tracks = state.tracks.iter();
            let track = tracks.position(|track| track.unit_index == Some(unit));
            let Some(track) = track.filter(|track| *track != state.shown.track) else {
                return;
            };
            state.pause();
            // Another unit has other sentences.
            state.repeated = None;
            state.shown.track = track;
            state.seek(0.0);
        });
    }

    /// Seeks by the position in the whole sequence, to resume an interrupted mock exam.
    pub fn seek_overall(&self, offset: f64) {
        self.change(|state| {
            let mut rest = offset;
            let mut index = 0;
            while index + 1 < state.tracks.len() && rest >= state.tracks[index].duration {
                rest -= state.tracks[index].duration;
                index += 1;
            }
            if index != state.shown.track {
                state.stop();
                state.shown.track = index;
            }
            state.seek(rest);
        });
    }

    /// Plays from a position. It can repeat a range, such as a sentence, or pause by itself at some point.
    pub fn play_from(&self, position: f64, repeated: Option<Range<f64>>, stop_time: Option<f64>) {
        self.change(|state| {
            state.repeated = repeated;
            state.stop_time = stop_time;
            state.seek(position);
            state.play();
        });
    }

    /// The range to repeat when looping a sentence.
    pub fn repeat(&self, range: Option<Range<f64>>) {
        self.change(|state| state.repeated = range);
    }

    #[cfg(test)]
    pub fn repeated(&self) -> Option<Range<f64>> {
        lock(&self.state).repeated.clone()
    }

    /// Pauses here automatically, to play a single sentence in dictation. This happens once.
    pub fn stop_at(&self, time: Option<f64>) {
        self.change(|state| state.stop_time = time);
    }

    #[cfg(test)]
    pub fn stop_time(&self) -> Option<f64> {
        lock(&self.state).stop_time
    }

    /// When reviewing a mock exam, stop after each part instead of moving on.
    pub fn stop_after_each_track(&self) {
        self.change(|state| state.stops_after_track = true);
    }

    /// Stops for good and frees the sound. What the outputs still report is ignored from now on.
    pub fn close(&self) {
        self.change(State::close);
    }

    /// The end may arrive after the user has paused, or gone to another track.
    pub(super) fn track_ended(&self, track: usize) {
        self.change(|state| {
            if track == state.shown.track && state.shown.is_playing {
                state.finish_track();
            }
        });
    }

    /// A track that isn't current reports its failure again when its turn comes.
    pub(super) fn track_failed(&self, track: usize, reason: String) {
        self.change(|state| {
            if track == state.shown.track && !state.is_closed {
                state.stop();
                state.shown.error = Some(reason);
            }
        });
    }

    fn change(&self, action: impl FnOnce(&mut State)) {
        let changes = {
            let mut state = lock(&self.state);
            let before = state.shown.clone();
            action(&mut state);
            let after = &state.shown;
            if *after == before {
                return;
            }
            let changes = AudioChanges {
                track: after.track != before.track,
                time: after.time != before.time,
                playback: after.is_playing != before.is_playing,
                error: after.error != before.error,
            };
            state.revision += 1;
            changes
        };
        self.listener.tell(changes);
    }
}

/// An exercise that nobody closed must not go on playing.
impl Drop for AudioPlayer {
    fn drop(&mut self) {
        self.close();
    }
}

impl State {
    fn duration(&self) -> f64 {
        let track = self.tracks.get(self.shown.track);
        track.map_or(0.0, |track| track.duration)
    }

    fn current_unit(&self) -> Option<Num> {
        self.tracks.get(self.shown.track)?.unit_index
    }

    fn output(&self) -> Option<&dyn AudioOutput> {
        self.tracks.get(self.shown.track)?.output.as_deref()
    }

    /// The position of the output, unless it reports nonsense.
    fn position(&self) -> f64 {
        let position = self.output().map(AudioOutput::position);
        let position = position.filter(|position| !position.is_nan());
        position.map_or(self.shown.time, |position| {
            position.clamp(0.0, self.duration())
        })
    }

    fn play(&mut self) {
        if self.shown.is_playing || self.output().is_none() {
            return;
        }
        if self.shown.time >= self.duration() - 0.05 {
            self.seek(0.0);
        } else if self.shown.error.is_some() {
            // The output may have lost its position together with the sound.
            self.seek(self.shown.time);
        }
        self.shown.error = None;
        self.shown.is_playing = true;
        if let Some(output) = self.output() {
            output.play();
        }
    }

    fn pause(&mut self) {
        if self.shown.is_playing {
            self.shown.time = self.position();
        }
        self.stop();
    }

    fn stop(&mut self) {
        if let Some(output) = self.output() {
            output.pause();
        }
        self.shown.is_playing = false;
    }

    fn seek(&mut self, position: f64) {
        let Some(output) = self.output() else { return };
        if position.is_nan() {
            return;
        }
        let target = position.clamp(0.0, self.duration());
        output.set_position(target);
        self.shown.time = target;
    }

    fn set_rate(&mut self, rate: f64) {
        if self.is_closed || !rate.is_finite() || rate <= 0.0 || rate == self.shown.rate {
            return;
        }
        self.shown.rate = rate;
        for output in self
            .tracks
            .iter()
            .filter_map(|track| track.output.as_deref())
        {
            output.set_rate(rate);
        }
    }

    fn tick(&mut self) {
        if !self.shown.is_playing {
            return;
        }
        self.shown.time = self.position();
        if self.stop_time.is_some_and(|stop| self.shown.time >= stop) {
            self.stop_time = None;
            self.stop();
        } else if let Some(range) = &self.repeated
            && self.shown.time >= range.end
        {
            self.seek(range.start);
        }
    }

    fn finish_track(&mut self) {
        // The end of a sentence may be after the end of the track.
        if let Some(range) = &self.repeated {
            self.seek(range.start);
            if let Some(output) = self.output() {
                output.play();
            }
            return;
        }
        self.stop();
        if self.shown.track + 1 >= self.tracks.len() || self.stops_after_track {
            self.shown.time = self.duration();
            return;
        }
        self.shown.track += 1;
        self.seek(0.0);
        self.play();
    }

    fn close(&mut self) {
        self.is_closed = true;
        self.shown.is_playing = false;
        for track in &mut self.tracks {
            if let Some(output) = track.output.take() {
                output.close();
            }
        }
    }
}
