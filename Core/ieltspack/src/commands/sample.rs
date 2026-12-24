//! Creates a small sample pack with original content that covers every question kind, for development and UI tests without the real data.

use std::f64::consts::PI;
use std::path::Path;

use anyhow::Result;
use ielts_core::Num;
use ielts_core::format::{PackEntryKind, PackWriter, path};
use ielts_core::model::{
    Album, AnswerOption, Block, BlockTable, BlockText, Catalog, ExamSummary, ExamUnit, Explanation,
    ExplanationKind, Inline, InlineStyle, MatchingContent, PackCounts, PackManifest, ParagraphRole,
    Passage, PassageParagraph, PassageSentence, Question, QuestionBody, QuestionGroup,
    RecallDocument, RecallEntry, RecallSection, SpellingItem, SpellingSet, Subject, TableCell,
    Transcript, TranscriptSegment, TranscriptSentence, TranscriptWord, WritingCategory,
    WritingTask,
};

use super::build::add_json;
use crate::arguments::Arguments;
use crate::summary;

const INTRO: &str = "media/sample/intro.wav";
const OUTRO: &str = "media/sample/outro.wav";
const MAP: &str = "media/sample/map.png";
const MAP_IMAGE: &[u8] = include_bytes!("sample_map.png");

pub fn run(mut arguments: Arguments) -> Result<()> {
    let output = std::path::absolute(arguments.required("output file")?)?;
    write(&output)?;
    println!("Created {}", output.display());
    Ok(())
}

pub fn write(output: &Path) -> Result<()> {
    let (readings, listenings) = (readings(), listenings());
    let (writing, spelling, recall) = (writing(), spelling(), recall());
    let mut writer = PackWriter::new(output)?;

    let sounds = listenings
        .iter()
        .zip(1_u8..)
        .map(|(unit, part)| (unit.audio.as_deref(), 8, 275.0 + 55.0 * f64::from(part)));
    let guidance = [(Some(INTRO), 2, 262.0), (Some(OUTRO), 2, 196.0)];
    for (path, seconds, frequency) in sounds.chain(guidance) {
        add_tone(&mut writer, path, seconds, frequency)?;
    }
    writer.add(MAP_IMAGE, MAP, PackEntryKind::Image)?;
    for item in &spelling.items {
        add_tone(&mut writer, item.sentence_audio.as_deref(), 1, 392.0)?;
    }
    for unit in &listenings {
        add_json(&mut writer, &path::transcript(&unit.id), &transcript())?;
    }
    for unit in readings.iter().chain(&listenings) {
        add_json(&mut writer, &path::exam(&unit.id), unit)?;
    }
    for task in &writing {
        add_json(&mut writer, &path::writing(&task.id), task)?;
    }
    add_json(&mut writer, &path::spelling(&spelling.id), &spelling)?;
    add_json(&mut writer, &path::recall(&recall.id), &recall)?;

    writer.begin_tail();
    let exam_ids = |units: &[ExamUnit]| units.iter().map(|unit| unit.id.clone()).collect();
    let catalog = Catalog {
        albums: vec![
            album(
                "listening",
                "样例听力",
                Subject::Listening,
                exam_ids(&listenings),
            ),
            album("reading", "样例阅读", Subject::Reading, exam_ids(&readings)),
            album(
                "writing",
                "样例写作",
                Subject::Writing,
                writing.iter().map(|task| task.id.clone()).collect(),
            ),
        ],
        exams: readings
            .iter()
            .chain(&listenings)
            .map(exam_summary)
            .collect(),
        writing: writing.iter().map(summary::writing).collect(),
        spelling: vec![summary::spelling(&spelling)],
        recall: vec![summary::recall(&recall)],
        intro_audio: Some(INTRO.into()),
        outro_audio: Some(OUTRO.into()),
    };
    add_json(&mut writer, path::CATALOG, &catalog)?;
    let manifest = PackManifest {
        pack_id: "ielts-expert.sample".into(),
        content_version: "1.0".into(),
        schema_version: PackManifest::CURRENT_SCHEMA,
        title: "样例题库".into(),
        created_at: "2026-01-01T00:00:00Z".into(),
        counts: PackCounts {
            listening: listenings.len() as Num,
            reading: readings.len() as Num,
            writing: writing.len() as Num,
            spelling: 1,
            recall: 1,
            questions: catalog.exams.iter().map(|exam| exam.question_count).sum(),
            media: (listenings.len() + 3 + spelling.items.len()) as Num,
        },
    };
    add_json(&mut writer, path::MANIFEST, &manifest)?;
    writer.finish()?;
    Ok(())
}

