//! Searching and sorting as people expect it in the interface language.
//!
//! This is the part of the sorting rules of Unicode that titles and names need. ICU has all of them, but it would make the library a fifth larger.

use unicode_normalization::UnicodeNormalization;
use unicode_properties::{GeneralCategoryGroup, UnicodeGeneralCategory};

use crate::localization::{Language, language};

/// Ignores case, accents and the width of characters.
#[uniffi::export]
pub fn search_matches(text: &str, query: &str) -> bool {
    folded(text).contains(&folded(query))
}

/// The letters, digits and signs of a text without case, accents and width.
pub fn folded(text: &str) -> String {
    let mut result = String::with_capacity(text.len());
    fold(text, |part| {
        if let Part::Base(character) = part {
            result.push(character);
        }
    });
    result
}

/// The place of a text among others: Test 10 comes after Test 9. Accents only decide between texts with the same letters, and case only between texts that are otherwise equal.
#[derive(Debug, Clone, PartialEq, Eq, PartialOrd, Ord)]
pub struct SortKey {
    weights: Vec<u32>,
    /// The accents of every letter after a zero for the letter. Nothing when there are none.
    accents: Vec<char>,
    text: String,
}

impl SortKey {
    pub fn new(text: &str) -> Self {
        let is_chinese = language() == Language::Chinese;
        let mut weights = Vec::with_capacity(text.len());
        let mut accents = Vec::new();
        let mut has_accents = false;
        // Where the number begins whose digits are being read.
        let mut number = None;
        fold(text, |part| match part {
            Part::Accent(accent) => {
                accents.push(accent);
                has_accents = true;
            }
            Part::Base(character) => {
                accents.push('\0');
                let Some(digit) = character.to_digit(10) else {
                    number = None;
                    weights.push(weight(character, is_chinese));
                    return;
                };
                // A longer number is larger, so its length comes before its digits.
                let start = *number.get_or_insert_with(|| {
                    weights.push(DIGITS);
                    weights.len() - 1
                });
                let is_leading_zero = digit == 0 && weights[start] == DIGITS;
                if !is_leading_zero {
                    weights[start] += 1;
                    weights.push(digit);
                }
            }
        });
        if !has_accents {
            accents.clear();
        }
        Self {
            weights,
            accents,
            text: text.into(),
        }
    }
}

enum Part {
    /// A letter, digit or sign.
    Base(char),
    /// Belongs to the letter before it.
    Accent(char),
}

fn fold(text: &str, mut add: impl FnMut(Part)) {
    // Looking up the properties of characters takes most of the time, and nearly all titles do without.
    if text.is_ascii() {
        let is_visible = |character: &char| !character.is_control() || character.is_whitespace();
        for character in text.chars().filter(is_visible) {
            add(Part::Base(character.to_ascii_lowercase()));
        }
        return;
    }
    for character in text.nfkd().flat_map(char::to_lowercase) {
        match character.general_category_group() {
            GeneralCategoryGroup::Mark => add(Part::Accent(character)),
            // Nobody sees these, except for tabs and the ends of lines.
            GeneralCategoryGroup::Other if !character.is_whitespace() => {}
            _ => {
                let (letters, has_stroke) = match character {
                    'æ' => ("ae", false),
                    'œ' => ("oe", false),
                    'ß' => ("ss", false),
                    'đ' | 'ð' => ("d", true),
                    'ħ' => ("h", true),
                    'ł' => ("l", true),
                    'ø' => ("o", true),
                    '‘' | '’' | '‚' | '‛' => ("'", false),
                    '“' | '”' | '„' | '‟' => ("\"", false),
                    _ => {
                        add(Part::Base(character));
                        continue;
                    }
                };
                letters.chars().for_each(|letter| add(Part::Base(letter)));
                if has_stroke {
                    add(Part::Accent(STROKE));
                }
            }
        }
    }
}

/// The accent of letters that Unicode doesn't take apart.
const STROKE: char = '\u{338}';

// The kinds of characters in their order. There is room for every character after each of them.
const SPACES: u32 = 0;
const SIGNS: u32 = 1 << 24;
const OTHER_SIGNS: u32 = 2 << 24;
const DIGITS: u32 = 3 << 24;
/// Where Chinese is the language of the interface, it comes before the others.
const CHINESE_FIRST: u32 = 4 << 24;
const LETTERS: u32 = 5 << 24;
const CHINESE_LAST: u32 = 6 << 24;

