use serde::{Deserialize, Serialize};

use super::json::{number, optional_number, optional_numbers};
use super::{Block, Inline, QuestionKind, Subject};
use crate::Num;

/// A listening or reading unit, equal to one part or passage of the real exam.
#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize, uniffi::Record)]
#[serde(rename_all = "camelCase")]
pub struct ExamUnit {
    pub id: String,
    pub subject: Subject,
    pub title: String,
    pub title_zh: Option<String>,
    #[serde(deserialize_with = "number")]
    pub part: Num,
    pub instructions: Vec<Inline>,
    /// Reading only. Listening transcripts are in `transcripts/`.
    pub passage: Option<Passage>,
    /// Listening only; a path inside the pack.
    pub audio: Option<String>,
    pub groups: Vec<QuestionGroup>,
}

impl ExamUnit {
    pub fn questions(&self) -> impl Iterator<Item = &Question> {
        self.groups.iter().flat_map(|group| &group.questions)
    }
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize, uniffi::Record)]
pub struct Passage {
    pub title: String,
    pub paragraphs: Vec<PassageParagraph>,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Serialize, Deserialize, uniffi::Enum)]
#[serde(rename_all = "camelCase")]
pub enum ParagraphRole {
    Body,
    /// An introduction, subheading or footnote, without sentence indexes.
    Note,
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize, uniffi::Record)]
pub struct PassageParagraph {
    pub role: ParagraphRole,
    /// The letter of the paragraph, such as "A".
    pub label: Option<String>,
    pub sentences: Vec<PassageSentence>,
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize, uniffi::Record)]
pub struct PassageSentence {
    /// Used by explanations to find the text; null in paragraphs that were added back.
    #[serde(default, deserialize_with = "optional_number")]
    pub index: Option<Num>,
    pub text: String,
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize, uniffi::Record)]
pub struct QuestionGroup {
    pub id: String,
    pub range: String,
    pub instructions: Vec<Inline>,
    pub title: Option<String>,
    pub subtitle: Option<String>,
    pub body: QuestionBody,
    pub questions: Vec<Question>,
}

impl QuestionGroup {
    pub fn kind(&self) -> QuestionKind {
        match &self.body {
            QuestionBody::Completion { .. } => QuestionKind::Completion,
            QuestionBody::SingleChoice { judgement: true } => QuestionKind::Judgement,
            QuestionBody::SingleChoice { judgement: false } => QuestionKind::SingleChoice,
            QuestionBody::MultiChoice { .. } => QuestionKind::MultiChoice,
            QuestionBody::Matching { content } if content.headings => QuestionKind::Headings,
            QuestionBody::Matching { .. } => QuestionKind::Matching,
            QuestionBody::Labelling { image: None, .. } => QuestionKind::ParagraphLocating,
            QuestionBody::Labelling { .. } => QuestionKind::Labelling,
        }
    }

    pub fn image(&self) -> Option<&str> {
        match &self.body {
            QuestionBody::Completion { image, .. } | QuestionBody::Labelling { image, .. } => {
                image.as_deref()
            }
            QuestionBody::Matching { content } => content.image.as_deref(),
            QuestionBody::SingleChoice { .. } | QuestionBody::MultiChoice { .. } => None,
        }
    }
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize, uniffi::Enum)]
#[serde(tag = "type", rename_all = "camelCase")]
pub enum QuestionBody {
    Completion {
        content: Vec<Block>,
        image: Option<String>,
    },
    /// The options are in [`Question::options`]. `judgement` covers TRUE / FALSE / NOT GIVEN and similar.
    SingleChoice {
        #[serde(default)]
        judgement: bool,
    },
    MultiChoice {
        stem: Vec<Inline>,
        options: Vec<AnswerOption>,
    },
    Matching {
        #[serde(rename = "matching")]
        content: MatchingContent,
    },
    /// A map question with an image; without one, "which paragraph contains the following information".
    Labelling {
        image: Option<String>,
        options: Vec<AnswerOption>,
    },
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize, uniffi::Record)]
pub struct MatchingContent {
    pub content: Vec<Block>,
    pub options: Vec<AnswerOption>,
    pub reusable: bool,
    /// Matching headings; the gaps are shown above the paragraphs.
    pub headings: bool,
    pub image: Option<String>,
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize, uniffi::Record)]
pub struct AnswerOption {
    pub label: String,
    pub text: String,
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize, uniffi::Record)]
pub struct Question {
    pub id: String,
    #[serde(deserialize_with = "number")]
    pub number: Num,
    pub prompt: Vec<Inline>,
    /// Single choice only; other kinds share the options of the group.
    pub options: Vec<AnswerOption>,
    /// Any match is correct. For choices, these are option labels.
    pub answers: Vec<String>,
    pub explanations: Vec<Explanation>,
    /// The first and last index of the sentences with the answer, inclusive.
    #[serde(default, deserialize_with = "optional_numbers")]
    pub evidence: Option<Vec<Num>>,
    /// For heading questions, the index into the paragraphs of the passage.
    #[serde(default, deserialize_with = "optional_number")]
    pub paragraph: Option<Num>,
}