fn album(id: &str, title: &str, subject: Subject, unit_ids: Vec<String>) -> Album {
    Album {
        id: id.into(),
        title: title.into(),
        subject,
        unit_ids,
    }
}

fn exam_summary(unit: &ExamUnit) -> ExamSummary {
    ExamSummary {
        kinds: unit.groups.iter().map(|group| group.kind()).collect(),
        ..summary::exam(unit, Some(60.0 + unit.part as f64))
    }
}

const PARAGRAPHS: [(&str, [&str; 2]); 4] = [
    (
        "A",
        [
            "Rooftop beekeeping began as a hobby for a handful of city residents.",
            "Within ten years it had spread to more than forty cities.",
        ],
    ),
    (
        "B",
        [
            "Honey from the city often contains pollen from a wider range of plants than honey from farmland.",
            "Parks, gardens and balconies all flower at different times of year.",
        ],
    ),
    (
        "C",
        [
            "Not everyone welcomed the hives.",
            "Some neighbours worried about stings, and councils introduced a permit costing 25 dollars.",
        ],
    ),
    (
        "D",
        [
            "Researchers now use the hives to measure air quality.",
            "Traces of metal in the wax show which streets have the heaviest traffic.",
        ],
    ),
];

fn passage() -> Passage {
    let mut indexes = 0..;
    let paragraphs = PARAGRAPHS.map(|(label, sentences)| PassageParagraph {
        role: ParagraphRole::Body,
        label: Some(label.into()),
        sentences: Vec::from(sentences.map(|text| PassageSentence {
            index: indexes.next(),
            text: text.into(),
        })),
    });
    Passage {
        title: "Bees Above the Streets".into(),
        paragraphs: paragraphs.into(),
    }
}

fn reading(part: Num, title: &str, title_zh: &str, groups: Vec<QuestionGroup>) -> ExamUnit {
    ExamUnit {
        id: format!("sample-r{part}"),
        subject: Subject::Reading,
        title: title.into(),
        title_zh: Some(title_zh.into()),
        part,
        instructions: vec![],
        passage: Some(passage()),
        audio: None,
        groups,
    }
}

