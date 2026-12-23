use super::characters::is_letter_or_number;
use crate::Num;

/// A word is a run between spaces with at least one letter or digit, which is how the exam counts.
#[uniffi::export]
pub fn count_words(text: &str) -> Num {
    let words = text.split_whitespace();
    words
        .filter(|word| word.chars().any(is_letter_or_number))
        .count() as Num
}
