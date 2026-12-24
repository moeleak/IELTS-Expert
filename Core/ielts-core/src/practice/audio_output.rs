use std::fmt;
use std::sync::{Arc, Weak};

use super::{AudioFormat, AudioPlayer};
use crate::PackError;

/// Plays the sound of one track. Times are in seconds of the recording, independent of the speed.
///
/// The calls may come from any thread. Every one of them returns at once, and what follows from it is reported later: calling [`AudioEvents`] before the call has returned would wait forever.
#[uniffi::export(foreign)]
pub trait AudioOutput: Send + Sync {
    /// Never changes.
    fn duration(&self) -> f64;

    /// After the end of the track this is its duration, until [`Self::set_position`] moves it.
    fn position(&self) -> f64;

    fn set_position(&self, seconds: f64);

    /// 1 is the normal speed. The pitch stays the same.
    fn set_rate(&self, rate: f64);

    /// After a failure this loads the sound again, and then plays from the position or reports the failure once more.
    fn play(&self);

    fn pause(&self);

    /// Stops for good and frees the sound. Nothing else is called after this.
    fn close(&self);
}

/// Creates the output for one track, whose format is already known.
#[uniffi::export(foreign)]
pub trait AudioOutputFactory: Send + Sync {
    /// This is called on a thread of the library while an exercise is opened, not on the thread of the interface. It may take a moment.
    fn create(
        &self,
        data: Vec<u8>,
        format: AudioFormat,
        events: Arc<AudioEvents>,
    ) -> Result<Arc<dyn AudioOutput>, AudioError>;
}

/// Why a sound can't be played, in the interface language or in the words of the system.
#[derive(Debug, Clone, PartialEq, Eq, uniffi::Error)]
pub enum AudioError {
    Failed { reason: String },
}

impl fmt::Display for AudioError {
    fn fmt(&self, formatter: &mut fmt::Formatter<'_>) -> fmt::Result {
        let Self::Failed { reason } = self;
        formatter.write_str(reason)
    }
}

impl std::error::Error for AudioError {}

/// An app may throw something else than an [`AudioError`], for example when the system has no media player.
impl From<uniffi::UnexpectedUniFFICallbackError> for AudioError {
    fn from(error: uniffi::UnexpectedUniFFICallbackError) -> Self {
        Self::Failed {
            reason: error.reason,
        }
    }
}

impl From<AudioError> for PackError {
    fn from(error: AudioError) -> Self {
        Self::Audio(error.to_string())
    }
}

/// What an output reports about its track.
///
/// Call it on the thread of the interface, never from inside a call of [`AudioOutput`] or [`AudioOutputFactory`]. Afterwards look for changes of the exercise, because it may have moved on to the next track.
#[derive(Debug, uniffi::Object)]
pub struct AudioEvents {
    pub(super) player: Weak<AudioPlayer>,
    pub(super) track: usize,
}

#[uniffi::export]
impl AudioEvents {
    /// The track has played to its end.
    pub fn ended(&self) {
        if let Some(player) = self.player.upgrade() {
            player.track_ended(self.track);
        }
    }

    /// The track can't be played, for example because the computer has no sound output. This may be reported before the first call of [`AudioOutput::play`].
    pub fn failed(&self, reason: String) {
        if let Some(player) = self.player.upgrade() {
            player.track_failed(self.track, reason);
        }
    }
}
