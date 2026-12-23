//! The names of subjects, question types and so on.

use super::text;
use crate::model::{ExplanationKind, QuestionKind, Subject, WritingCategory};

#[uniffi::export]
impl Subject {
    pub fn label(&self) -> String {
        match self {
            Self::Listening => text!("Listening"),
            Self::Reading => text!("Reading"),
            Self::Writing => text!("Writing"),
        }
    }

    /// What the exam calls a unit of this subject. English in every language.
    pub fn part_name(&self) -> String {
        let name = match self {
            Self::Listening => "Part",
            Self::Reading => "Passage",
            Self::Writing => "Task",
        };
        name.into()
    }

    pub fn mock_title(&self) -> String {
        match self {
            Self::Listening => text!("Listening Mock Exam"),
            Self::Reading => text!("Reading Mock Exam"),
            Self::Writing => text!("Writing Mock Exam"),
        }
    }
}

#[uniffi::export]
impl QuestionKind {
    pub fn label(&self) -> String {
        match self {
            Self::Completion => text!("Completion"),
            Self::SingleChoice => text!("Multiple Choice"),
            Self::Judgement => text!("True/False/Not Given"),
            Self::MultiChoice => text!("Multiple Answers"),
            Self::Matching => text!("Matching"),
            Self::Headings => text!("Headings"),
            Self::Labelling => text!("Map Labelling"),
            Self::ParagraphLocating => text!("Paragraph Matching"),
        }
    }
}

#[uniffi::export]
impl WritingCategory {
    pub fn label(&self) -> String {
        match self {
            Self::DataChart => text!("Chart"),
            Self::Map => text!("Map"),
            Self::Process => text!("Process"),
            Self::Diagram => text!("Diagram"),
            Self::Opinion => text!("Opinion"),
            Self::Discussion => text!("Discussion"),
            Self::Report => text!("Problem and Solution"),
            Self::Mixed => text!("Mixed"),
            Self::Comparison => text!("Comparison"),
            Self::AdvantageDisadvantage => text!("Advantages and Disadvantages"),
        }
    }
}

#[uniffi::export]
impl ExplanationKind {
    pub fn label(&self) -> String {
        match self {
            Self::Analysis => text!("Explanation"),
            Self::Quote => text!("Quote"),
            Self::Trap => text!("Distractor"),
        }
    }
}

/// How the state of a question is described to assistive technologies.
#[uniffi::export]
pub fn answer_state(is_answered: bool, is_flagged: bool) -> String {
    match (is_answered, is_flagged) {
        (true, false) => text!("Answered"),
        (true, true) => text!("Answered, flagged"),
        (false, false) => text!("Unanswered"),
        (false, true) => text!("Unanswered, flagged"),
    }
}

/// Such as 6.5 or 7.0.
#[uniffi::export]
pub fn band_text(band: f64) -> String {
    format!("{band:.1}")
}

/// How a system writes the size of a file.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, uniffi::Enum)]
pub enum FileSizeStyle {
    /// As the Finder shows it: a kB is 1000 bytes.
    Decimal,
    /// As the Explorer shows it: a KB is 1024 bytes.
    Binary,
}

/// The size of a file as this system writes it, such as "3.21 GB".
#[uniffi::export]
pub fn file_size(bytes: i64) -> String {
    let style = if cfg!(windows) {
        FileSizeStyle::Binary
    } else {
        FileSizeStyle::Decimal
    };
    file_size_in(bytes, style)
}

pub fn file_size_in(bytes: i64, style: FileSizeStyle) -> String {
    let bytes = bytes.max(0);
    match style {
        FileSizeStyle::Decimal => decimal_size(bytes),
        FileSizeStyle::Binary => binary_size(bytes),
    }
}

