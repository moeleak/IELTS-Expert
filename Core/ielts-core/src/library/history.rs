use std::time::SystemTime;

use uuid::Uuid;

use super::LibraryContent;
use crate::localization::{band_text, text};
use crate::model::Subject;
use crate::navigation::Activity;
use crate::storage::{Attempt, Essay, RecordStore};
use crate::text::count_words;

/// An attempt or essay in the history.
#[derive(Debug, Clone, PartialEq, uniffi::Record)]
pub struct HistoryRow {
    /// Of the attempt or essay.
    pub id: Uuid,
    pub is_essay: bool,
    pub date: SystemTime,
    pub title: String,
    pub kind: String,
    pub result: String,
    /// Empty without an estimate.
    pub band: String,
    /// In seconds.
    pub elapsed: f64,
    /// What opens the row. Nothing for an essay that only can be read.
    pub activity: Option<Activity>,
}

/// All attempts and essays, the newest first.
#[uniffi::export]
pub fn history_rows(content: &LibraryContent, store: &RecordStore) -> Vec<HistoryRow> {
    let attempts = store.attempts().into_iter();
    let attempts = attempts.map(|attempt| row_of_attempt(&attempt, content));
    let essays = store.essays().into_iter();
    let essays = essays.map(|essay| row_of_essay(&essay, content));
    let mut rows: Vec<_> = attempts.chain(essays).collect();
    rows.sort_by_key(|row| std::cmp::Reverse(row.date));
    rows
}

fn row_of_attempt(attempt: &Attempt, content: &LibraryContent) -> HistoryRow {
    let titles = attempt.unit_ids.iter();
    let titles = titles.filter_map(|id| Some(content.exam_summary(id)?.title.as_str()));
    HistoryRow {
        id: attempt.id,
        is_essay: false,
        date: attempt.submitted_at.unwrap_or(attempt.updated_at),
        title: if attempt.is_mock {
            titles.collect::<Vec<_>>().join(" · ")
        } else {
            attempt.title.clone()
        },
        kind: kind(attempt.subject, attempt.is_mock),
        result: if attempt.is_submitted() {
            format!("{} / {}", attempt.correct, attempt.total)
        } else {
            text!("Not submitted")
        },
        band: attempt.band().map(band_text).unwrap_or_default(),
        elapsed: attempt.elapsed,
        activity: Some(Activity::Resume {
            attempt_id: attempt.id,
        }),
    }
}

fn row_of_essay(essay: &Essay, content: &LibraryContent) -> HistoryRow {
    // A draft goes on where it was left. A mock exam can't, not even after a crash.
    let can_continue = !essay.is_submitted() && !essay.is_mock;
    HistoryRow {
        id: essay.id,
        is_essay: true,
        date: essay.submitted_at.unwrap_or(essay.updated_at),
        title: match content.writing_summary(&essay.unit_id) {
            Some(task) => format!("Task {}: {}", task.task, task.title),
            None => Subject::Writing.label(),
        },
        kind: kind(Subject::Writing, essay.is_mock),
        result: if essay.is_submitted() {
            text!("%lld words", count_words(&essay.text))
        } else {
            text!("Draft")
        },
        band: String::new(),
        elapsed: essay.elapsed,
        activity: can_continue.then(|| Activity::Writing {
            unit_id: essay.unit_id.clone(),
        }),
    }
}

fn kind(subject: Subject, is_mock: bool) -> String {
    if is_mock {
        subject.mock_title()
    } else {
        subject.label()
    }
}