fn readings() -> [ExamUnit; 3] {
    let judgement = || options(["TRUE", "FALSE", "NOT GIVEN"].map(|label| (label, label)));
    let judgements = QuestionGroup {
        id: "r1-1".into(),
        range: "Questions 1–3".into(),
        instructions: vec![text(
            "Do the following statements agree with the information in the passage?",
        )],
        title: None,
        subtitle: None,
        body: QuestionBody::SingleChoice { judgement: true },
        questions: vec![
            Question {
                options: judgement(),
                ..question(
                    1,
                    "Rooftop beekeeping was started by large companies.",
                    &["FALSE"],
                    0,
                )
            },
            Question {
                options: judgement(),
                ..question(
                    2,
                    "City honey can contain pollen from many kinds of plants.",
                    &["TRUE"],
                    2,
                )
            },
            Question {
                options: judgement(),
                ..question(
                    3,
                    "City honey is more expensive than farm honey.",
                    &["NOT GIVEN"],
                    2,
                )
            },
        ],
    };
    let cell = |inlines: Vec<Inline>, is_header: bool| TableCell {
        blocks: vec![line(inlines, None)],
        is_header,
        column_span: 1,
        row_span: 1,
    };
    let table = BlockTable {
        bordered: true,
        rows: vec![
            vec![
                cell(vec![text("Topic")], true),
                cell(vec![text("Detail")], true),
            ],
            vec![
                cell(vec![text("Permit")], false),
                cell(vec![text("costs "), blank(4), text(" dollars")], false),
            ],
            vec![
                cell(vec![text("Research")], false),
                cell(
                    vec![text("traces of "), blank(5), text(" in the wax")],
                    false,
                ),
            ],
        ],
    };
    let notes = QuestionGroup {
        id: "r1-2".into(),
        range: "Questions 4–5".into(),
        instructions: vec![
            text("Complete the notes. Write "),
            bold("ONE WORD OR A NUMBER"),
            text("."),
        ],
        title: Some("City hives".into()),
        subtitle: None,
        body: QuestionBody::Completion {
            content: vec![Block::Table { content: table }],
            image: None,
        },
        questions: vec![question(4, "", &["25"], 5), question(5, "", &["metal"], 7)],
    };
    let headings = QuestionGroup {
        id: "r2-1".into(),
        range: "Questions 14–17".into(),
        instructions: vec![text("Choose the correct heading for each paragraph.")],
        title: None,
        subtitle: Some("List of Headings".into()),
        body: QuestionBody::Matching {
            content: MatchingContent {
                content: PARAGRAPHS
                    .iter()
                    .zip(14..)
                    .map(|((label, _), number)| {
                        line(
                            vec![text(&format!("Paragraph {label} ")), blank(number)],
                            None,
                        )
                    })
                    .collect(),
                options: options([
                    ("i", "Objections from residents"),
                    ("ii", "A small pastime grows"),
                    ("iii", "Bees as a scientific tool"),
                    ("iv", "The variety behind the flavour"),
                    ("v", "How to build a hive"),
                ]),
                reusable: false,
                headings: true,
                image: None,
            },
        },
        questions: ["ii", "iv", "i", "iii"]
            .iter()
            .zip(0..)
            .map(|(answer, paragraph)| Question {
                paragraph: Some(paragraph),
                ..question(14 + paragraph, "", &[answer], 2 * paragraph)
            })
            .collect(),
    };
    let locating = QuestionGroup {
        id: "r3-1".into(),
        range: "Questions 27–28".into(),
        instructions: vec![text("Which paragraph contains the following information?")],
        title: None,
        subtitle: None,
        body: QuestionBody::Labelling {
            image: None,
            options: letters("ABCD"),
        },
        questions: vec![
            question(27, "a reference to an official charge", &["C"], 5),
            question(28, "a comparison of two kinds of honey", &["B"], 2),
        ],
    };
    let uses = QuestionGroup {
        id: "r3-2".into(),
        range: "Questions 29–30".into(),
        instructions: vec![text("Choose "), bold("TWO"), text(" letters, A–D.")],
        title: None,
        subtitle: None,
        body: QuestionBody::MultiChoice {
            stem: vec![text("Which TWO uses of the hives are mentioned?")],
            options: options([
                ("A", "producing honey"),
                ("B", "heating homes"),
                ("C", "measuring air quality"),
                ("D", "attracting birds"),
            ]),
        },
        questions: vec![question(29, "", &["A"], 2), question(30, "", &["C"], 6)],
    };
    [
        reading(
            1,
            "Bees Above the Streets",
            "屋顶上的蜜蜂",
            vec![judgements, notes],
        ),
        reading(2, "City Hives", "城市蜂箱", vec![headings]),
        reading(
            3,
            "What the Wax Reveals",
            "蜂蜡的秘密",
            vec![locating, uses],
        ),
    ]
}

const SPOKEN: [&str; 4] = [
    "Good morning, city museum, how can I help?",
    "I would like to book a visit for my class on Friday.",
    "The tour costs 12 pounds and starts at the main gate.",
    "Please bring a warm jacket because the cellar is cold.",
];

