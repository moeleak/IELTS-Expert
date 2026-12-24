use crate::Num;
use crate::model::{AnswerOption, ExamUnit, Inline, QuestionBody, QuestionGroup, QuestionKind};
use crate::text::characters::is_letter_or_number;

/// The appearance of the exam screens, chosen in the settings. It only affects answering; reviews always use the native appearance.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, uniffi::Enum)]
pub enum ExamAppearance {
    /// Follows the computer-delivered IELTS.
    Computer,
    /// Uses the controls of the system.
    Native,
}

/// A cell of the exam-style navigation. The numbers of a multiple-choice question share one cell, such as "18–19".
#[derive(Debug, Clone, PartialEq, Eq, uniffi::Record)]
pub struct QuestionMarker {
    /// The first of its numbers. The question is also found on the page under this number.
    pub id: Num,
    pub numbers: Vec<Num>,
    pub label: String,
}

impl QuestionMarker {
    fn new(numbers: Vec<Num>) -> Option<Self> {
        let (first, last) = (*numbers.first()?, *numbers.last()?);
        Some(Self {
            id: first,
            label: if numbers.len() == 1 {
                first.to_string()
            } else {
                format!("{first}–{last}")
            },
            numbers,
        })
    }
}

impl ExamUnit {
    pub fn markers(&self) -> impl Iterator<Item = QuestionMarker> {
        self.groups.iter().flat_map(QuestionGroup::markers)
    }
}

impl QuestionGroup {
    pub fn markers(&self) -> Vec<QuestionMarker> {
        let numbers = self.questions.iter().map(|question| question.number);
        if matches!(self.body, QuestionBody::MultiChoice { .. }) {
            QuestionMarker::new(numbers.collect()).into_iter().collect()
        } else {
            numbers
                .filter_map(|number| QuestionMarker::new(vec![number]))
                .collect()
        }
    }

    /// The exam doesn't show option letters unless the question asks for a letter.
    pub fn shows_option_letters(&self) -> bool {
        let texts = self.instructions.iter().filter_map(|inline| match inline {
            Inline::Text { value, .. } => Some(value.as_str()),
            _ => None,
        });
        let text: String = texts.collect();
        text.to_ascii_lowercase().contains("letter")
            // "the correct person, A–D". In heading questions, "paragraphs, A–G" refers to the paragraphs instead.
            || self.kind() != QuestionKind::Headings && has_letter_range(&text)
    }
}

/// Finds two capital letters with a dash between them, such as "A–D" or "A - D", which are no parts of words.
fn has_letter_range(text: &str) -> bool {
    let signs: Vec<char> = text.chars().collect();
    let is_word = |sign: &char| is_letter_or_number(*sign) || *sign == '_';
    let after_space = |position: usize| {
        let is_space = signs.get(position).is_some_and(|sign| sign.is_whitespace());
        position + usize::from(is_space)
    };
    (0..signs.len()).any(|first| {
        let dash = after_space(first + 1);
        let last = after_space(dash + 1);
        signs[first].is_ascii_uppercase()
            && (first == 0 || !is_word(&signs[first - 1]))
            && matches!(signs.get(dash), Some('–' | '-'))
            && signs.get(last).is_some_and(char::is_ascii_uppercase)
            && !signs.get(last + 1).is_some_and(is_word)
    })
}

/// The label and text of an option. The exam usually shows only the text. The label is never shown twice when it is all there is.
///
/// This isn't a method, because the Swift code for methods of a renamed type doesn't compile.
#[uniffi::export]
pub fn option_title(option: &AnswerOption, shows_letter: bool) -> String {
    let AnswerOption { label, text } = option;
    if text.is_empty() || text == label {
        label.clone()
    } else if shows_letter {
        format!("{label}  {text}")
    } else {
        text.clone()
    }
}

/// The time shown in the exam header, to the minute. It is English in every language, like the exam.
#[uniffi::export]
pub fn exam_clock_text(remaining: Option<f64>, elapsed: f64) -> String {
    let minutes = |count: f64| match count as i64 {
        1 => "1 minute".to_string(),
        count => format!("{count} minutes"),
    };
    match remaining {
        None => minutes(elapsed / 60.0) + " elapsed",
        Some(seconds) if seconds <= 0.0 => "Time is up".into(),
        Some(seconds) => minutes((seconds / 60.0).ceil()) + " remaining",
    }
}

/// Alerts for ten seconds when 10 and 5 minutes remain.
#[uniffi::export]
pub fn is_exam_clock_alerting(remaining: Option<f64>) -> bool {
    remaining.is_some_and(|remaining| {
        (590.0..=600.0).contains(&remaining) || (290.0..=300.0).contains(&remaining)
    })
}

