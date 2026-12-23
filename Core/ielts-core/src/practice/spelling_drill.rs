use std::collections::{HashSet, VecDeque};

use crate::Num;
use crate::grading::answer_matcher::matches;
use crate::model::SpellingItem;

/// A word of a drill and the set that it belongs to.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct SpellingEntry {
    pub unit_id: String,
    pub item: SpellingItem,
}

/// The queue of a spelling drill: missed words go to the end until they are spelled correctly.
#[derive(Debug)]
pub struct SpellingDrill {
    queue: VecDeque<SpellingEntry>,
    total: usize,
    missed: HashSet<String>,
    feedback: Option<bool>,
}

impl SpellingDrill {
    pub fn new(entries: impl IntoIterator<Item = SpellingEntry>) -> Self {
        let queue: VecDeque<_> = entries.into_iter().collect();
        Self {
            total: queue.len(),
            queue,
            missed: HashSet::new(),
            feedback: None,
        }
    }

    pub fn total(&self) -> Num {
        self.total as Num
    }

    pub fn queue(&self) -> impl Iterator<Item = &SpellingEntry> {
        self.queue.iter()
    }

    pub fn current(&self) -> Option<&SpellingEntry> {
        self.queue.front()
    }

    /// Whether the last answer is correct; nothing while an answer is expected.
    pub fn feedback(&self) -> Option<bool> {
        self.feedback
    }

    pub fn finished_count(&self) -> Num {
        self.total() - self.queue.len() as Num + Num::from(self.feedback == Some(true))
    }

    pub fn first_try_count(&self) -> Num {
        self.total() - self.missed.len() as Num
    }

    /// Returns whether this answer is correct; nothing if there is already a result.
    pub fn check(&mut self, answer: &str) -> Option<bool> {
        if self.feedback.is_some() {
            return None;
        }
        let item = &self.queue.front()?.item;
        let is_correct = matches(answer, &item.answers);
        if !is_correct {
            self.missed.insert(item.id.clone());
        }
        self.feedback = Some(is_correct);
        self.feedback
    }

    pub fn advance(&mut self) {
        let Some(is_correct) = self.feedback.take() else {
            return;
        };
        if let Some(entry) = self.queue.pop_front()
            && !is_correct
        {
            self.queue.push_back(entry);
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::testing::spelling_item;

    fn drill(words: &[&str]) -> SpellingDrill {
        SpellingDrill::new(words.iter().map(|word| SpellingEntry {
            unit_id: "s".into(),
            item: spelling_item(word, None),
        }))
    }

    #[test]
    fn missed_words_come_back_until_they_are_correct() {
        let mut drill = drill(&["one", "two"]);
        assert_eq!(drill.check("wrong"), Some(false));
        assert_eq!(drill.check("one"), None, "there is already a result");
        assert_eq!((drill.finished_count(), drill.first_try_count()), (0, 1));
        drill.advance();
        assert_eq!(drill.current().unwrap().item.answers, ["two"]);
        assert_eq!(drill.check("two"), Some(true));
        assert_eq!(drill.finished_count(), 1, "the word counts at once");
        drill.advance();
        assert_eq!(drill.check(" ONE "), Some(true));
        drill.advance();
        assert_eq!((drill.finished_count(), drill.first_try_count()), (2, 1));
        assert_eq!(drill.check("one"), None);
        assert_eq!(drill.current(), None);
        drill.advance();
        assert_eq!(drill.total(), 2);
    }

    #[test]
    fn moving_on_needs_a_result() {
        let mut drill = drill(&["one", "two"]);
        drill.advance();
        assert_eq!(drill.current().unwrap().item.answers, ["one"]);
        assert_eq!(drill.queue().count(), 2);
    }
}
