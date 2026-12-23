//! What belongs to which paragraph of a passage.

use crate::Num;
use crate::model::{ExamUnit, QuestionBody, QuestionGroup};

/// The gap of a heading question, which sits right above its paragraph.
#[derive(Debug, Clone, PartialEq, Eq, uniffi::Record)]
pub struct HeadingGap {
    /// The index of the paragraph in the passage.
    pub paragraph: Num,
    pub group_id: String,
    /// The number of the question.
    pub number: Num,
}

#[uniffi::export]
impl ExamUnit {
    /// The gaps in the passage. When several questions belong to one paragraph, the first one gets the gap.
    pub fn heading_gaps(&self) -> Vec<HeadingGap> {
        let mut gaps: Vec<HeadingGap> = Vec::new();
        for group in self.groups.iter().filter(|group| group.has_headings()) {
            for question in &group.questions {
                let Some(paragraph) = question.paragraph else {
                    continue;
                };
                if gaps.iter().all(|gap| gap.paragraph != paragraph) {
                    gaps.push(HeadingGap {
                        paragraph,
                        group_id: group.id.clone(),
                        number: question.number,
                    });
                }
            }
        }
        gaps
    }
}

#[uniffi::export]
impl QuestionGroup {
    /// All gaps of the group are in the passage, so its questions only show the list of headings.
    pub fn is_in_passage(&self) -> bool {
        self.has_headings()
            && self
                .questions
                .iter()
                .all(|question| question.paragraph.is_some())
    }
}

impl QuestionGroup {
    fn has_headings(&self) -> bool {
        matches!(&self.body, QuestionBody::Matching { content } if content.headings)
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::testing::{completion, group, matching, question, unit};

    #[test]
    fn heading_gaps_are_above_their_paragraphs() {
        let at = |number, paragraph| {
            let mut question = question(number, &["i"]);
            question.paragraph = paragraph;
            question
        };
        let unit = unit(
            "u",
            vec![
                group("other", completion(), vec![at(1, Some(0))]),
                group("words", matching(false, false), vec![at(2, Some(0))]),
                group(
                    "a",
                    matching(false, true),
                    vec![at(3, Some(2)), at(4, Some(1))],
                ),
                group(
                    "b",
                    matching(false, true),
                    vec![at(5, Some(2)), at(6, None)],
                ),
            ],
        );
        let gaps = unit.heading_gaps();
        let gaps: Vec<_> = gaps
            .iter()
            .map(|gap| (gap.paragraph, gap.group_id.as_str(), gap.number))
            .collect();
        assert_eq!(gaps, [(2, "a", 3), (1, "a", 4)]);
        let in_passage: Vec<_> = unit
            .groups
            .iter()
            .map(QuestionGroup::is_in_passage)
            .collect();
        assert_eq!(in_passage, [false, false, true, false]);
    }
}
