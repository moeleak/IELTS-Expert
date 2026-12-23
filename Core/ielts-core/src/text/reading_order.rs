use std::cmp::Ordering;
use std::collections::HashMap;

use crate::Num;
use crate::model::ExamUnit;

/// Where annotated text appears, from the top of the passage to the last question. The exam lists notes in this order.
#[derive(Debug, Clone, Default)]
pub struct ReadingOrder {
    ranks: HashMap<String, usize>,
}

/// Where the annotations of a paragraph of the passage are stored.
#[uniffi::export]
pub fn paragraph_anchor(index: Num) -> String {
    format!("paragraph/{index}")
}

impl ReadingOrder {
    /// Writing tasks have no unit; their texts are sorted by number.
    pub fn new(unit: Option<&ExamUnit>) -> Self {
        let mut order = Self::default();
        let Some(unit) = unit else {
            return order;
        };
        if let Some(passage) = &unit.passage {
            order.add("title".into());
            for index in 0..passage.paragraphs.len() {
                order.add(paragraph_anchor(index as Num));
            }
        }
        for group in &unit.groups {
            for part in ["instructions", "title", "content", "stem"] {
                order.add(format!("{}/{part}", group.id));
            }
            for question in &group.questions {
                order.add(format!("{}/prompt", question.id));
                order.add(format!("{}/option", question.id));
            }
            order.add(format!("{}/option", group.id));
        }
        order
    }

    /// Compares two places, each given by the anchor of a text and the start in it.
    pub fn compare(&self, first: (&str, Num), second: (&str, Num)) -> Ordering {
        self.rank(first.0)
            .cmp(&self.rank(second.0))
            .then_with(|| compare_numbers(first.0, second.0))
            .then_with(|| first.1.cmp(&second.1))
    }

    fn add(&mut self, anchor: String) {
        let rank = self.ranks.len();
        self.ranks.entry(anchor).or_insert(rank);
    }

    /// An anchor such as "group/content/2/1.0" belongs to the longest known beginning.
    fn rank(&self, anchor: &str) -> usize {
        let mut beginning = anchor;
        loop {
            if let Some(rank) = self.ranks.get(beginning) {
                return *rank;
            }
            match beginning.rfind('/') {
                Some(slash) => beginning = &beginning[..slash],
                None => return usize::MAX,
            }
        }
    }
}

/// Positions inside tables and lists are numbers, so 10 comes after 9.
fn compare_numbers(mut a: &str, mut b: &str) -> Ordering {
    loop {
        let (number_a, rest_a) = split_number(a);
        let (number_b, rest_b) = split_number(b);
        if !number_a.is_empty() && !number_b.is_empty() {
            let value = |number: &str| number.trim_start_matches('0').to_owned();
            let (value_a, value_b) = (value(number_a), value(number_b));
            let order = value_a
                .len()
                .cmp(&value_b.len())
                .then(value_a.cmp(&value_b));
            if order.is_ne() {
                return order;
            }
            (a, b) = (rest_a, rest_b);
            continue;
        }
        let (mut characters_a, mut characters_b) = (a.chars(), b.chars());
        match (characters_a.next(), characters_b.next()) {
            (Some(first), Some(second)) if first == second => {
                (a, b) = (characters_a.as_str(), characters_b.as_str());
            }
            // The shorter one comes first.
            (first, second) => return first.cmp(&second),
        }
    }
}

/// The digits at the start and what follows them.
fn split_number(text: &str) -> (&str, &str) {
    let end = text.find(|character: char| !character.is_ascii_digit());
    text.split_at(end.unwrap_or(text.len()))
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::model::{ParagraphRole, Passage, PassageParagraph, QuestionBody};
    use crate::testing::{completion, group, question, unit};

    fn sorted<'a>(order: &ReadingOrder, mut places: Vec<(&'a str, Num)>) -> Vec<(&'a str, Num)> {
        places.sort_by(|a, b| order.compare(*a, *b));
        places
    }

    #[test]
    fn notes_follow_the_text_from_top_to_bottom() {
        let paragraph = PassageParagraph {
            role: ParagraphRole::Body,
            label: None,
            sentences: vec![],
        };
        let named = |id: &str, number| {
            let mut question = question(number, &[]);
            question.id = id.into();
            question
        };
        // Identifiers are in the opposite order of the questions, as they are in real packs now and then.
        let choice = QuestionBody::SingleChoice { judgement: false };
        let mut unit = unit(
            "u",
            vec![
                group("g9", completion(), vec![named("q9", 1)]),
                group("g1", choice, vec![named("q8", 2), named("q2", 3)]),
            ],
        );
        unit.passage = Some(Passage {
            title: "Title".into(),
            paragraphs: vec![paragraph; 12],
        });
        let expected = [
            ("title", 0),
            ("paragraph/2", 5),
            ("paragraph/2", 40),
            ("paragraph/10", 0),
            ("g9/instructions", 0),
            ("g9/content/2/1.0", 0),
            ("g9/content/2/10.0", 0),
            ("g9/content/11", 0),
            ("g1/instructions", 3),
            ("q8/prompt", 0),
            ("q8/option/A", 0),
            ("q8/option/B", 0),
            ("q2/prompt", 0),
            ("unknown", 0),
        ];
        let reversed = expected.iter().rev().copied().collect();
        assert_eq!(sorted(&ReadingOrder::new(Some(&unit)), reversed), expected);
    }

    #[test]
    fn writing_prompts_are_sorted_by_number() {
        let places = vec![("prompt/10", 0), ("prompt/9", 7), ("prompt/9", 1)];
        assert_eq!(
            sorted(&ReadingOrder::new(None), places),
            [("prompt/9", 1), ("prompt/9", 7), ("prompt/10", 0)]
        );
    }

    #[test]
    fn numbers_of_any_length_are_compared() {
        let long = "9".repeat(50);
        for (a, b, order) in [
            ("a/9", "a/10", Ordering::Less),
            ("a/09", "a/9", Ordering::Equal),
            ("a/0", "a/00", Ordering::Equal),
            ("a/0", "a/", Ordering::Greater),
            ("a/9.2", "a/9.12", Ordering::Less),
            ("a/1b", "a/1a", Ordering::Greater),
            ("a", "a/1", Ordering::Less),
            ("1", "a", Ordering::Less),
            (&long, "1", Ordering::Greater),
        ] {
            assert_eq!(compare_numbers(a, b), order, "{a} {b}");
            assert_eq!(compare_numbers(b, a), order.reverse(), "{b} {a}");
        }
    }
}
