//! The content of a question pack, as it is stored in its JSON files.
//!
//! A missing field or an unexpected null is an error: a question that lost its answers must not look like one without answers. Unknown fields are ignored, because later versions may add some.

mod catalog;
mod exam_unit;
pub mod json;
mod practice;
mod rich_text;
mod transcript;

pub use catalog::{
    Album, Catalog, DrillSummary, ExamSummary, PackCounts, PackManifest, QuestionKind, Subject,
    WritingSummary,
};
pub use exam_unit::{
    AnswerOption, EvidenceRange, ExamUnit, Explanation, ExplanationKind, MatchingContent,
    ParagraphRole, Passage, PassageParagraph, PassageSentence, Question, QuestionBody,
    QuestionGroup,
};
pub use practice::{
    RecallDocument, RecallEntry, RecallSection, SpellingItem, SpellingSet, WritingCategory,
    WritingTask,
};
pub use rich_text::{
    Block, BlockTable, BlockText, Inline, InlineStyle, TableCell, block_blanks, inline_blanks,
    plain_text,
};
pub use transcript::{Transcript, TranscriptSegment, TranscriptSentence, TranscriptWord};
