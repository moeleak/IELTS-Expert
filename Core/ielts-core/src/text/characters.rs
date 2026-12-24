//! The character classes that decide how words are counted and compared.

use unicode_normalization::UnicodeNormalization;
use unicode_properties::{GeneralCategory, GeneralCategoryGroup, UnicodeGeneralCategory};

use crate::Num;

/// Letters and numbers of all scripts, including signs such as ½. Accents that belong to the letter before them don't count.
pub fn is_letter_or_number(character: char) -> bool {
    matches!(
        character.general_category_group(),
        GeneralCategoryGroup::Letter | GeneralCategoryGroup::Number
    )
}

/// The digits 0 to 9 of all scripts.
pub fn is_digit(character: char) -> bool {
    character.general_category() == GeneralCategory::DecimalNumber
}

/// One form for characters that can be written in several ways, such as é.
pub fn composed(text: &str) -> String {
    text.nfc().collect()
}

/// Changes every character for itself, so that the same letters stay equal wherever they are. "İ" stays, because its small form has two characters.
pub fn lowercased(text: &str) -> String {
    let lower = text.chars().map(|character| {
        let mut lower = character.to_lowercase();
        match (lower.next(), lower.next()) {
            (Some(single), None) => single,
            _ => character,
        }
    });
    lower.collect()
}

pub fn utf16_length(text: &str) -> Num {
    text.encode_utf16().count() as Num
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn letters_and_numbers_of_all_scripts_count() {
        for character in "aÉß字٣½²Ⅳ①ªʰ𝒳".chars() {
            assert!(is_letter_or_number(character), "{character}");
        }
        // The last one is an accent. Circled letters are symbols, unlike circled numbers.
        for character in " _-’%€☕\u{200B}\u{FFFC}Ⓐ\u{301}".chars() {
            assert!(!is_letter_or_number(character), "{character}");
        }
    }

    #[test]
    fn only_decimal_digits_are_digits() {
        assert!("09٣０".chars().all(is_digit));
        assert!(!"²½Ⅳ①一a".chars().any(is_digit));
    }

    #[test]
    fn lower_case_does_not_depend_on_the_place() {
        assert_eq!(lowercased("ÉCOLE ΟΔΟΣ ẞ İI ı"), "école οδοσ ß İi ı");
    }

    #[test]
    fn lengths_are_in_utf16() {
        assert_eq!(utf16_length("a☕️😀é"), 6);
    }
}