/// The indexes of the first and the last sentence with the answer.
#[derive(Debug, Clone, Copy, PartialEq, Eq, uniffi::Record)]
pub struct EvidenceRange {
    pub first: Num,
    pub last: Num,
}

#[uniffi::export]
impl Question {
    pub fn evidence_range(&self) -> Option<EvidenceRange> {
        let evidence = self.evidence.as_deref()?;
        let (first, last) = (*evidence.first()?, *evidence.last()?);
        (first <= last).then_some(EvidenceRange { first, last })
    }
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, Serialize, Deserialize, uniffi::Enum)]
#[serde(rename_all = "camelCase")]
pub enum ExplanationKind {
    Analysis,
    Quote,
    Trap,
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize, uniffi::Record)]
pub struct Explanation {
    pub kind: ExplanationKind,
    pub text: String,
}

#[cfg(test)]
mod tests {
    use serde_json::{Value, from_str, to_value};

    use super::*;
    use crate::model::{block_blanks, json};

    /// A group with everything that needs its own code.
    const GROUP: &str = r#"
        {"body":{"content":[{"text":{"bullet":"•","centered":true,"indent":2,"inlines":[{"style":3,"text":"a"},{"break":true},{"blank":3}]}},
          {"box":[{"table":{"bordered":true,"rows":[[{"blocks":[],"columnSpan":2,"isHeader":true,"rowSpan":3}]]}}]}],"image":"media/x.png","type":"completion"},
         "id":"g","instructions":[],"questions":[{"answers":["x"],"evidence":[2,4],"explanations":[{"kind":"trap","text":"t"}],"id":"q","number":3,"options":[],"paragraph":1,"prompt":[]}],"range":"3"}
    "#;

    fn is_unchanged(json: &str) -> bool {
        let group: QuestionGroup = from_str(json).unwrap();
        let sorted = json::write(&from_str::<Value>(json).unwrap());
        json::write(&group) == sorted
    }

    #[test]
    fn groups_keep_all_their_fields() {
        assert!(is_unchanged(GROUP));
        let group: QuestionGroup = from_str(GROUP).unwrap();
        assert_eq!(group.kind(), QuestionKind::Completion);
        assert_eq!(group.image(), Some("media/x.png"));
        let evidence = EvidenceRange { first: 2, last: 4 };
        assert_eq!(group.questions[0].evidence_range(), Some(evidence));
        let QuestionBody::Completion { content, .. } = &group.body else {
            panic!("not a completion");
        };
        assert_eq!(block_blanks(content), [3]);
    }