/// Such as "9:05" or "1:02:30".
#[uniffi::export]
pub fn clock_text(seconds: f64) -> String {
    let whole = seconds.max(0.0) as i64;
    let (hours, minutes, seconds) = (whole / 3600, whole / 60 % 60, whole % 60);
    if hours > 0 {
        format!("{hours}:{minutes:02}:{seconds:02}")
    } else {
        format!("{minutes}:{seconds:02}")
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::testing::{group, inline, matching, multi_choice, question, unit};

    fn asking(text: &str, group: QuestionGroup) -> QuestionGroup {
        QuestionGroup {
            instructions: vec![inline(text)],
            ..group
        }
    }

    fn exam_unit() -> ExamUnit {
        let (first, second) = (question(1, &["a"]), question(2, &["a"]));
        let (third, fourth) = (question(3, &["a"]), question(4, &["a"]));
        let people = group("g1", matching(false, false), vec![first, second]);
        let choices = group("g2", multi_choice(), vec![third, fourth]);
        unit(
            "u",
            vec![
                asking("Choose the correct person, A–C.", people),
                asking("Choose TWO correct answers.", choices),
            ],
        )
    }

    #[test]
    fn multiple_choice_numbers_share_one_marker() {
        let unit = exam_unit();
        let labels: Vec<_> = unit.markers().map(|marker| marker.label).collect();
        assert_eq!(labels, ["1", "2", "3–4"]);
        let last = unit.markers().last().unwrap();
        assert_eq!((last.id, last.numbers), (3, vec![3, 4]));
        assert!(group("g", multi_choice(), vec![]).markers().is_empty());
        let letters: Vec<_> = unit
            .groups
            .iter()
            .map(QuestionGroup::shows_option_letters)
            .collect();
        assert_eq!(letters, [true, false]);

        let headings = group("h", matching(false, true), vec![question(1, &["a"])]);
        let headings = asking("The passage has six paragraphs, A–F.", headings);
        assert!(!headings.shows_option_letters());
        let split = QuestionGroup {
            instructions: vec![inline("Write the correct "), inline("letter")],
            ..headings
        };
        assert!(split.shows_option_letters());
    }

    #[test]
    fn letters_are_named_by_their_range() {
        for (text, is_range) in [
            ("A–C", true),
            ("A-C", true),
            ("Choose A – C, or", true),
            ("(A\u{A0}–C)", true),
            ("A  –C", false),
            ("a–c", false),
            ("AB–C", false),
            ("A–CD", false),
            ("éA–C", false),
            ("A–C1", false),
            ("X-ray", false),
            ("A–", false),
            ("B X-Y", true),
        ] {
            assert_eq!(has_letter_range(text), is_range, "{text}");
        }
    }

    #[test]
    fn a_label_is_shown_once() {
        let option = |label: &str, text: &str| AnswerOption {
            label: label.into(),
            text: text.into(),
        };
        let bridge = option("B", "a bridge");
        assert_eq!(option_title(&bridge, true), "B  a bridge");
        assert_eq!(option_title(&bridge, false), "a bridge");
        assert_eq!(option_title(&option("C", "C"), true), "C");
        assert_eq!(option_title(&option("C", ""), false), "C");
    }

    #[test]
    fn remaining_time_rounds_up() {
        for (remaining, expected) in [
            (3600.0, "60 minutes remaining"),
            (3541.0, "60 minutes remaining"),
            (60.0, "1 minute remaining"),
            (0.0, "Time is up"),
            (-5.0, "Time is up"),
        ] {
            assert_eq!(exam_clock_text(Some(remaining), 0.0), expected);
        }
        assert_eq!(exam_clock_text(None, 725.0), "12 minutes elapsed");
        assert_eq!(exam_clock_text(None, 119.0), "1 minute elapsed");
    }

    #[test]
    fn alerts_at_ten_and_five_minutes() {
        let times = [601.0, 600.0, 590.0, 589.0, 300.0, 289.0];
        assert_eq!(
            times.map(|time| is_exam_clock_alerting(Some(time))),
            [false, true, true, false, true, false]
        );
        assert!(!is_exam_clock_alerting(None));
    }

    #[test]
    fn clock_shows_hours_only_when_needed() {
        for (seconds, expected) in [
            (-3.0, "0:00"),
            (9.99, "0:09"),
            (545.0, "9:05"),
            (3750.0, "1:02:30"),
        ] {
            assert_eq!(clock_text(seconds), expected);
        }
    }
}
