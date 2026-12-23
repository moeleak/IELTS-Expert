//! Expected results of the rules that decide about answers, bands, words and versions. They were written by the first version of the app, so that no rule changes unnoticed.

use std::fs;
use std::path::Path;

use ielts_core::Num;
use ielts_core::grading::{answer_matcher, estimate_band};
use ielts_core::model::{ExamUnit, Subject};
use ielts_core::practice::{DictationState, DictationWord, compare_dictation};
use ielts_core::text::{ReadingOrder, count_words};
use ielts_core::update::{AppRelease, SemanticVersion};
use serde::Deserialize;
use serde::de::DeserializeOwned;

fn cases<T: DeserializeOwned>(name: &str) -> Vec<T> {
    let folder = Path::new(env!("CARGO_MANIFEST_DIR")).join("tests/vectors");
    let json = fs::read(folder.join(format!("{name}.json"))).unwrap();
    let cases: Vec<T> = serde_json::from_slice(&json).unwrap();
    assert!(!cases.is_empty());
    cases
}

#[test]
fn answers() {
    #[derive(Deserialize)]
    #[serde(rename_all = "camelCase")]
    struct Case {
        response: String,
        accepted: Vec<String>,
        normalized: String,
        is_correct: bool,
    }
    for case in cases::<Case>("answers") {
        let is_correct = answer_matcher::matches(&case.response, &case.accepted);
        let normalized = answer_matcher::normalize(&case.response);
        assert_eq!(normalized, case.normalized, "{}", case.response);
        assert_eq!(is_correct, case.is_correct, "{}", case.response);
    }
}

#[test]
fn bands() {
    #[derive(Deserialize)]
    struct Case {
        subject: Subject,
        total: Num,
        /// For 0, 1, 2… correct answers; -1 without an estimate.
        bands: Vec<f64>,
    }
    for Case {
        subject,
        total,
        bands,
    } in cases("bands")
    {
        let actual = (0..=total).map(|correct| estimate_band(subject, correct, total));
        let actual: Vec<_> = actual.map(|band| band.unwrap_or(-1.0)).collect();
        assert_eq!(actual, bands, "{subject:?} {total}");
    }
}

#[test]
fn words() {
    #[derive(Deserialize)]
    struct Case {
        text: String,
        count: Num,
    }
    for case in cases::<Case>("words") {
        assert_eq!(count_words(&case.text), case.count, "{}", case.text);
    }
}

#[test]
fn dictation() {
    #[derive(Deserialize)]
    struct Case {
        input: String,
        reference: String,
        missed: usize,
        extra: usize,
    }
    fn letters(text: &str) -> String {
        let composed = answer_matcher::normalize(text).to_uppercase();
        composed.chars().filter(|c| c.is_alphanumeric()).collect()
    }
    fn without(words: &[DictationWord], state: DictationState) -> String {
        let words = words.iter().filter(|word| word.state != state);
        words.map(|word| letters(&word.text)).collect()
    }
    for case in cases::<Case>("dictation") {
        let words = compare_dictation(&case.input, &case.reference);
        // Without the extra words it is the sentence, and without the missed ones it is what was typed.
        let (reference, input) = (letters(&case.reference), letters(&case.input));
        assert_eq!(without(&words, DictationState::Extra), reference);
        assert_eq!(without(&words, DictationState::Missed), input);
        let count = |state| words.iter().filter(|word| word.state == state).count();
        let actual = (count(DictationState::Missed), count(DictationState::Extra));
        assert_eq!(actual, (case.missed, case.extra), "{}", case.input);
    }
}

#[test]
fn versions() {
    #[derive(Deserialize)]
    struct Case {
        version: String,
        other: String,
        /// "<", "=" or ">"; empty when one of them is not a version.
        order: String,
    }
    for case in cases::<Case>("versions") {
        let versions = (
            case.version.parse::<SemanticVersion>(),
            case.other.parse::<SemanticVersion>(),
        );
        let order = match versions {
            (Ok(version), Ok(other)) if version < other => "<",
            (Ok(version), Ok(other)) if version == other => "=",
            (Ok(_), Ok(_)) => ">",
            _ => "",
        };
        assert_eq!(order, case.order, "{} {}", case.version, case.other);
    }
}

#[test]
fn release_notes() {
    #[derive(Deserialize)]
    struct Case {
        body: String,
        changes: String,
    }
    for case in cases::<Case>("releaseNotes") {
        let release = AppRelease {
            tag: "v1".into(),
            notes: Some(case.body),
            is_draft: false,
            is_prerelease: false,
            assets: vec![],
        };
        assert_eq!(release.changes(), case.changes);
    }
}

#[test]
fn reading_order() {
    #[derive(Debug, Clone, PartialEq, Deserialize)]
    struct Position {
        anchor: String,
        location: Num,
    }
    #[derive(Deserialize)]
    struct Case {
        /// Null for a writing task.
        unit: Option<ExamUnit>,
        positions: Vec<Position>,
        sorted: Vec<Position>,
    }
    for mut case in cases::<Case>("readingOrder") {
        let order = ReadingOrder::new(case.unit.as_ref());
        case.positions
            .sort_by(|a, b| order.compare((&a.anchor, a.location), (&b.anchor, b.location)));
        assert_eq!(case.positions, case.sorted);
    }
}