const ORDER_OF_SIGNS: &str = "_-‐‒–—―・,、;:!¡?¿.。·'‹›\"«»()[]{}〈〉《》「」『』【】〔〕§¶@*/\\&#%‰†‡•′※`^°©®←→↑↓+±÷×<=>¬|¦~¤¢$£¥€";

fn weight(character: char, is_chinese: bool) -> u32 {
    let code = u32::from(character);
    let chinese = if is_chinese {
        CHINESE_FIRST
    } else {
        CHINESE_LAST
    };
    match character {
        _ if character.is_whitespace() => SPACES + code,
        '\u{4E00}'..='\u{9FFF}' => chinese + pinyin_rank(code - 0x4E00),
        // The rare ones come after all others.
        '\u{3400}'..='\u{4DBF}' | '\u{20000}'..='\u{3FFFF}' => chinese + 0x1_0000 + code,
        _ if character.is_alphanumeric() => LETTERS + code,
        _ => match ORDER_OF_SIGNS.chars().position(|sign| sign == character) {
            Some(place) => SIGNS + place as u32,
            None => OTHER_SIGNS + code,
        },
    }
}

/// The places of the characters from U+4E00 to U+9FFF when they are sorted by their pronunciation, with two bytes each. A character that is read in several ways has only one place. They come from ICU, by way of .NET:
///
/// ```csharp
/// var rules = CultureInfo.GetCultureInfo("zh-CN").CompareInfo;
/// var sorted = Enumerable.Range(0x4E00, 0x5200).Select(code => ((char)code).ToString()).Order(Comparer<string>.Create(rules.Compare));
/// ```
static PINYIN: &[u8; 2 * 0x5200] = include_bytes!("pinyin.bin");

fn pinyin_rank(index: u32) -> u32 {
    let start = 2 * index as usize;
    u16::from_le_bytes([PINYIN[start], PINYIN[start + 1]]).into()
}

#[cfg(test)]
mod tests {
    use std::cmp::Ordering;

    use serde::Deserialize;

    use super::*;
    use crate::localization::tests::with_language;

    /// The results of CompareInfo in .NET.
    #[derive(Deserialize)]
    struct Vectors {
        english: Vec<String>,
        chinese: Vec<String>,
        contains: Vec<(String, String, bool)>,
    }

    fn vectors() -> Vectors {
        serde_json::from_str(include_str!("../../tests/vectors/search.json")).unwrap()
    }

    fn compare(a: &str, b: &str) -> Ordering {
        SortKey::new(a).cmp(&SortKey::new(b))
    }

    fn assert_sorted(expected: &[String]) {
        // Begins with another order.
        let mut sorted = expected.to_vec();
        sorted.reverse();
        sorted.sort_by_cached_key(|text| SortKey::new(text));
        assert_eq!(sorted, expected);
    }

    #[test]
    fn titles_are_sorted_as_in_dotnet() {
        assert_sorted(&vectors().english);
        with_language(Language::Chinese, || assert_sorted(&vectors().chinese));
    }

    #[test]
    fn searches_find_the_same_as_in_dotnet() {
        for (text, query, is_found) in vectors().contains {
            assert_eq!(search_matches(&text, &query), is_found, "{query} in {text}");
        }
    }

    #[test]
    fn numbers_may_be_as_long_as_they_like() {
        let long = "9".repeat(400);
        assert_eq!(compare(&long, &format!("1{long}")), Ordering::Less);
        assert_eq!(compare("0", "00"), Ordering::Less);
        assert_eq!(compare("a0", "a1"), Ordering::Less);
        assert_eq!(compare("1.5", "1.10"), Ordering::Less);
    }

    #[test]
    fn simple_texts_are_folded_like_all_others() {
        let simple: String = (0..128).map(char::from).collect();
        let accent = format!("{simple}é");
        assert_eq!(format!("{}e", folded(&simple)), folded(&accent));
        assert_eq!(folded("Tab\tand\u{7F}\u{0} END"), "tab\tand end");
    }

    #[test]
    fn every_character_has_one_place() {
        let mut ranks: Vec<_> = (0..0x5200).map(pinyin_rank).collect();
        ranks.sort_unstable();
        assert!(ranks.into_iter().eq(0..0x5200));
        let english = compare("茶", "tea");
        let chinese = with_language(Language::Chinese, || compare("茶", "tea"));
        assert_eq!((english, chinese), (Ordering::Greater, Ordering::Less));
    }
}