fn decimal_size(bytes: i64) -> String {
    /// The size from which on the next unit is used, and the digits after the point.
    const UNITS: [(&str, i64, u32); 3] = [
        ("kB", 999_499, 0),
        ("MB", 999_949_999, 1),
        ("GB", 999_994_999_999, 2),
    ];
    if bytes == 0 {
        return text!("Zero kB");
    }
    if bytes < 999 {
        return text!("%lld bytes", bytes);
    }
    let index = UNITS.iter().position(|&(_, end, _)| bytes < end);
    let (name, digits) = index.map_or(("TB", 2), |index| (UNITS[index].0, UNITS[index].2));
    let unit = 1000_i64.pow(index.unwrap_or(UNITS.len()) as u32 + 1);
    let (count, rest) = scaled(bytes, unit, digits);
    // Halves go to the even neighbour.
    let up = rest * 2 > unit.into() || rest * 2 == unit.into() && count % 2 == 1;
    format!("{} {name}", decimal(count + i128::from(up), digits))
}

/// Three digits are enough: 999.6 KB is 0.98 MB.
fn binary_size(bytes: i64) -> String {
    const UNITS: [&str; 4] = ["KB", "MB", "GB", "TB"];
    let mut value = bytes as f64 / 1024.0;
    let mut index = 0;
    while value >= 999.5 && index < UNITS.len() - 1 {
        value /= 1024.0;
        index += 1;
    }
    let digits = if value >= 99.95 {
        0
    } else if value >= 9.995 {
        1
    } else {
        2
    };
    let unit = 1024_i64.pow(index as u32 + 1);
    let (count, rest) = scaled(bytes, unit, digits);
    let up = rest * 2 >= unit.into();
    format!(
        "{} {}",
        decimal(count + i128::from(up), digits),
        UNITS[index]
    )
}

/// A size in units of the last digit that is shown, and what is left over.
fn scaled(bytes: i64, unit: i64, digits: u32) -> (i128, i128) {
    let bytes = i128::from(bytes) * 10_i128.pow(digits);
    (bytes / i128::from(unit), bytes % i128::from(unit))
}

/// 321 with two digits is 3.21, and 320 is 3.2.
fn decimal(count: i128, digits: u32) -> String {
    let one = 10_i128.pow(digits);
    let (whole, rest) = (count / one, count % one);
    if rest == 0 {
        return whole.to_string();
    }
    let rest = format!("{rest:0width$}", width = digits as usize);
    format!("{whole}.{}", rest.trim_end_matches('0'))
}

#[cfg(test)]
mod tests {
    use serde::Deserialize;

    use super::*;
    use crate::localization::{Language, tests::with_language};

    /// The texts are those of Labels.FileSize in .NET and of ByteCountFormatStyle in Foundation.
    #[derive(Deserialize)]
    #[serde(rename_all = "camelCase")]
    struct Size {
        bytes: i64,
        binary: String,
        decimal: String,
        decimal_chinese: String,
    }

    #[test]
    fn sizes_look_like_those_of_the_system() {
        let sizes: Vec<Size> =
            serde_json::from_str(include_str!("../../tests/vectors/file_sizes.json")).unwrap();
        assert!(sizes.len() > 40);
        for size in sizes {
            let decimal = || file_size_in(size.bytes, FileSizeStyle::Decimal);
            assert_eq!(size.binary, file_size_in(size.bytes, FileSizeStyle::Binary));
            assert_eq!(size.decimal, decimal());
            assert_eq!(
                size.decimal_chinese,
                with_language(Language::Chinese, decimal)
            );
        }
    }

    #[test]
    fn sizes_look_like_in_the_explorer() {
        for (bytes, expected) in [
            (0, "0 KB"),
            (1536, "1.5 KB"),
            (1_048_575, "1 MB"),
            (12_900_000, "12.3 MB"),
            (3_457_052_506, "3.22 GB"),
        ] {
            assert_eq!(expected, file_size_in(bytes, FileSizeStyle::Binary));
        }
    }

    #[test]
    fn no_size_is_too_unusual() {
        for style in [FileSizeStyle::Binary, FileSizeStyle::Decimal] {
            assert!(file_size_in(i64::MAX, style).ends_with(" TB"));
            assert_eq!(file_size_in(0, style), file_size_in(-1, style));
        }
    }

    #[test]
    fn bands_always_have_a_half() {
        assert_eq!(
            ("6.5", "7.0"),
            (band_text(6.5).as_str(), band_text(7.0).as_str())
        );
    }
}