    #[test]
    fn every_kind_of_group_is_known() {
        for (body, kind) in [
            (
                r#"{"type":"singleChoice","judgement":true}"#,
                QuestionKind::Judgement,
            ),
            (
                r#"{"type":"singleChoice","judgement":false}"#,
                QuestionKind::SingleChoice,
            ),
            (
                r#"{"type":"multiChoice","stem":[{"text":"s"}],"options":[{"label":"A","text":"x"}]}"#,
                QuestionKind::MultiChoice,
            ),
            (
                r#"{"type":"matching","matching":{"content":[],"options":[],"reusable":true,"headings":false}}"#,
                QuestionKind::Matching,
            ),
            (
                r#"{"type":"matching","matching":{"content":[],"options":[],"reusable":false,"headings":true,"image":"i"}}"#,
                QuestionKind::Headings,
            ),
            (
                r#"{"type":"labelling","options":[]}"#,
                QuestionKind::ParagraphLocating,
            ),
            (
                r#"{"type":"labelling","options":[],"image":"media/m.png"}"#,
                QuestionKind::Labelling,
            ),
        ] {
            let json = format!(
                r#"{{"id":"g","range":"1","instructions":[],"questions":[],"body":{body}}}"#
            );
            assert!(is_unchanged(&json), "{body}");
            assert_eq!(from_str::<QuestionGroup>(&json).unwrap().kind(), kind);
        }
    }

    /// An older app must not show a question without its answers or options.
    #[test]
    fn missing_or_unknown_content_is_an_error() {
        for (original, change) in [
            (r#""answers":["x"],"#, ""),
            (r#""answers":["x"]"#, r#""answers":null"#),
            (r#""kind":"trap""#, r#""kind":"other""#),
            (r#""kind":"trap""#, r#""kind":2"#),
            (r#""type":"completion""#, r#""type":"essay""#),
            (r#","type":"completion""#, ""),
            (r#""number":3"#, r#""number":"3""#),
            (r#""number":3"#, r#""number":3.5"#),
            (r#""number":3"#, r#""number":3000000000"#),
            (r#""evidence":[2,4]"#, r#""evidence":[2,null]"#),
            (r#"{"blank":3}"#, r#"{"video":3}"#),
            (r#"{"blank":3}"#, r#"{"blank":"3"}"#),
            (r#"{"blank":3}"#, r#"{"blank":null}"#),
            (r#"{"box":"#, r#"{"video":"#),
        ] {
            assert!(GROUP.contains(original), "{original}");
            let json = GROUP.replace(original, change);
            assert!(from_str::<QuestionGroup>(&json).is_err(), "{change}");
        }
    }

    #[test]
    fn unknown_fields_and_empty_optional_fields_are_ignored() {
        let group: QuestionGroup = from_str(GROUP).unwrap();
        for (original, change) in [
            (r#""id":"g""#, r#""id":"g","title":null,"later":{"a":[1]}"#),
            (r#""type":"completion""#, r#""type":"completion","later":1"#),
            (r#"{"blank":3}"#, r#"{"blank":3,"text":null,"later":1}"#),
            (r#"{"break":true}"#, r#"{"break":null}"#),
            (r#"{"box":"#, r#"{"text":null,"later":1,"box":"#),
        ] {
            assert!(GROUP.contains(original), "{original}");
            let json = GROUP.replace(original, change);
            assert_eq!(from_str::<QuestionGroup>(&json).unwrap(), group, "{change}");
        }
        let choice: QuestionBody = from_str(r#"{"type":"singleChoice"}"#).unwrap();
        assert_eq!(choice, QuestionBody::SingleChoice { judgement: false });
    }

    #[test]
    fn evidence_in_the_wrong_order_is_no_range() {
        let mut question: Question = from_str(
            r#"{"id":"q","number":1,"prompt":[],"options":[],"answers":[],"explanations":[]}"#,
        )
        .unwrap();
        assert!(!to_value(&question).unwrap()["evidence"].is_array());
        for (evidence, range) in [
            (None, None),
            (Some(vec![]), None),
            (Some(vec![3]), Some((3, 3))),
            (Some(vec![3, 9, 4]), Some((3, 4))),
            (Some(vec![4, 3]), None),
        ] {
            question.evidence = evidence;
            let range = range.map(|(first, last)| EvidenceRange { first, last });
            assert_eq!(question.evidence_range(), range);
        }
    }
}
