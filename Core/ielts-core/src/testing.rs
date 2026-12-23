//! Helpers for the tests of several modules.

use std::fs;
use std::path::Path;

use crate::Num;
use crate::format::{PackEntryKind, PackHeader, PackWriter, path};
use crate::model::{
    AnswerOption, Catalog, ExamUnit, MatchingContent, PackCounts, PackManifest, Question,
    QuestionBody, QuestionGroup, Subject, json,
};

pub const PACK_ID: &str = "test.pack";

/// The names of all files in a folder, sorted.
pub fn file_names(directory: &Path) -> Vec<String> {
    let files = fs::read_dir(directory).unwrap();
    let mut names: Vec<_> = files
        .map(|file| file.unwrap().file_name().into_string().unwrap())
        .collect();
    names.sort();
    names
}

/// The media depends on a seed, to create a new version where some of the content changed.
pub fn media(seed: u64, count: usize) -> Vec<u8> {
    // Repeats a 4 KB pseudo-random block with its number at the start, so that every block differs.
    let mut state = seed.wrapping_mul(0x9E37_79B9_7F4A_7C15) | 1;
    let mut block = Vec::new();
    for _ in 0..512 {
        state = state
            .wrapping_mul(6_364_136_223_846_793_005)
            .wrapping_add(1_442_695_040_888_963_407);
        block.extend(state.to_le_bytes());
    }
    let mut data = Vec::new();
    while data.len() < count {
        block[..4].copy_from_slice(&(data.len() as u32).to_le_bytes());
        data.extend_from_slice(&block);
    }
    data.truncate(count);
    data
}

pub fn manifest(version: &str) -> PackManifest {
    PackManifest {
        pack_id: PACK_ID.into(),
        content_version: version.into(),
        schema_version: PackManifest::CURRENT_SCHEMA,
        title: "Test".into(),
        created_at: String::new(),
        counts: PackCounts::default(),
    }
}

/// Writes a small pack with two sounds, which `media` replaces, and an empty catalog.
pub fn write_pack(file: &Path, version: &str, media: Option<&[(&str, Vec<u8>)]>) -> PackHeader {
    let standard = [
        ("media/a.mp3", self::media(1, 5000)),
        ("media/b.png", self::media(2, 33)),
    ];
    let mut writer = PackWriter::new(file).unwrap();
    let mut add = |data: &[u8], path, kind| writer.add(data, path, kind).unwrap();
    for (path, data) in media.unwrap_or(&standard) {
        add(data, path, PackEntryKind::Audio);
    }
    writer.begin_tail();
    let mut add = |data: Vec<u8>, path| writer.add(&data, path, PackEntryKind::Json).unwrap();
    add(json::write(&Catalog::default()), path::CATALOG);
    add(json::write(&manifest(version)), path::MANIFEST);
    writer.finish().unwrap()
}

pub fn question(number: Num, answers: &[&str]) -> Question {
    Question {
        id: format!("q{number}"),
        number,
        prompt: vec![],
        options: vec![],
        answers: answers.iter().copied().map(String::from).collect(),
        explanations: vec![],
        evidence: None,
        paragraph: None,
    }
}

pub fn group(id: &str, body: QuestionBody, questions: Vec<Question>) -> QuestionGroup {
    QuestionGroup {
        id: id.into(),
        range: String::new(),
        instructions: vec![],
        title: None,
        subtitle: None,
        body,
        questions,
    }
}

/// Options whose texts are their labels.
pub fn options(labels: &[&str]) -> Vec<AnswerOption> {
    let options = labels.iter().map(|label| AnswerOption {
        label: (*label).into(),
        text: (*label).into(),
    });
    options.collect()
}

pub fn completion() -> QuestionBody {
    QuestionBody::Completion {
        content: vec![],
        image: None,
    }
}

pub fn matching(reusable: bool, headings: bool) -> QuestionBody {
    let content = MatchingContent {
        content: vec![],
        options: options(&["A", "B", "C"]),
        reusable,
        headings,
        image: None,
    };
    QuestionBody::Matching { content }
}

/// A reading unit without a passage.
pub fn unit(id: &str, groups: Vec<QuestionGroup>) -> ExamUnit {
    ExamUnit {
        id: id.into(),
        subject: Subject::Reading,
        title: format!("Unit {id}"),
        title_zh: None,
        part: 1,
        instructions: vec![],
        passage: None,
        audio: None,
        groups,
    }
}