/// Each sentence takes 1.8 seconds, shared evenly by its words. Like real recordings, this one starts with silence.
fn transcript() -> Transcript {
    let segments = SPOKEN.iter().zip(0..).map(|(text, index)| {
        let start = (index * 2000).max(200);
        let step = 1800 / text.split(' ').count() as Num;
        let words = text
            .split(' ')
            .zip(0..)
            .map(|(word, position)| TranscriptWord {
                text: word.into(),
                start: start + position * step,
                end: start + (position + 1) * step,
            });
        TranscriptSegment {
            speaker: index % 2,
            sentences: vec![TranscriptSentence {
                index,
                text: (*text).into(),
                start,
                end: start + 1800,
                words: words.collect(),
            }],
        }
    });
    Transcript {
        segments: segments.collect(),
    }
}

fn listening(part: Num, title: &str, title_zh: &str, groups: Vec<QuestionGroup>) -> ExamUnit {
    ExamUnit {
        id: format!("sample-l{part}"),
        subject: Subject::Listening,
        title: title.into(),
        title_zh: Some(title_zh.into()),
        part,
        instructions: vec![],
        passage: None,
        audio: Some(format!("media/sample/l{part}.wav")),
        groups,
    }
}

fn listenings() -> [ExamUnit; 4] {
    let form = QuestionGroup {
        id: "l1-1".into(),
        range: "Questions 1–2".into(),
        instructions: vec![text("Complete the form.")],
        title: Some("Visit details".into()),
        subtitle: None,
        body: QuestionBody::Completion {
            content: vec![
                line(vec![text("Day of visit: "), blank(1)], Some("•")),
                line(vec![text("Bring a warm "), blank(2), text(".")], Some("•")),
            ],
            image: None,
        },
        questions: vec![
            question(1, "", &["Friday"], 1),
            question(2, "", &["jacket", "coat"], 3),
        ],
    };
    let start = QuestionGroup {
        id: "l1-2".into(),
        range: "Question 3".into(),
        instructions: vec![text("Choose the correct letter.")],
        title: None,
        subtitle: None,
        body: QuestionBody::SingleChoice { judgement: false },
        questions: vec![Question {
            options: options([
                ("A", "the cellar"),
                ("B", "the main gate"),
                ("C", "the shop"),
            ]),
            ..question(3, "Where does the tour start?", &["B"], 2)
        }],
    };
    let map = QuestionGroup {
        id: "l2-1".into(),
        range: "Questions 11–12".into(),
        instructions: vec![text("Label the map.")],
        title: None,
        subtitle: None,
        body: QuestionBody::Labelling {
            image: Some(MAP.into()),
            options: letters("ABCDE"),
        },
        questions: vec![
            question(11, "main gate", &["B"], 2),
            question(12, "cellar", &["D"], 3),
        ],
    };
    let tasks = QuestionGroup {
        id: "l3-1".into(),
        range: "Questions 21–22".into(),
        instructions: vec![text("Who will do each task?")],
        title: Some("Tasks".into()),
        subtitle: Some("People".into()),
        body: QuestionBody::Matching {
            content: MatchingContent {
                content: vec![
                    line(vec![text("write the report "), blank(21)], None),
                    line(vec![text("book the room "), blank(22)], None),
                ],
                options: options([("A", "Maria"), ("B", "Tom"), ("C", "both")]),
                reusable: true,
                headings: false,
                image: None,
            },
        },
        questions: vec![question(21, "", &["A"], 0), question(22, "", &["C"], 1)],
    };
    let facts = QuestionGroup {
        id: "l4-1".into(),
        range: "Questions 31–32".into(),
        instructions: vec![text("Choose "), bold("TWO"), text(" letters, A–D.")],
        title: None,
        subtitle: None,
        body: QuestionBody::MultiChoice {
            stem: vec![text("Which TWO facts about the tour are given?")],
            options: options([
                ("A", "its price"),
                ("B", "its length"),
                ("C", "its starting point"),
                ("D", "its guide"),
            ]),
        },
        questions: vec![question(31, "", &["A"], 2), question(32, "", &["C"], 2)],
    };
    [
        listening(
            1,
            "Booking a Museum Visit",
            "预订博物馆参观",
            vec![form, start],
        ),
        listening(2, "Museum Map", "博物馆地图", vec![map]),
        listening(3, "Planning a Project", "课题计划", vec![tasks]),
        listening(4, "A Lecture on Cellars", "地窖讲座", vec![facts]),
    ]
}

