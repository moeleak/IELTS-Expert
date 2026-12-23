use std::{collections::HashMap, time::SystemTime};

use uuid::Uuid;

use crate::Num;
use crate::grading::estimate_band;
use crate::model::Subject;
use crate::text::TextSpan;

/// A listening or reading attempt, either a single unit or a whole mock exam.
#[derive(Debug, Clone, PartialEq, uniffi::Record)]
pub struct Attempt {
    pub id: Uuid,
    pub pack_id: String,
    pub subject: Subject,
    pub is_mock: bool,
    pub title: String,
    pub unit_ids: Vec<String>,
    pub started_at: SystemTime,
    pub updated_at: SystemTime,
    /// Null while the attempt can be continued.
    pub submitted_at: Option<SystemTime>,
    /// In seconds.
    pub elapsed: f64,
    /// Question number → answer.
    pub responses: HashMap<Num, String>,
    pub flagged: Vec<Num>,
    pub correct: Num,
    pub total: Num,
}

#[uniffi::export]
impl Attempt {
    pub fn is_submitted(&self) -> bool {
        self.submitted_at.is_some()
    }

    pub fn band(&self) -> Option<f64> {
        self.submitted_at?;
        estimate_band(self.subject, self.correct, self.total)
    }
}

/// A mistake. Answering correctly later marks it as mastered; the record is kept.
#[derive(Debug, Clone, PartialEq, uniffi::Record)]
pub struct Mistake {
    pub id: i64,
    pub unit_id: String,
    pub number: Num,
    pub subject: Subject,
    pub wrong_count: Num,
    pub last_wrong_at: SystemTime,
    pub mastered_at: Option<SystemTime>,
    pub last_response: String,
}

#[uniffi::export]
impl Mistake {
    pub fn is_mastered(&self) -> bool {
        self.mastered_at.is_some()
    }
}

/// A highlight or note; its position is stored as UTF-16 offsets within the text.
#[derive(Debug, Clone, PartialEq, uniffi::Record)]
pub struct Annotation {
    pub id: i64,
    pub unit_id: String,
    /// Where the text is within the unit.
    pub anchor: String,
    pub range: TextSpan,
    /// Null for a highlight.
    pub note: Option<String>,
    /// The quoted text, shown in the list of notes. Empty for annotations of version 1.0 on the Mac, which didn't store it.
    pub quote: String,
    pub created_at: SystemTime,
}

/// An essay. A draft isn't submitted and there is at most one per task; the others are previous versions.
#[derive(Debug, Clone, PartialEq, uniffi::Record)]
pub struct Essay {
    pub id: Uuid,
    pub pack_id: String,
    pub unit_id: String,
    pub text: String,
    pub started_at: SystemTime,
    pub updated_at: SystemTime,
    pub submitted_at: Option<SystemTime>,
    /// In seconds.
    pub elapsed: f64,
    pub is_mock: bool,
}

#[uniffi::export]
impl Essay {
    pub fn is_submitted(&self) -> bool {
        self.submitted_at.is_some()
    }
}

/// The result of a single word in the spelling drill.
#[derive(Debug, Clone, PartialEq, Eq, uniffi::Record)]
pub struct SpellingRecord {
    pub unit_id: String,
    pub item_id: String,
    pub attempts: Num,
    pub mistakes: Num,
    pub is_mastered: bool,
}

/// Each number grows when records of its kind have changed, so that a screen reads only what it shows, and only when there is something new.
#[derive(Debug, Clone, Copy, Default, PartialEq, Eq, uniffi::Record)]
pub struct RecordRevisions {
    pub attempts: u64,
    pub mistakes: u64,
    pub annotations: u64,
    pub essays: u64,
    pub spelling: u64,
    /// Grows when records could not be saved or read. The message is in [`super::RecordDatabase::last_failure`].
    pub failures: u64,
}
