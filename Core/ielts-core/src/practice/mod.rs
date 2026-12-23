//! The course of every kind of exercise.
//!
//! Nothing here starts a timer or a thread: the apps call `tick()` and look for changes afterwards. A run, its session and its player each have their own lock. They are taken in this order, and the store comes last: run, session or player, store. Nobody is told about a change, and no other object is changed, while a lock is held.

mod audio_format;
mod audio_output;
mod audio_player;
mod clock;
mod dictation;
mod exam_layout;
mod exam_notes;
mod exam_run;
mod exam_session;
mod intensive_run;
mod listener;
mod mock_paper;
mod persistent_write;
mod practice_context;
mod sentence_tracker;
mod sentence_words;
mod spelling_drill;
mod spelling_run;
#[cfg(test)]
mod tests;
mod writing_run;

pub use audio_format::AudioFormat;
pub use audio_output::{AudioError, AudioEvents, AudioOutput, AudioOutputFactory};
pub use audio_player::{AudioPlayer, AudioPlayerState, AudioTrack, audio_rates};
#[cfg(test)]
pub(crate) use clock::ManualClock;
pub(crate) use clock::{Clock, SystemClock};
pub use dictation::{DictationState, DictationWord, compare_dictation};
pub use exam_layout::{
    ExamAppearance, QuestionMarker, clock_text, exam_clock_text, is_exam_clock_alerting,
    option_title,
};
pub use exam_notes::{ExamNotes, ExamNotesState};
pub use exam_run::{ExamRun, ExamRunState};
pub use exam_session::{
    EvidenceRequest, ExamSession, ExamSessionState, FocusRequest, OptionMark, OptionPayload,
};
pub use intensive_run::{IntensiveRun, IntensiveRunState};
pub use mock_paper::{PaperChoice, paper_part_count};
pub use practice_context::PracticeContext;
pub use sentence_words::SentenceWords;
pub use spelling_run::{SpellingRun, SpellingRunState};
pub use writing_run::{WritingRun, WritingRunState};

use mock_paper::{draw_paper, paper_choices};
use persistent_write::PersistentWrite;
use sentence_tracker::sentence_at;
use spelling_drill::{SpellingDrill, SpellingEntry};
