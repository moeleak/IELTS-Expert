//! The course of every kind of exercise.

mod audio_player;
mod clock;
mod dictation;
mod persistent_write;

pub use audio_player::AudioTrack;
#[cfg(test)]
pub(crate) use clock::ManualClock;
pub use clock::{Clock, SystemClock};
pub use dictation::{DictationState, DictationWord, compare_dictation};
pub use persistent_write::PersistentWrite;