fn writing() -> [WritingTask; 2] {
    [
        WritingTask {
            id: "sample-w1".into(),
            title: "Museum Floor Plan".into(),
            title_zh: Some("博物馆平面图".into()),
            task: 1,
            category: WritingCategory::Map,
            topic: Some("建筑".into()),
            prompt: vec![
                "The plan below shows the layout of a small museum.".into(),
                "Summarise the information by selecting and reporting the main features.".into(),
            ],
            image: Some(MAP.into()),
        },
        WritingTask {
            id: "sample-w2".into(),
            title: "Free Museums".into(),
            title_zh: Some("免费博物馆".into()),
            task: 2,
            category: WritingCategory::Opinion,
            topic: Some("文化".into()),
            prompt: vec![
                "Some people think that all museums should be free to enter.".into(),
                "To what extent do you agree or disagree?".into(),
            ],
            image: None,
        },
    ]
}

fn spelling() -> SpellingSet {
    let words = [
        ("cellar", "The ", " is cold.", "地窖", "地窖很冷。"),
        (
            "ticket",
            "Please show your ",
            ".",
            "门票",
            "请出示你的门票。",
        ),
        ("guide", "Our ", " is waiting.", "导游", "我们的导游在等。"),
    ];
    let items =
        words
            .into_iter()
            .zip(1..)
            .map(
                |((word, prefix, suffix, meaning, translation), number)| SpellingItem {
                    id: format!("sample-s1-{number}"),
                    number,
                    prefix: prefix.into(),
                    suffix: suffix.into(),
                    answers: vec![word.into()],
                    meaning: Some(meaning.into()),
                    translation: Some(translation.into()),
                    word_audio: None,
                    sentence_audio: Some(format!("media/sample/s{number}.wav")),
                },
            );
    SpellingSet {
        id: "sample-s1".into(),
        title: "Museum Words".into(),
        title_zh: Some("博物馆词汇".into()),
        part: Some(1),
        items: items.collect(),
    }
}

fn recall() -> RecallDocument {
    let entries = [
        (
            "The lamp was lit every evening at dusk.",
            "灯每天黄昏时点亮。",
        ),
        (
            "Keepers recorded the weather by hand.",
            "看守人手写记录天气。",
        ),
    ];
    RecallDocument {
        id: "sample-m1".into(),
        subject: Subject::Reading,
        title: "Lighthouse Keepers".into(),
        title_zh: Some("灯塔看守人".into()),
        part: Some(1),
        sections: vec![RecallSection {
            title: Some("Questions 1–2".into()),
            entries: Vec::from(entries.map(|(english, chinese)| RecallEntry {
                english: Some(english.into()),
                chinese: Some(chinese.into()),
            })),
        }],
    }
}

fn text(value: &str) -> Inline {
    Inline::Text {
        value: value.into(),
        style: InlineStyle::default(),
    }
}

fn bold(value: &str) -> Inline {
    Inline::Text {
        value: value.into(),
        style: InlineStyle {
            bold: true,
            ..Default::default()
        },
    }
}

fn blank(number: Num) -> Inline {
    Inline::Blank { number }
}

fn line(inlines: Vec<Inline>, bullet: Option<&str>) -> Block {
    Block::Text {
        content: BlockText {
            inlines,
            centered: false,
            indent: 0,
            bullet: bullet.map(String::from),
        },
    }
}

fn options<const COUNT: usize>(options: [(&str, &str); COUNT]) -> Vec<AnswerOption> {
    Vec::from(options.map(|(label, text)| AnswerOption {
        label: label.into(),
        text: text.into(),
    }))
}

fn letters(letters: &str) -> Vec<AnswerOption> {
    let options = letters.chars().map(|letter| AnswerOption {
        label: letter.into(),
        text: letter.into(),
    });
    options.collect()
}

