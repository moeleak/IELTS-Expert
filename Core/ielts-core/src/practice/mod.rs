//! The course of every kind of exercise.
//!
//! Nothing here starts a timer or a thread: the apps call `tick()` and look for changes afterwards.

mod audio_format;
mod audio_output;
mod audio_player;
mod clock;
mod dictation;
mod exam_layout;
mod exam_session;
mod listener;
mod mock_paper;
mod persistent_write;
mod sentence_tracker;
mod sentence_words;
mod spelling_drill;
#[cfg(test)]
mod tests;

pub use audio_format::AudioFormat;
pub use audio_output::{AudioError, AudioEvents, AudioOutput, AudioOutputFactory};
pub use audio_player::{AudioPlayer, AudioPlayerState, AudioTrack, audio_rates};
#[cfg(test)]
pub(crate) use clock::ManualClock;
pub use clock::{Clock, SystemClock};
pub use dictation::{DictationState, DictationWord, compare_dictation};
pub use exam_layout::{
    ExamAppearance, QuestionMarker, clock_text, exam_clock_text, is_exam_clock_alerting,
    option_title,
};
pub use exam_session::{
    EvidenceRequest, ExamSession, ExamSessionState, FocusRequest, OptionMark, OptionPayload,
};
pub use mock_paper::{PaperChoice, draw_paper, paper_choices, paper_part_count};
pub use persistent_write::PersistentWrite;
pub use sentence_tracker::sentence_at;
pub use sentence_words::SentenceWords;
pub use spelling_drill::{SpellingDrill, SpellingEntry};
