//! Cleaning texts of the original data, which contain invisible characters in unexpected places.

const ZERO_WIDTH_SPACE: char = '\u{200B}';

/// Leaves single spaces between words and none around them.
pub fn collapse(text: &str) -> String {
    let text = text.replace(ZERO_WIDTH_SPACE, "");
    text.split_whitespace().collect::<Vec<_>>().join(" ")
}

pub fn trimmed(text: &str) -> &str {
    text.trim_matches(|character: char| character.is_whitespace() || character == ZERO_WIDTH_SPACE)
}

/// The number at the end of texts such as "Part 3".
pub fn last_number<T: std::str::FromStr>(text: &str) -> Option<T> {
    text.split_whitespace().next_back()?.parse().ok()
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn invisible_characters_are_removed() {
        assert_eq!(collapse(" a\u{200B}b \u{A0}\n c\u{200B} "), "ab c");
        assert_eq!(collapse("\u{200B} "), "");
        assert_eq!(trimmed("\u{3000}\n a  b\u{200B}\t"), "a  b");
    }

    #[test]
    fn parts_are_the_number_at_the_end() {
        assert_eq!(last_number("Part 3"), Some(3));
        assert_eq!(last_number("Section 12 "), Some(12));
        assert_eq!(last_number::<i32>("Part A"), None);
        assert_eq!(last_number::<i32>(""), None);
    }
}
