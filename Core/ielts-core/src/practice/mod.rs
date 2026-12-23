//! The course of every kind of exercise.

mod clock;
mod dictation;
mod persistent_write;

#[cfg(test)]
pub(crate) use clock::ManualClock;
pub use clock::{Clock, SystemClock};
pub use dictation::{DictationState, DictationWord, compare_dictation};
pub use persistent_write::PersistentWrite;
