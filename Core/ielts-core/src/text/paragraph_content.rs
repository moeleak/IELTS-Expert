use super::TextSpan;
use super::characters::utf16_length;
use crate::Num;
use crate::model::PassageParagraph;

/// The whole text of a paragraph and the position of each sentence in it.
#[derive(Debug, Clone, Default, PartialEq, Eq, uniffi::Record)]
pub struct ParagraphContent {
    pub text: String,
    /// Only the sentences with an index.
    pub sentences: Vec<SentenceSpan>,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, uniffi::Record)]
pub struct SentenceSpan {
    pub index: Num,
    pub span: TextSpan,
}

#[uniffi::export]
pub fn paragraph_content(paragraph: &PassageParagraph) -> ParagraphContent {
    ParagraphContent::new(paragraph)
}

/// The first paragraph with one of the sentences from `first` to `last`.
#[uniffi::export]
pub fn paragraph_of(paragraphs: &[ParagraphContent], first: Num, last: Num) -> Option<Num> {
    let position = paragraphs
        .iter()
        .position(|paragraph| paragraph.range(first, last).is_some());
    position.map(|position| position as Num)
}

impl ParagraphContent {
    pub fn new(paragraph: &PassageParagraph) -> Self {
        let mut content = Self::default();
        let mut end = 0;
        for sentence in &paragraph.sentences {
            if end > 0 {
                content.text.push(' ');
                end += 1;
            }
            let span = TextSpan::new(end, utf16_length(&sentence.text));
            if let Some(index) = sentence.index {
                content.sentences.push(SentenceSpan { index, span });
            }
            content.text.push_str(&sentence.text);
            end = span.end();
        }
        content
    }
}

#[uniffi::export]
impl ParagraphContent {
    /// The range covering the sentences from `first` to `last`, or null if there is none.
    pub fn range(&self, first: Num, last: Num) -> Option<TextSpan> {
        let sentences = self.sentences.iter();
        sentences
            .filter(|sentence| (first..=last).contains(&sentence.index))
            .map(|sentence| sentence.span)
            .reduce(|range, span| range.union(span))
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::model::{ParagraphRole, PassageSentence};

    fn paragraph(sentences: &[(Option<Num>, &str)]) -> ParagraphContent {
        let sentences = sentences.iter().map(|(index, text)| PassageSentence {
            index: *index,
            text: (*text).into(),
        });
        ParagraphContent::new(&PassageParagraph {
            role: ParagraphRole::Body,
            label: None,
            sentences: sentences.collect(),
        })
    }

    #[test]
    fn sentences_keep_their_positions_in_utf16() {
        let content = paragraph(&[
            (None, "Note."),
            (Some(4), "Tea ☕️ first."),
            (Some(5), "Then milk."),
            (Some(6), "End."),
        ]);
        assert_eq!(content.text, "Note. Tea ☕️ first. Then milk. End.");
        let range = content.range(5, 6).unwrap();
        let text = super::super::TextContent::from(content.text.as_str());
        assert_eq!(text.quote(range), "Then milk. End.");
        assert_eq!(content.range(0, 4), Some(TextSpan::new(6, 13)));
        assert_eq!(content.range(9, 12), None);
        assert_eq!(content.range(6, 5), None);
    }

    #[test]
    fn the_first_paragraph_with_a_sentence_is_found() {
        let paragraphs = [
            paragraph(&[(None, "Title")]),
            paragraph(&[(Some(0), "A."), (Some(1), "B.")]),
            paragraph(&[(Some(2), "C.")]),
        ];
        assert_eq!(paragraph_of(&paragraphs, 1, 2), Some(1));
        assert_eq!(paragraph_of(&paragraphs, 2, 2), Some(2));
        assert_eq!(paragraph_of(&paragraphs, 3, 9), None);
    }
}
