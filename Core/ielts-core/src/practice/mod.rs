//! The course of every kind of exercise.
//!
//! Nothing here starts a timer or a thread: the apps call `tick()` and look for changes afterwards.

mod audio_format;
mod audio_output;
mod audio_player;
mod clock;
mod dictation;
mod listener;
mod persistent_write;
#[cfg(test)]
mod tests;

pub use audio_format::AudioFormat;
pub use audio_output::{AudioError, AudioEvents, AudioOutput, AudioOutputFactory};
pub use audio_player::{AudioPlayer, AudioPlayerState, AudioTrack, audio_rates};
#[cfg(test)]
pub(crate) use clock::ManualClock;
pub use clock::{Clock, SystemClock};
pub use dictation::{DictationState, DictationWord, compare_dictation};
pub use persistent_write::PersistentWrite;
