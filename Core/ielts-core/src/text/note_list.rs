use super::{ParagraphContent, ReadingOrder, TextContent};
use crate::Num;
use crate::model::{ExamUnit, WritingTask};
use crate::storage::{Annotation, RecordStore};

/// A unit or writing task whose notes are listed.
#[derive(Debug, Clone, Copy)]
pub struct NoteSource<'a> {
    pub unit_id: &'a str,
    pub part: Num,
    /// None for writing tasks.
    pub unit: Option<&'a ExamUnit>,
}

impl<'a> From<&'a ExamUnit> for NoteSource<'a> {
    fn from(unit: &'a ExamUnit) -> Self {
        Self {
            unit_id: &unit.id,
            part: unit.part,
            unit: Some(unit),
        }
    }
}

impl<'a> From<&'a WritingTask> for NoteSource<'a> {
    fn from(task: &'a WritingTask) -> Self {
        Self {
            unit_id: &task.id,
            part: task.task,
            unit: None,
        }
    }
}

/// A row of the notes panel.
#[derive(Debug, Clone, PartialEq, uniffi::Record)]
pub struct NoteItem {
    pub part: Num,
    pub annotation: Annotation,
}

/// All notes in the order of the text, not of writing, as in the exam.
pub fn read_notes<'a>(
    sources: impl IntoIterator<Item = NoteSource<'a>>,
    store: &RecordStore,
) -> Vec<NoteItem> {
    let mut notes = Vec::new();
    for source in sources {
        let mut annotations = store.annotations(source.unit_id.into());
        annotations.retain(|annotation| annotation.note.is_some());
        let order = ReadingOrder::new(source.unit);
        annotations
            .sort_by(|a, b| order.compare((&a.anchor, a.range.start), (&b.anchor, b.range.start)));
        notes.extend(annotations.into_iter().map(|mut annotation| {
            if annotation.quote.is_empty() {
                annotation.quote = quote_from_passage(&annotation, source.unit).unwrap_or_default();
            }
            NoteItem {
                part: source.part,
                annotation,
            }
        }));
    }
    notes
}

/// The first version of the Mac app didn't store the quoted text. Its notes were all in the passage.
fn quote_from_passage(annotation: &Annotation, unit: Option<&ExamUnit>) -> Option<String> {
    let index: usize = annotation.anchor.strip_prefix("paragraph/")?.parse().ok()?;
    let paragraph = unit?.passage.as_ref()?.paragraphs.get(index)?;
    let text = ParagraphContent::new(paragraph).text;
    Some(TextContent::from(text.as_str()).quote(annotation.range))
}

#[cfg(test)]
mod tests {
    use std::sync::Arc;

    use super::*;
    use crate::model::{
        ParagraphRole, Passage, PassageParagraph, PassageSentence, QuestionBody, WritingCategory,
    };
    use crate::storage::{ImportedAnnotation, ImportedRecords, RecordDatabase};
    use crate::testing::{completion, group, question, unit};
    use crate::text::TextSpan;

    fn exam_unit() -> ExamUnit {
        let paragraph = PassageParagraph {
            role: ParagraphRole::Body,
            label: None,
            sentences: vec![PassageSentence {
                index: Some(0),
                text: "Some text to write about.".into(),
            }],
        };
        let named = |id: &str, number| {
            let mut question = question(number, &[]);
            question.id = id.into();
            question
        };
        // Identifiers are in the opposite order of the questions, as they are in real packs now and then.
        let groups = vec![
            group("g9", completion(), vec![named("q9", 1)]),
            group(
                "g1",
                QuestionBody::SingleChoice { judgement: false },
                vec![named("q8", 2), named("q2", 3)],
            ),
        ];
        let mut unit = unit("u", groups);
        unit.passage = Some(Passage {
            title: "Title".into(),
            paragraphs: vec![paragraph; 12],
        });
        unit
    }

    fn store() -> (Arc<RecordDatabase>, RecordStore) {
        let database = Arc::new(RecordDatabase::new(":memory:".into()).unwrap());
        (database.clone(), RecordStore::new(database, "pack".into()))
    }

    fn annotate(store: &RecordStore, unit: &str, anchor: &str, start: Num, note: Option<&str>) {
        let text = "Some text to write about.".into();
        let range = TextSpan::new(start, 4);
        let id = store.annotate(
            unit.into(),
            anchor.into(),
            range,
            text,
            note.map(Into::into),
        );
        assert!(id.is_some());
    }

    fn texts(notes: &[NoteItem]) -> Vec<String> {
        let texts = notes.iter().map(|item| {
            let note = item.annotation.note.as_deref().unwrap_or_default();
            format!("{} {note}", item.part)
        });
        texts.collect()
    }

    #[test]
    fn note_list_is_in_the_order_of_the_text() {
        let (_, store) = store();
        annotate(&store, "u", "q2/prompt", 0, Some("last"));
        annotate(&store, "u", "paragraph/3", 5, Some("second"));
        annotate(&store, "u", "paragraph/3", 0, Some("first"));
        annotate(&store, "u", "title", 0, None);
        annotate(&store, "v", "title", 0, Some("next part"));
        let first = exam_unit();
        let second = ExamUnit {
            id: "v".into(),
            part: 2,
            ..exam_unit()
        };
        let notes = read_notes([(&first).into(), (&second).into()], &store);
        assert_eq!(
            texts(&notes),
            ["1 first", "1 second", "1 last", "2 next part"]
        );
        assert_eq!(notes[0].annotation.quote, "Some");
    }

    #[test]
    fn notes_of_writing_tasks_are_sorted_by_number() {
        let (_, store) = store();
        annotate(&store, "w", "prompt/10", 0, Some("last"));
        annotate(&store, "w", "prompt/9", 0, Some("first"));
        let task = WritingTask {
            id: "w".into(),
            title: String::new(),
            title_zh: None,
            task: 2,
            category: WritingCategory::Opinion,
            topic: None,
            prompt: vec![],
            image: None,
        };
        let notes = read_notes([NoteSource::from(&task)], &store);
        assert_eq!(texts(&notes), ["2 first", "2 last"]);
    }

    #[test]
    fn quotes_of_the_first_version_come_from_the_passage() {
        let (database, store) = store();
        let old = |paragraph, start| ImportedAnnotation {
            pack_id: "pack".into(),
            unit_id: "u".into(),
            anchor: None,
            paragraph,
            range: TextSpan::new(start, 4),
            note: Some("old".into()),
            quote: None,
            created_at: std::time::SystemTime::UNIX_EPOCH,
        };
        // The passage may be shorter after an update of the pack.
        let annotations = vec![old(2, 5), old(3, 100), old(12, 5)];
        let records = ImportedRecords {
            annotations,
            ..Default::default()
        };
        assert!(database.import_records(&records, std::time::SystemTime::UNIX_EPOCH));
        let unit = exam_unit();
        let notes = read_notes([NoteSource::from(&unit)], &store);
        let quotes: Vec<_> = notes
            .iter()
            .map(|item| item.annotation.quote.as_str())
            .collect();
        assert_eq!(quotes, ["text", "", ""]);
        let without_unit = NoteSource {
            unit: None,
            ..NoteSource::from(&unit)
        };
        assert_eq!(read_notes([without_unit], &store)[0].annotation.quote, "");
    }
}
