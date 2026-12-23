use crate::text::characters::{composed, is_digit, lowercased};

/// Ignores case, surrounding and repeated spaces, curly quotes, dash variants and thousands separators.
pub fn normalize(answer: &str) -> String {
    let plain = lowercased(&composed(answer))
        .chars()
        .map(plain_sign)
        .collect();
    let text = without_thousands_separators(plain);
    text.split_whitespace().collect::<Vec<_>>().join(" ")
}

pub fn matches(response: &str, accepted: &[String]) -> bool {
    let normalized = normalize(response);
    !normalized.is_empty()
        && accepted
            .iter()
            .any(|answer| normalize(answer) == normalized)
}

fn plain_sign(character: char) -> char {
    match character {
        '’' | '‘' => '\'',
        '“' | '”' => '"',
        '–' | '—' | '‑' => '-',
        other => other,
    }
}

/// Removes a comma between a digit and exactly three more: 1,000 but not 12,34.
fn without_thousands_separators(text: Vec<char>) -> String {
    let is_digit_at = |position: usize| text.get(position).is_some_and(|other| is_digit(*other));
    let is_separator = |position: usize| {
        text[position] == ','
            && position > 0
            && is_digit_at(position - 1)
            && (1..=3).all(|distance| is_digit_at(position + distance))
            && !is_digit_at(position + 4)
    };
    let kept = (0..text.len()).filter(|position| !is_separator(*position));
    kept.map(|position| text[position]).collect()
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn spelling_variants_match() {
        for (response, accepted, expected) in [
            ("Forest", "forest", true),
            ("  354   FOREST ", "354 Forest", true),
            ("november 1st", "1 November|November 1st", true),
            ("children’s", "children's", true),
            ("1,000", "1000", true),
            ("1000", "1,000", true),
            ("1,234,567", "1234567", true),
            ("12,34", "1234", false),
            ("1,0000", "10000", false),
            (",000", "000", false),
            ("", "a", false),
            ("   ", "a", false),
            ("forests", "forest", false),
            ("part time", "part-time", false),
            ("part–time", "part-time", true),
            ("cafe\u{301}", "CAFÉ", true),
            ("istanbul", "İstanbul", false),
        ] {
            let accepted: Vec<_> = accepted.split('|').map(String::from).collect();
            assert_eq!(matches(response, &accepted), expected, "{response}");
        }
    }
}
