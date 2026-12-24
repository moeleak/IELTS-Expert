use super::sentence_tracker::milliseconds;
use crate::Num;
use crate::model::TranscriptSentence;
use crate::text::TextSpan;
use crate::text::characters::utf16_length;

/// Where the words of a sentence are in its text, and when they are spoken.
#[derive(Debug, uniffi::Object)]
pub struct SentenceWords {
    words: Vec<(Option<TextSpan>, Num)>,
}

#[uniffi::export]
impl SentenceWords {
    #[uniffi::constructor]
    pub fn new(sentence: &TranscriptSentence) -> Self {
        let mut rest = sentence.text.as_str();
        let mut start = 0;
        let words = sentence.words.iter().map(|word| {
            let text = word.text.trim();
            // The text may be written in another way than the words. Then this word can't be highlighted.
            let place = rest.find(text).filter(|_| !text.is_empty());
            let range = place.map(|place| {
                start += utf16_length(&rest[..place]);
                let range = TextSpan::new(start, utf16_length(text));
                start = range.end();
                rest = &rest[place + text.len()..];
                range
            });
            (range, word.start)
        });
        Self {
            words: words.collect(),
        }
    }

    /// Where a word is in the text.
    pub fn range_of(&self, word: Num) -> Option<TextSpan> {
        self.words.get(usize::try_from(word).ok()?)?.0
    }

    /// The position of the word at a place in the text. The space after a word belongs to it.
    pub fn word_at(&self, offset: Num) -> Option<Num> {
        let found = self.words.iter().rposition(|(range, _)| {
            // Words are found in the order of the text.
            range.is_some_and(|range| range.start <= offset)
        });
        found.map(|word| word as Num)
    }

    /// The position of the word that is spoken at a time in seconds; nothing before the first one.
    pub fn spoken_at(&self, time: f64) -> Option<Num> {
        let time = milliseconds(time);
        let found = self.words.iter().rposition(|(_, start)| *start <= time);
        found.map(|word| word as Num)
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::model::TranscriptWord;
    use crate::testing::transcript;

    fn words(text: &str, words: &[&str]) -> SentenceWords {
        let words = words.iter().map(|text| TranscriptWord {
            text: (*text).into(),
            start: 0,
            end: 1,
        });
        SentenceWords::new(&TranscriptSentence {
            index: 0,
            text: text.into(),
            start: 0,
            end: 1,
            words: words.collect(),
        })
    }

    #[test]
    fn words_are_found_in_the_sentence() {
        let same = words("The tea, the milk.", &["The", "tea,", "the", "milk."]);
        let ranges = [0, 2, 3].map(|word| same.range_of(word).unwrap());
        let expected = [(0, 3), (9, 3), (13, 5)].map(|(start, length)| TextSpan { start, length });
        assert_eq!(ranges, expected);
        // Between two characters, a click belongs to the word before or after.
        let found = [0, 3, 4, 13, 18].map(|offset| same.word_at(offset).unwrap());
        assert_eq!(found, [0, 0, 1, 3, 3]);
        assert_eq!((same.range_of(4), same.range_of(-1)), (None, None));

        let different = words("“Ten” pounds", &["10", "pounds"]);
        assert_eq!(different.range_of(0), None);
        assert_eq!(different.range_of(1), Some(TextSpan::new(6, 6)));
        assert_eq!(
            (different.word_at(2), different.word_at(7)),
            (None, Some(1))
        );
        assert_eq!(words("", &[]).word_at(0), None);
    }

    #[test]
    fn places_are_counted_in_utf16() {
        let words = words("Tea ☕️ and 😀 é now", &[" and ", "😀", " ", "now"]);
        let ranges = [0, 1, 2, 3].map(|word| words.range_of(word));
        let expected = [
            Some(TextSpan::new(7, 3)),
            Some(TextSpan::new(11, 2)),
            None,
            Some(TextSpan::new(16, 3)),
        ];
        assert_eq!(ranges, expected);
    }

    #[test]
    fn words_are_found_by_time() {
        let transcript = transcript(&[(1, 3000, 4000)]);
        let words = SentenceWords::new(transcript.sentences().next().unwrap());
        let spoken = [2.9, 3.0, 3.49, 3.5, 9.0].map(|time| words.spoken_at(time));
        assert_eq!(spoken, [None, Some(0), Some(0), Some(1), Some(1)]);
    }
}
