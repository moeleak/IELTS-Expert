use std::collections::{HashMap, HashSet};

use super::answer_matcher::{matches, normalize};
use crate::Num;
use crate::model::{QuestionBody, QuestionGroup, Subject};

#[derive(Debug, Clone, Default, PartialEq, Eq, uniffi::Record)]
pub struct UnitGrade {
    /// Question number → whether it is correct. Unanswered questions are false.
    pub results: HashMap<Num, bool>,
}

#[uniffi::export]
impl UnitGrade {
    pub fn correct(&self) -> Num {
        self.results.values().filter(|result| **result).count() as Num
    }

    pub fn total(&self) -> Num {
        self.results.len() as Num
    }
}

/// `responses` is keyed by question number. Each number of a multiple-choice question holds one chosen label, in any order.
pub fn grade<'a>(
    groups: impl IntoIterator<Item = &'a QuestionGroup>,
    responses: &HashMap<Num, String>,
) -> UnitGrade {
    let mut results = HashMap::new();
    for group in groups {
        let is_multi_choice = matches!(group.body, QuestionBody::MultiChoice { .. });
        let chosen: HashSet<_> = if is_multi_choice {
            let labels = group.questions.iter();
            let labels = labels.filter_map(|question| responses.get(&question.number));
            labels.map(|label| normalize(label)).collect()
        } else {
            HashSet::new()
        };
        for question in &group.questions {
            let is_correct = if is_multi_choice {
                let mut answers = question.answers.iter();
                answers.any(|answer| chosen.contains(&normalize(answer)))
            } else {
                let response = responses.get(&question.number);
                response.is_some_and(|response| matches(response, &question.answers))
            };
            results.insert(question.number, is_correct);
        }
    }
    UnitGrade { results }
}

/// How many correct answers each band needs.
const LISTENING: [(Num, f64); 14] = [
    (39, 9.0),
    (37, 8.5),
    (35, 8.0),
    (32, 7.5),
    (30, 7.0),
    (26, 6.5),
    (23, 6.0),
    (18, 5.5),
    (16, 5.0),
    (13, 4.5),
    (11, 4.0),
    (8, 3.5),
    (6, 3.0),
    (4, 2.5),
];

const ACADEMIC_READING: [(Num, f64); 14] = [
    (39, 9.0),
    (37, 8.5),
    (35, 8.0),
    (33, 7.5),
    (30, 7.0),
    (27, 6.5),
    (23, 6.0),
    (19, 5.5),
    (15, 5.0),
    (13, 4.5),
    (10, 4.0),
    (8, 3.5),
    (6, 3.0),
    (4, 2.5),
];

/// Estimates the band from a raw score out of 40. The real conversion varies slightly between tests, so this is for reference only.
/// Only complete sets of 40 questions get an estimate.
pub fn estimate_band(subject: Subject, correct: Num, total: Num) -> Option<f64> {
    let table = match subject {
        Subject::Listening => &LISTENING,
        Subject::Reading => &ACADEMIC_READING,
        Subject::Writing => return None,
    };
    if total != 40 || !(0..=40).contains(&correct) {
        return None;
    }
    let reached = table.iter().find(|(minimum, _)| correct >= *minimum);
    let lowest = if correct > 0 { 2.0 } else { 0.0 };
    Some(reached.map_or(lowest, |(_, band)| *band))
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::testing::{group, question};

    fn responses(items: &[(Num, &str)]) -> HashMap<Num, String> {
        let items = items.iter();
        items
            .map(|(number, text)| (*number, (*text).into()))
            .collect()
    }

    #[test]
    fn multi_choice_ignores_the_order_and_scores_each() {
        let body = QuestionBody::MultiChoice {
            stem: vec![],
            options: vec![],
        };
        let group = group("g", body, vec![question(19, &["B"]), question(20, &["E"])]);
        let grade = |items: &[(Num, &str)]| grade([&group], &responses(items));
        assert_eq!(grade(&[(19, "E"), (20, "B")]).correct(), 2);
        let half = grade(&[(19, "E"), (20, "A")]);
        assert_eq!(half.results, HashMap::from([(19, false), (20, true)]));
        assert_eq!(grade(&[(19, "B"), (20, "B")]).correct(), 1);
        assert_eq!((grade(&[]).correct(), grade(&[]).total()), (0, 2));
    }

    #[test]
    fn other_questions_are_graded_by_number() {
        let body = QuestionBody::SingleChoice { judgement: true };
        let group = group("g", body, vec![question(1, &["A"]), question(2, &["C"])]);
        let grade = grade([&group], &responses(&[(1, "A"), (2, "A")]));
        assert_eq!((grade.correct(), grade.total()), (1, 2));
    }

    #[test]
    fn only_complete_sets_get_a_band() {
        assert_eq!(estimate_band(Subject::Listening, 40, 40), Some(9.0));
        assert_eq!(estimate_band(Subject::Listening, 32, 40), Some(7.5));
        assert_eq!(estimate_band(Subject::Reading, 32, 40), Some(7.0));
        assert_eq!(estimate_band(Subject::Reading, 0, 40), Some(0.0));
        assert_eq!(estimate_band(Subject::Reading, 13, 13), None);
        assert_eq!(estimate_band(Subject::Writing, 40, 40), None);
        assert_eq!(estimate_band(Subject::Reading, 41, 40), None);
        assert_eq!(estimate_band(Subject::Reading, -1, 40), None);
        for subject in [Subject::Listening, Subject::Reading] {
            let bands = (0..=40).map(|correct| estimate_band(subject, correct, 40).unwrap());
            assert!(bands.is_sorted());
        }
    }
}
