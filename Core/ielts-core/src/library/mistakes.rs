use std::collections::HashMap;

use super::LibraryContent;
use crate::model::{ExamSummary, Subject};
use crate::storage::{Mistake, RecordStore};

/// The mistakes of one unit.
#[derive(Debug, Clone, PartialEq, uniffi::Record)]
pub struct MistakeGroup {
    pub unit: ExamSummary,
    pub mistakes: Vec<Mistake>,
}

/// Units with the most recent mistake come first; their mistakes are sorted by number. Without a subject, those of both.
#[uniffi::export]
pub fn mistake_groups(
    content: &LibraryContent,
    store: &RecordStore,
    subject: Option<Subject>,
    includes_mastered: bool,
) -> Vec<MistakeGroup> {
    let mut groups: Vec<MistakeGroup> = Vec::new();
    let mut places = HashMap::new();
    let mistakes = store.mistakes().into_iter().filter(|mistake| {
        (includes_mastered || !mistake.is_mastered())
            && subject.is_none_or(|subject| subject == mistake.subject)
    });
    for mistake in mistakes {
        // A newer version of the pack may not contain the unit any more.
        let Some(unit) = content.exam_summary(&mistake.unit_id) else {
            continue;
        };
        let place = *places.entry(unit.id.as_str()).or_insert(groups.len());
        if place == groups.len() {
            groups.push(MistakeGroup {
                unit: unit.clone(),
                mistakes: Vec::new(),
            });
        }
        groups[place].mistakes.push(mistake);
    }
    for group in &mut groups {
        group.mistakes.sort_by_key(|mistake| mistake.number);
    }
    groups
}
