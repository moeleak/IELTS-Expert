//! The structure of the raw JSON in `data/`, declaring only the fields in use.

use ielts_core::Num;
use serde::{Deserialize, Deserializer};

/// For texts that are missing, null or empty with the same meaning.
fn optional_text<'de, D: Deserializer<'de>>(json: D) -> Result<String, D::Error> {
    Option::deserialize(json).map(Option::unwrap_or_default)
}

#[derive(Deserialize)]
pub struct RawResponse<T> {
    pub data: T,
}

#[derive(Deserialize)]
pub struct RawList<T> {
    pub list: Vec<T>,
}

#[derive(Deserialize)]
pub struct RawAlbum {
    pub id: String,
    pub title: String,
    pub channel: Option<String>,
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct RawAlbumUnit {
    id: Option<String>,
    unit_id: Option<String>,
    pub average_accuracy: Option<f64>,
}

impl RawAlbumUnit {
    pub fn id(&self) -> Option<&String> {
        self.unit_id.as_ref().or(self.id.as_ref())
    }
}

#[derive(Deserialize)]
pub struct RawIndex {
    pub units: Vec<RawIndexUnit>,
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct RawIndexUnit {
    pub unit_id: String,
    pub channel: String,
    pub title: String,
    pub title_zh: Option<String>,
    pub parts: Vec<RawIndexPart>,
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct RawIndexPart {
    pub part_no: Option<String>,
}

#[derive(Deserialize)]
pub struct RawExam {
    pub id: String,
    pub channel: String,
    pub title: String,
    pub parts: Vec<RawExamPart>,
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct RawExamPart {
    pub title: Option<String>,
    pub label: String,
    #[serde(default, deserialize_with = "optional_text")]
    pub description: String,
    pub article: Option<String>,
    pub article_json: Option<String>,
    pub audio_url: Option<String>,
    pub groups: Vec<RawGroup>,
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct RawGroup {
    pub id: String,
    #[serde(rename = "type")]
    pub kind: String,
    pub q_range: String,
    pub description: String,
    #[serde(default, deserialize_with = "optional_text")]
    pub content_html: String,
    #[serde(default, deserialize_with = "optional_text")]
    pub image_url: String,
    #[serde(default, deserialize_with = "optional_text")]
    pub title: String,
    #[serde(default, deserialize_with = "optional_text")]
    pub subtitle: String,
    pub reuse: Option<String>,
    pub options: Option<Vec<RawOption>>,
    pub questions: Vec<RawQuestion>,
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct RawOption {
    pub option_num: String,
    #[serde(default, deserialize_with = "optional_text")]
    pub option_content: String,
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct RawQuestion {
    pub id: String,
    pub q_number: String,
    #[serde(default, deserialize_with = "optional_text")]
    pub question: String,
    pub options: Option<Vec<RawOption>>,
    #[serde(default, deserialize_with = "optional_text")]
    pub sentence_index: String,
    pub heading_paragraph_index: Option<Num>,
    pub analyses: Vec<RawAnalysis>,
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct RawAnalysis {
    pub content: String,
    #[serde(default, deserialize_with = "optional_text")]
    pub labels_one: String,
    #[serde(default, deserialize_with = "optional_text")]
    pub labels_two: String,
}

/// The passage or transcript, which the exam holds as JSON inside a string.
#[derive(Deserialize)]
pub struct RawArticle {
    pub title: Option<String>,
    pub segments: Vec<RawSegment>,
}

#[derive(Deserialize)]
pub struct RawSegment {
    pub speaker: Option<RawSpeaker>,
    pub sentences: Vec<RawSentence>,
    pub words: Option<Vec<RawWord>>,
}

impl RawSegment {
    /// The whole paragraph.
    pub fn text(&self) -> String {
        let sentences = self.sentences.iter().map(|sentence| sentence.text.as_str());
        sentences.collect::<Vec<_>>().join(" ")
    }
}

#[derive(Deserialize)]
pub struct RawSpeaker {
    pub id: String,
}

#[derive(Deserialize)]
pub struct RawSentence {
    #[serde(rename = "sentence_index")]
    pub index: Num,
    pub text: String,
    #[serde(rename = "start_time")]
    pub start: Option<f64>,
    #[serde(rename = "end_time")]
    pub end: Option<f64>,
}

#[derive(Deserialize)]
pub struct RawWord {
    pub text: String,
    #[serde(rename = "start_time")]
    pub start: f64,
    #[serde(rename = "end_time")]
    pub end: f64,
    #[serde(rename = "sentence_index")]
    pub sentence: Num,
}

#[derive(Deserialize)]
pub struct RawAnswers {
    pub details: Vec<RawAnswer>,
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct RawAnswer {
    pub question_id: String,
    pub right_answer: String,
}

#[derive(Deserialize)]
pub struct RawWriting {
    pub unit: RawWritingUnit,
    pub parts: Vec<RawWritingPart>,
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct RawWritingUnit {
    pub id: String,
    pub title: String,
    pub title_zh: Option<String>,
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct RawWritingPart {
    pub article_json: String,
    pub writing_task_type: String,
    pub writing_topic_type: Option<String>,
    pub assets: Option<Vec<RawMedia>>,
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct RawMedia {
    pub rel_key: String,
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct RawSpelling {
    pub unit_id: String,
    pub unit_title: String,
    pub unit_title_zh: Option<String>,
    pub part_no: Option<String>,
    pub items: Vec<RawSpellingItem>,
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct RawSpellingItem {
    pub question_id: String,
    pub number: Num,
    #[serde(default, deserialize_with = "optional_text")]
    pub prompt_prefix: String,
    #[serde(default, deserialize_with = "optional_text")]
    pub prompt_suffix: String,
    pub answer_word: String,
    pub accepted_answers: Option<Vec<String>>,
    pub answer_gloss_zh: Option<String>,
    pub translation_zh: Option<String>,
    #[serde(default, deserialize_with = "optional_text")]
    pub answer_audio_url: String,
    #[serde(default, deserialize_with = "optional_text")]
    pub sentence_audio_url: String,
}

#[derive(Deserialize)]
pub struct RawGuidance {
    pub clips: Vec<RawClip>,
}

#[derive(Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct RawClip {
    pub slot_key: String,
    pub rel_key: String,
}
