//! What the catalog says about each unit, so that lists don't have to read all units.

use std::collections::BTreeSet;

use ielts_core::Num;
use ielts_core::model::{
    DrillSummary, ExamSummary, ExamUnit, RecallDocument, SpellingSet, Subject, WritingSummary,
    WritingTask,
};

pub fn exam(unit: &ExamUnit, average_accuracy: Option<f64>) -> ExamSummary {
    let kinds: BTreeSet<_> = unit.groups.iter().map(|group| group.kind()).collect();
    let images = unit.groups.iter().filter_map(|group| group.image());
    ExamSummary {
        id: unit.id.clone(),
        subject: unit.subject,
        title: unit.title.clone(),
        title_zh: unit.title_zh.clone(),
        part: unit.part,
        question_count: unit.questions().count() as Num,
        kinds: kinds.into_iter().collect(),
        average_accuracy,
        media: unit
            .audio
            .iter()
            .cloned()
            .chain(images.map(String::from))
            .collect(),
    }
}

pub fn writing(task: &WritingTask) -> WritingSummary {
    WritingSummary {
        id: task.id.clone(),
        title: task.title.clone(),
        title_zh: task.title_zh.clone(),
        task: task.task,
        category: task.category,
        topic: task.topic.clone(),
    }
}

pub fn spelling(set: &SpellingSet) -> DrillSummary {
    DrillSummary {
        id: set.id.clone(),
        subject: Subject::Listening,
        title: set.title.clone(),
        title_zh: set.title_zh.clone(),
        part: set.part,
        item_count: set.items.len() as Num,
    }
}

pub fn recall(document: &RecallDocument) -> DrillSummary {
    let entries = document
        .sections
        .iter()
        .map(|section| section.entries.len());
    DrillSummary {
        id: document.id.clone(),
        subject: document.subject,
        title: document.title.clone(),
        title_zh: document.title_zh.clone(),
        part: document.part,
        item_count: entries.sum::<usize>() as Num,
    }
}
