use std::collections::HashSet;

use uuid::Uuid;

use crate::Num;
use crate::model::{Catalog, Subject};

/// Reading and writing take 60 minutes each; listening depends on the audio, plus 2 minutes to check answers.
pub const MOCK_MINUTES: Num = 60;
/// In seconds.
pub const LISTENING_REVIEW: f64 = 120.0;

/// A unit that fits a part of a paper.
#[derive(Debug, Clone, PartialEq, Eq, uniffi::Record)]
pub struct PaperChoice {
    pub id: String,
    pub title: String,
    pub title_zh: Option<String>,
}

/// How many parts, passages or tasks the paper of a mock exam has.
#[uniffi::export]
pub fn paper_part_count(subject: Subject) -> Num {
    match subject {
        Subject::Listening => 4,
        Subject::Reading => 3,
        _ => 2,
    }
}

/// The units that fit a part of the paper.
pub fn paper_choices(subject: Subject, part: Num, catalog: &Catalog) -> Vec<PaperChoice> {
    let choice = |id: &String, title: &String, title_zh: &Option<String>| PaperChoice {
        id: id.clone(),
        title: title.clone(),
        title_zh: title_zh.clone(),
    };
    if subject == Subject::Writing {
        let tasks = catalog.writing.iter().filter(|task| task.task == part);
        return tasks
            .map(|task| choice(&task.id, &task.title, &task.title_zh))
            .collect();
    }
    let exams = catalog.exams.iter();
    exams
        .filter(|exam| exam.subject == subject && exam.part == part)
        .map(|exam| choice(&exam.id, &exam.title, &exam.title_zh))
        .collect()
}

/// Draws one unit for each part, preferring ones that haven't been done. Nothing when the pack has no unit for a part.
///
/// `random` returns a number below the given one, which is never 0.
pub fn draw_paper(
    subject: Subject,
    catalog: &Catalog,
    attempted: &HashSet<String>,
    mut random: impl FnMut(usize) -> usize,
) -> Option<Vec<String>> {
    let draw = |part| {
        let all = paper_choices(subject, part, catalog);
        let mut ids: Vec<_> = all.into_iter().map(|choice| choice.id).collect();
        if ids.iter().any(|id| !attempted.contains(id)) {
            ids.retain(|id| !attempted.contains(id));
        }
        (!ids.is_empty()).then(|| ids.swap_remove(random(ids.len())))
    };
    (1..=paper_part_count(subject)).map(draw).collect()
}

/// A random number below another one. The last bytes of such an identifier are random numbers of the system.
pub(super) fn random_below(count: usize) -> usize {
    let random = Uuid::new_v4().as_u64_pair().1 & u64::from(u32::MAX);
    (random % count.max(1) as u64) as usize
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::model::{ExamSummary, WritingCategory, WritingSummary};

    fn exam(id: &str, subject: Subject, part: Num) -> ExamSummary {
        ExamSummary {
            id: id.into(),
            subject,
            title: format!("Unit {id}"),
            title_zh: None,
            part,
            question_count: 13,
            kinds: vec![],
            average_accuracy: None,
            media: vec![],
        }
    }

    fn catalog() -> Catalog {
        let task = |id: &str, task| WritingSummary {
            id: id.into(),
            title: id.into(),
            title_zh: Some("题".into()),
            task,
            category: WritingCategory::Map,
            topic: None,
        };
        Catalog {
            exams: vec![
                exam("a", Subject::Reading, 1),
                exam("b", Subject::Reading, 1),
                exam("c", Subject::Reading, 2),
                exam("d", Subject::Reading, 3),
                exam("e", Subject::Listening, 1),
            ],
            writing: vec![task("w1", 1), task("w2", 2)],
            ..Catalog::default()
        }
    }

    #[test]
    fn papers_prefer_units_that_are_new() {
        let catalog = catalog();
        let attempted = HashSet::from(["a", "c"].map(String::from));
        for _ in 0..20 {
            let paper = draw_paper(Subject::Reading, &catalog, &attempted, random_below);
            assert_eq!(paper.unwrap(), ["b", "c", "d"], "c is the only choice");
        }
        let first = draw_paper(Subject::Reading, &catalog, &HashSet::new(), |_| 0);
        let last = draw_paper(Subject::Reading, &catalog, &HashSet::new(), |count| {
            count - 1
        });
        assert_eq!(
            (first.unwrap()[0].as_str(), last.unwrap()[0].as_str()),
            ("a", "b")
        );
        let writing = draw_paper(Subject::Writing, &catalog, &HashSet::new(), random_below);
        assert_eq!(writing.unwrap(), ["w1", "w2"]);
    }

    #[test]
    fn a_missing_part_gives_no_paper() {
        let paper = draw_paper(
            Subject::Listening,
            &catalog(),
            &HashSet::new(),
            random_below,
        );
        assert_eq!(paper, None);
    }

    #[test]
    fn choices_belong_to_a_part() {
        let ids = |subject, part| {
            let choices = paper_choices(subject, part, &catalog()).into_iter();
            choices.map(|choice| choice.id).collect::<Vec<_>>()
        };
        assert_eq!(ids(Subject::Reading, 1), ["a", "b"]);
        assert_eq!(ids(Subject::Listening, 1), ["e"]);
        assert!(ids(Subject::Reading, 4).is_empty());
        assert_eq!(ids(Subject::Writing, 2), ["w2"]);
        assert_eq!(
            paper_choices(Subject::Writing, 1, &catalog())[0].title_zh,
            Some("题".into())
        );
    }

    #[test]
    fn every_unit_can_be_drawn() {
        let mut drawn = [0; 3];
        for _ in 0..600 {
            drawn[random_below(3)] += 1;
        }
        assert!(drawn.iter().all(|count| *count > 100), "{drawn:?}");
        assert_eq!(random_below(1), 0);
    }
}
