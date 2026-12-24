use serde::{Deserialize, Serialize};

use super::WritingCategory;
use super::json::{number, optional_number};
use crate::Num;

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize, uniffi::Record)]
#[serde(rename_all = "camelCase")]
pub struct PackManifest {
    /// Stays the same when the pack is rebuilt; records are linked by it.
    #[serde(rename = "packID")]
    pub pack_id: String,
    pub content_version: String,
    #[serde(deserialize_with = "number")]
    pub schema_version: Num,
    pub title: String,
    pub created_at: String,
    pub counts: PackCounts,
}

impl PackManifest {
    pub const CURRENT_SCHEMA: Num = 1;
}

#[derive(Debug, Clone, Copy, Default, PartialEq, Eq, Serialize, Deserialize, uniffi::Record)]
pub struct PackCounts {
    #[serde(deserialize_with = "number")]
    pub listening: Num,
    #[serde(deserialize_with = "number")]
    pub reading: Num,
    #[serde(deserialize_with = "number")]
    pub writing: Num,
    #[serde(deserialize_with = "number")]
    pub spelling: Num,
    #[serde(deserialize_with = "number")]
    pub recall: Num,
    #[serde(deserialize_with = "number")]
    pub questions: Num,
    #[serde(deserialize_with = "number")]
    pub media: Num,
}

#[derive(
    Debug, Clone, Copy, PartialEq, Eq, Hash, PartialOrd, Ord, Serialize, Deserialize, uniffi::Enum,
)]
#[serde(rename_all = "camelCase")]
pub enum Subject {
    Listening,
    Reading,
    Writing,
}

#[derive(
    Debug, Clone, Copy, PartialEq, Eq, Hash, PartialOrd, Ord, Serialize, Deserialize, uniffi::Enum,
)]
#[serde(rename_all = "camelCase")]
pub enum QuestionKind {
    Completion,
    SingleChoice,
    Judgement,
    MultiChoice,
    Matching,
    Headings,
    Labelling,
    ParagraphLocating,
}

/// The catalog read at launch, with only the summaries that lists need.
#[derive(Debug, Clone, Default, PartialEq, Serialize, Deserialize, uniffi::Record)]
#[serde(rename_all = "camelCase")]
pub struct Catalog {
    pub albums: Vec<Album>,
    pub exams: Vec<ExamSummary>,
    pub writing: Vec<WritingSummary>,
    pub spelling: Vec<DrillSummary>,
    pub recall: Vec<DrillSummary>,
    /// The opening of a listening mock exam.
    pub intro_audio: Option<String>,
    /// The ending of a listening mock exam.
    pub outro_audio: Option<String>,
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize, uniffi::Record)]
pub struct Album {
    pub id: String,
    pub title: String,
    pub subject: Subject,
    #[serde(rename = "unitIDs")]
    pub unit_ids: Vec<String>,
}

#[derive(Debug, Clone, PartialEq, Serialize, Deserialize, uniffi::Record)]
#[serde(rename_all = "camelCase")]
pub struct ExamSummary {
    pub id: String,
    pub subject: Subject,
    pub title: String,
    pub title_zh: Option<String>,
    #[serde(deserialize_with = "number")]
    pub part: Num,
    #[serde(deserialize_with = "number")]
    pub question_count: Num,
    pub kinds: Vec<QuestionKind>,
    /// The average accuracy given by the original data, 0–100.
    pub average_accuracy: Option<f64>,
    /// The media paths this unit needs, which are downloaded in advance when the pack is online.
    pub media: Vec<String>,
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize, uniffi::Record)]
#[serde(rename_all = "camelCase")]
pub struct WritingSummary {
    pub id: String,
    pub title: String,
    pub title_zh: Option<String>,
    #[serde(deserialize_with = "number")]
    pub task: Num,
    pub category: WritingCategory,
    pub topic: Option<String>,
}

/// The summary shared by spelling and recall lists.
#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize, uniffi::Record)]
#[serde(rename_all = "camelCase")]
pub struct DrillSummary {
    pub id: String,
    pub subject: Subject,
    pub title: String,
    pub title_zh: Option<String>,
    #[serde(default, deserialize_with = "optional_number")]
    pub part: Option<Num>,
    #[serde(deserialize_with = "number")]
    pub item_count: Num,
}
