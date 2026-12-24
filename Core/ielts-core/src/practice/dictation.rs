use crate::text::characters::{composed, is_letter_or_number, lowercased};

#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, uniffi::Enum)]
pub enum DictationState {
    Correct,
    Missed,
    Extra,
}

#[derive(Debug, Clone, PartialEq, Eq, uniffi::Record)]
pub struct DictationWord {
    pub text: String,
    pub state: DictationState,
}

/// The result of a dictation: aligns the input with the sentence word by word.
pub fn compare_dictation(input: &str, reference: &str) -> Vec<DictationWord> {
    let (expected, typed) = (words(reference), words(input));
    let (missed, extra) = difference(&expected, &typed);
    let word = |word: &Word, state| DictationWord {
        text: word.text.into(),
        state,
    };
    let mut result = Vec::new();
    let mut typed = typed.iter().zip(extra).peekable();
    for (expected, is_missed) in expected.iter().zip(missed) {
        if is_missed {
            result.push(word(expected, DictationState::Missed));
            continue;
        }
        while let Some((extra, _)) = typed.next_if(|(_, is_extra)| *is_extra) {
            result.push(word(extra, DictationState::Extra));
        }
        result.push(word(expected, DictationState::Correct));
        typed.next();
    }
    result.extend(typed.map(|(extra, _)| word(extra, DictationState::Extra)));
    result
}

struct Word<'a> {
    text: &'a str,
    /// What is compared: without case, punctuation and accents that are no part of a letter.
    key: String,
}

impl PartialEq for Word<'_> {
    fn eq(&self, other: &Self) -> bool {
        self.key == other.key
    }
}

fn words(text: &str) -> Vec<Word<'_>> {
    let words = text.split_whitespace().map(|text| {
        let mut key = lowercased(&composed(text));
        key.retain(is_letter_or_number);
        Word { text, key }
    });
    words.filter(|word| !word.key.is_empty()).collect()
}

/// The shortest difference, found with the algorithm of Myers. Of several equally short ones, it puts missed words before extra ones.
/// Returns which words of `old` were removed, and which of `current` were inserted.
fn difference<T: PartialEq>(old: &[T], current: &[T]) -> (Vec<bool>, Vec<bool>) {
    // After a number of edits, the furthest position x in the old words on each diagonal k = x − y. With n edits, only the diagonals −n, −n + 2, … n can be reached; these are the places 0 to n of a list.
    let mut trace: Vec<Vec<usize>> = Vec::new();
    let mut previous = vec![0];
    'search: loop {
        let edits = trace.len();
        let mut furthest = Vec::with_capacity(edits + 1);
        for place in 0..=edits {
            let mut x = if comes_from_above(&previous, place, edits) {
                previous[place]
            } else {
                previous[place - 1] + 1
            };
            let mut y = x + edits - 2 * place;
            while x < old.len() && y < current.len() && old[x] == current[y] {
                (x, y) = (x + 1, y + 1);
            }
            if x >= old.len() && y >= current.len() {
                trace.push(previous);
                break 'search;
            }
            furthest.push(x);
        }
        trace.push(previous);
        previous = furthest;
    }

    let (mut removed, mut inserted) = (vec![false; old.len()], vec![false; current.len()]);
    let (mut x, mut y) = (old.len(), current.len());
    for (edits, previous) in trace.iter().enumerate().skip(1).rev() {
        let place = (x + edits - y) / 2;
        if comes_from_above(previous, place, edits) {
            x = previous[place];
            y = x + edits - 1 - 2 * place;
            inserted[y] = true;
        } else {
            x = previous[place - 1];
            y = x + edits + 1 - 2 * place;
            removed[x] = true;
        }
    }
    (removed, inserted)
}

/// Whether the furthest path to a place takes an inserted word as its last step, and not a removed one.
fn comes_from_above(previous: &[usize], place: usize, edits: usize) -> bool {
    place == 0 || place != edits && previous[place - 1] < previous[place]
}

#[cfg(test)]
mod tests {
    use super::*;

    /// Missed words get a minus, extra ones a plus.
    fn compare(input: &str, reference: &str) -> String {
        let words = compare_dictation(input, reference).into_iter();
        let words = words.map(|word| match word.state {
            DictationState::Correct => word.text,
            DictationState::Missed => format!("-{}", word.text),
            DictationState::Extra => format!("+{}", word.text),
        });
        words.collect::<Vec<_>>().join(" ")
    }

    #[test]
    fn case_and_punctuation_are_ignored() {
        assert_eq!(
            compare("first you have some time", "First, you have some time."),
            "First, you have some time."
        );
        assert_eq!(
            compare("dont – , cafe\u{301}", "Don’t CAFÉ."),
            "Don’t CAFÉ."
        );
        assert_eq!(compare("İ", "i"), "-i +İ");
    }

    #[test]
    fn missed_and_extra_words_are_marked() {
        assert_eq!(
            compare("the big cat on mat", "The cat sat on the mat."),
            "The +big cat -sat on -the mat."
        );
        assert_eq!(compare("", "One two"), "-One -two");
        assert_eq!(compare("one two", ""), "+one +two");
        assert_eq!(compare("", ""), "");
    }

    #[test]
    fn missed_words_come_before_extra_ones() {
        assert_eq!(compare("x y z", "a b c"), "-a -b -c +x +y +z");
        assert_eq!(compare("a x c", "a b c"), "a -b +x c");
        assert_eq!(compare("b a", "a b"), "-a b +a");
    }
}