/// `evidence` is the index of the sentence with the answer.
fn question(number: Num, prompt: &str, answers: &[&str], evidence: Num) -> Question {
    Question {
        id: format!("sample-q{number}"),
        number,
        prompt: if prompt.is_empty() {
            vec![]
        } else {
            vec![text(prompt)]
        },
        options: vec![],
        answers: answers.iter().copied().map(String::from).collect(),
        explanations: vec![Explanation {
            kind: ExplanationKind::Analysis,
            text: format!("答案句直接给出了“{}”对应的信息。", answers[0]),
        }],
        evidence: Some(vec![evidence, evidence]),
        paragraph: None,
    }
}

/// An 8 kHz mono 16-bit WAV with a fading beep every second.
fn tone(seconds: u32, frequency: f64) -> Vec<u8> {
    const RATE: u32 = 8000;
    let samples = (0..seconds * RATE).flat_map(|index| {
        let time = f64::from(index) / f64::from(RATE);
        let value = 6000.0 * (-4.0 * (time % 1.0)).exp() * (2.0 * PI * frequency * time).sin();
        (value as i16).to_le_bytes()
    });
    let samples: Vec<_> = samples.collect();
    let length = samples.len() as u32;
    let mut wav = Vec::new();
    wav.extend(b"RIFF");
    wav.extend((36 + length).to_le_bytes());
    wav.extend(b"WAVEfmt ");
    wav.extend(16_u32.to_le_bytes());
    // PCM with one channel
    wav.extend([1_u16, 1].map(u16::to_le_bytes).as_flattened());
    wav.extend([RATE, 2 * RATE].map(u32::to_le_bytes).as_flattened());
    // Bytes and bits per sample
    wav.extend([2_u16, 16].map(u16::to_le_bytes).as_flattened());
    wav.extend(b"data");
    wav.extend(length.to_le_bytes());
    wav.extend(samples);
    wav
}

fn add_tone(
    writer: &mut PackWriter,
    path: Option<&str>,
    seconds: u32,
    frequency: f64,
) -> Result<()> {
    if let Some(path) = path {
        writer.add(&tone(seconds, frequency), path, PackEntryKind::Audio)?;
    }
    Ok(())
}

#[cfg(test)]
mod tests {
    use std::collections::{HashMap, HashSet};

    use ielts_core::format::PackReader;
    use ielts_core::grading::grade;
    use ielts_core::model::QuestionKind;

    use super::*;

    #[tokio::test]
    async fn covers_every_kind_and_forms_full_papers() {
        let directory = tempfile::tempdir().unwrap();
        let file = directory.path().join("sample.ieltspack");
        write(&file).unwrap();
        let reader = PackReader::open_file(&file).await.unwrap();
        let catalog = reader.catalog().await.unwrap();
        let kinds: HashSet<_> = catalog.exams.iter().flat_map(|exam| &exam.kinds).collect();
        let every_kind = [
            QuestionKind::Completion,
            QuestionKind::SingleChoice,
            QuestionKind::Judgement,
            QuestionKind::MultiChoice,
            QuestionKind::Matching,
            QuestionKind::Headings,
            QuestionKind::Labelling,
            QuestionKind::ParagraphLocating,
        ];
        assert_eq!(kinds, every_kind.iter().collect());
        let parts = |subject| {
            let exams = catalog
                .exams
                .iter()
                .filter(move |exam| exam.subject == subject);
            exams.map(|exam| exam.part).collect::<Vec<_>>()
        };
        assert_eq!(parts(Subject::Listening), [1, 2, 3, 4]);
        assert_eq!(parts(Subject::Reading), [1, 2, 3]);
        for summary in &catalog.exams {
            let unit = reader.exam(&summary.id).await.unwrap();
            let answers = unit
                .questions()
                .map(|question| (question.number, question.answers[0].clone()));
            let grade = grade(&unit.groups, &HashMap::from_iter(answers));
            assert_eq!(grade.correct(), summary.question_count);
            for path in &summary.media {
                reader.data(path).await.unwrap();
            }
        }
    }
}
