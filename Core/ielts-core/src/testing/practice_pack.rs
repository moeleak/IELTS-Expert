use std::path::Path;

use super::{completion, group, manifest, question, unit};
use crate::Num;
use crate::format::{PackEntryKind, PackWriter, path};
use crate::model::{
    Album, Catalog, DrillSummary, ExamSummary, ExamUnit, PackCounts, PackManifest, Question,
    QuestionKind, SpellingItem, SpellingSet, Subject, Transcript, TranscriptSegment,
    TranscriptSentence, TranscriptWord, WritingCategory, WritingSummary, WritingTask, json,
};

/// MP3 data with a constant rate, which plays for this many seconds.
pub fn sound(seconds: usize) -> Vec<u8> {
    let mut data = vec![0; seconds * 16_000];
    data[..4].copy_from_slice(&[0xFF, 0xFB, 0x90, 0x00]);
    data
}

/// Sentences from their index, start and end.
pub fn transcript(sentences: &[(Num, Num, Num)]) -> Transcript {
    let word = |text: String, start, end| TranscriptWord { text, start, end };
    let sentences = sentences
        .iter()
        .map(|&(index, start, end)| TranscriptSentence {
            index,
            text: format!("Sentence {index}."),
            start,
            end,
            words: vec![
                word("Sentence".into(), start, start + 400),
                word(format!("{index}."), start + 500, end),
            ],
        });
    Transcript {
        segments: vec![TranscriptSegment {
            speaker: 0,
            sentences: sentences.collect(),
        }],
    }
}

pub fn spelling_item(word: &str, word_audio: Option<&str>) -> SpellingItem {
    SpellingItem {
        id: word.into(),
        number: 1,
        prefix: String::new(),
        suffix: String::new(),
        answers: vec![word.into()],
        meaning: None,
        translation: None,
        word_audio: word_audio.map(String::from),
        sentence_audio: None,
    }
}

/// Writes a pack with two reading units (r1: questions 1–2, r2: 3–4), two listening units of 10 and 20 seconds (l1: 1–2, l2: 3–4), both writing tasks, a spelling set and the opening and ending of a mock exam (4 and 6 seconds).
pub fn write_practice_pack(file: &Path, pack_id: &str, version: &str) {
    let exam = |id: &str, subject, part, questions| ExamUnit {
        subject,
        part,
        audio: (subject == Subject::Listening).then(|| format!("media/{id}.mp3")),
        ..unit(id, vec![group(&format!("{id}g"), completion(), questions)])
    };
    let with_evidence = |question, sentences: &[Num]| Question {
        evidence: Some(sentences.into()),
        ..question
    };
    let (reading, listening) = (Subject::Reading, Subject::Listening);
    let (tea, milk) = (question(1, &["tea"]), question(2, &["milk"]));
    let (road, town) = (question(3, &["road"]), question(4, &["town"]));
    let units = [
        exam("r1", reading, 1, vec![tea.clone(), milk.clone()]),
        exam("r2", reading, 2, vec![road.clone(), town.clone()]),
        exam("l1", listening, 1, vec![with_evidence(tea, &[1, 2]), milk]),
        exam("l2", listening, 2, vec![with_evidence(road, &[5]), town]),
    ];
    let task = |id: &str, task, title: &str, category, prompt: &str| WritingTask {
        id: id.into(),
        title: title.into(),
        title_zh: None,
        task,
        category,
        topic: None,
        prompt: vec![prompt.into()],
        image: None,
    };
    let (chart, opinion) = (WritingCategory::DataChart, WritingCategory::Opinion);
    let tasks = [
        task("w1", 1, "A chart", chart, "Summarise the chart."),
        task("w2", 2, "An essay", opinion, "Do you agree?"),
    ];
    let spelling = SpellingSet {
        id: "s1".into(),
        title: "Words".into(),
        title_zh: None,
        part: None,
        items: vec![
            spelling_item("France", Some("media/word.mp3")),
            spelling_item("director", None),
        ],
    };

    let mut writer = PackWriter::new(file).unwrap();
    let mut add = |data: &[u8], path: &str, kind| writer.add(data, path, kind).unwrap();
    for (name, seconds) in [
        ("intro", 4),
        ("l1", 10),
        ("l2", 20),
        ("outro", 6),
        ("word", 1),
    ] {
        let path = format!("media/{name}.mp3");
        add(&sound(seconds), &path, PackEntryKind::Audio);
    }
    let mut add = |data: Vec<u8>, path: String| add(&data, &path, PackEntryKind::Json);
    for unit in &units {
        add(json::write(unit), path::exam(&unit.id));
    }
    let first = transcript(&[(0, 500, 2000), (1, 3000, 4000), (2, 5000, 6000)]);
    let second = transcript(&[(4, 1000, 2000), (5, 12_000, 14_000)]);
    add(json::write(&first), path::transcript("l1"));
    add(json::write(&second), path::transcript("l2"));
    for task in &tasks {
        add(json::write(task), path::writing(&task.id));
    }
    add(json::write(&spelling), path::spelling("s1"));

    writer.begin_tail();
    let mut add = |data: Vec<u8>, path| writer.add(&data, path, PackEntryKind::Json).unwrap();
    add(json::write(&catalog(&units, &tasks)), path::CATALOG);
    let manifest = PackManifest {
        pack_id: pack_id.into(),
        counts: PackCounts {
            listening: 2,
            reading: 2,
            writing: 2,
            spelling: 1,
            recall: 0,
            questions: 8,
            media: 5,
        },
        ..manifest(version)
    };
    add(json::write(&manifest), path::MANIFEST);
    writer.finish().unwrap();
}

fn catalog(units: &[ExamUnit], tasks: &[WritingTask]) -> Catalog {
    let drill = |id: &str, subject, title: &str, item_count| DrillSummary {
        id: id.into(),
        subject,
        title: title.into(),
        title_zh: None,
        part: None,
        item_count,
    };
    let exams = units.iter().map(|unit| ExamSummary {
        id: unit.id.clone(),
        subject: unit.subject,
        title: unit.title.clone(),
        title_zh: None,
        part: unit.part,
        question_count: 2,
        kinds: vec![QuestionKind::Completion],
        average_accuracy: None,
        media: unit.audio.iter().cloned().collect(),
    });
    let writing = tasks.iter().map(|task| WritingSummary {
        id: task.id.clone(),
        title: task.title.clone(),
        title_zh: None,
        task: task.task,
        category: task.category,
        topic: None,
    });
    Catalog {
        albums: vec![Album {
            id: "a1".into(),
            title: "Album".into(),
            subject: Subject::Reading,
            unit_ids: vec!["r2".into()],
        }],
        exams: exams.collect(),
        writing: writing.collect(),
        spelling: vec![drill("s1", Subject::Listening, "Words", 2)],
        recall: vec![drill("c1", Subject::Reading, "Recall", 3)],
        intro_audio: Some("media/intro.mp3".into()),
        outro_audio: Some("media/outro.mp3".into()),
    }
}
