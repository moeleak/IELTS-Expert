use serde::{Deserialize, Serialize};

use super::Subject;
use super::json::{number, optional_number};
use crate::Num;

#[derive(
    Debug, Clone, Copy, PartialEq, Eq, Hash, PartialOrd, Ord, Serialize, Deserialize, uniffi::Enum,
)]
#[serde(rename_all = "camelCase")]
pub enum WritingCategory {
    DataChart,
    Map,
    Process,
    Diagram,
    Opinion,
    Discussion,
    Report,
    Mixed,
    Comparison,
    AdvantageDisadvantage,
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize, uniffi::Record)]
#[serde(rename_all = "camelCase")]
pub struct WritingTask {
    pub id: String,
    pub title: String,
    pub title_zh: Option<String>,
    /// Task 1 or Task 2.
    #[serde(deserialize_with = "number")]
    pub task: Num,
    pub category: WritingCategory,
    pub topic: Option<String>,
    pub prompt: Vec<String>,
    pub image: Option<String>,
}

#[uniffi::export]
impl WritingTask {
    pub fn minutes(&self) -> Num {
        if self.task == 1 { 20 } else { 40 }
    }

    pub fn minimum_words(&self) -> Num {
        if self.task == 1 { 150 } else { 250 }
    }
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize, uniffi::Record)]
#[serde(rename_all = "camelCase")]
pub struct SpellingSet {
    pub id: String,
    pub title: String,
    pub title_zh: Option<String>,
    #[serde(default, deserialize_with = "optional_number")]
    pub part: Option<Num>,
    pub items: Vec<SpellingItem>,
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize, uniffi::Record)]
#[serde(rename_all = "camelCase")]
pub struct SpellingItem {
    pub id: String,
    #[serde(deserialize_with = "number")]
    pub number: Num,
    pub prefix: String,
    pub suffix: String,
    pub answers: Vec<String>,
    pub meaning: Option<String>,
    pub translation: Option<String>,
    pub word_audio: Option<String>,
    pub sentence_audio: Option<String>,
}

/// A recall document with only the answer sentences or a summary.
#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize, uniffi::Record)]
#[serde(rename_all = "camelCase")]
pub struct RecallDocument {
    pub id: String,
    pub subject: Subject,
    pub title: String,
    pub title_zh: Option<String>,
    #[serde(default, deserialize_with = "optional_number")]
    pub part: Option<Num>,
    pub sections: Vec<RecallSection>,
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize, uniffi::Record)]
pub struct RecallSection {
    pub title: Option<String>,
    pub entries: Vec<RecallEntry>,
}

/// English and its translation; only one of them when the source has no counterpart.
#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize, uniffi::Record)]
pub struct RecallEntry {
    pub english: Option<String>,
    pub chinese: Option<String>,
}
