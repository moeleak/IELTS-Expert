use super::TextSpan;
use super::characters::utf16_length;
use crate::Num;
use crate::model::Inline;

/// Stands for a blank in the text.
pub const BLANK_CHARACTER: char = '\u{FFFC}';

/// A piece of annotatable text: the joined string and its parts.
/// Each blank takes one character, so annotation ranges don't change when questions are answered.
#[derive(Debug, Clone, Default, PartialEq, Eq, uniffi::Record)]
pub struct TextContent {
    pub text: String,
    pub parts: Vec<TextPart>,
}

/// A run of text with one style, a line break or a blank, and its place in the text.
#[derive(Debug, Clone, PartialEq, Eq, uniffi::Record)]
pub struct TextPart {
    pub inline: Inline,
    pub span: TextSpan,
}

#[uniffi::export]
pub fn text_content(inlines: &[Inline]) -> TextContent {
    TextContent::new(inlines)
}

impl TextContent {
    pub fn new(inlines: &[Inline]) -> Self {
        let mut content = Self::default();
        let mut start = 0;
        for inline in inlines {
            let mut blank = [0; 4];
            let piece = match inline {
                Inline::Text { value, .. } => value,
                Inline::LineBreak => "\n",
                Inline::Blank { .. } => BLANK_CHARACTER.encode_utf8(&mut blank),
            };
            if piece.is_empty() {
                continue;
            }
            let span = TextSpan::new(start, utf16_length(piece));
            start = span.end();
            content.text.push_str(piece);
            content.parts.push(TextPart {
                inline: inline.clone(),
                span,
            });
        }
        content
    }

    pub fn length(&self) -> Num {
        self.parts.last().map_or(0, |part| part.span.end())
    }

    pub fn blanks(&self) -> Vec<Num> {
        let numbers = self.parts.iter().filter_map(|part| match part.inline {
            Inline::Blank { number } => Some(number),
            _ => None,
        });
        numbers.collect()
    }

    fn visible(&self, range: TextSpan) -> TextSpan {
        range.intersect(TextSpan::new(0, self.length()))
    }

    fn blanks_before(&self, offset: Num) -> Num {
        let is_before = |part: &&TextPart| {
            matches!(part.inline, Inline::Blank { .. }) && part.span.start < offset
        };
        self.parts.iter().filter(is_before).count() as Num
    }
}

impl From<&str> for TextContent {
    fn from(text: &str) -> Self {
        Self::new(&[Inline::Text {
            value: text.into(),
            style: Default::default(),
        }])
    }
}

#[uniffi::export]
impl TextContent {
    /// The selected text, with blanks written as underscores.
    pub fn quote(&self, range: TextSpan) -> String {
        let visible = self.visible(range);
        let units: Vec<_> = self
            .text
            .encode_utf16()
            .skip(visible.start as usize)
            .take(visible.length as usize)
            .collect();
        String::from_utf16_lossy(&units)
            .replace(BLANK_CHARACTER, "____")
            .replace('\n', " ")
    }

    /// The range for a highlighter of RichTextBlock on Windows, which doesn't count blanks. It is cut to the text; null when it covers no characters.
    pub fn highlighter_span(&self, range: TextSpan) -> Option<TextSpan> {
        let visible = self.visible(range);
        let start = visible.start - self.blanks_before(visible.start);
        let span = TextSpan::between(start, visible.end() - self.blanks_before(visible.end()));
        (!visible.is_empty() && !span.is_empty()).then_some(span)
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn text(value: &str) -> Inline {
        Inline::Text {
            value: value.into(),
            style: Default::default(),
        }
    }

    /// "ab", a blank, "cd", a line break and "e".
    fn content() -> TextContent {
        TextContent::new(&[
            text("ab"),
            Inline::Blank { number: 1 },
            text(""),
            text("cd"),
            Inline::LineBreak,
            text("e"),
        ])
    }

    #[test]
    fn every_part_has_its_place() {
        let content = content();
        assert_eq!(content.text, "ab\u{FFFC}cd\ne");
        let spans: Vec<_> = content.parts.iter().map(|part| part.span).collect();
        let expected = [(0, 2), (2, 1), (3, 2), (5, 1), (6, 1)];
        assert_eq!(
            spans,
            expected.map(|(start, length)| TextSpan::new(start, length))
        );
        assert_eq!((content.length(), content.blanks()), (7, vec![1]));
    }

    #[test]
    fn selection_across_a_blank_quotes_it() {
        assert_eq!(content().quote(TextSpan::new(1, 3)), "b____c");
    }

    #[test]
    fn highlighters_do_not_count_blanks() {
        let highlighter = |start, length| {
            let span = content().highlighter_span(TextSpan::new(start, length));
            span.map(|span| (span.start, span.length))
        };
        assert_eq!(highlighter(1, 3), Some((1, 2)));
        assert_eq!(highlighter(3, 4), Some((2, 4)));
        assert_eq!(highlighter(0, 2), Some((0, 2)));
        assert_eq!(highlighter(2, 1), None);
        // Text can become shorter after an update of the pack.
        assert_eq!(highlighter(6, 100), Some((5, 1)));
        assert_eq!(highlighter(50, 3), None);
        let empty = TextContent::from("");
        assert_eq!(empty.highlighter_span(TextSpan::new(0, 1)), None);
    }

    #[test]
    fn quote_is_cut_to_the_text() {
        assert_eq!(content().quote(TextSpan::new(3, 100)), "cd e");
        assert_eq!(content().quote(TextSpan::new(100, 3)), "");
        assert_eq!(content().quote(TextSpan::new(-5, 6)), "a");
        assert_eq!(content().quote(TextSpan::new(3, -1)), "");
    }

    #[test]
    fn quotes_count_utf16_units() {
        let content = TextContent::from("Tea ☕️ 😀 é.");
        assert_eq!(content.quote(TextSpan::new(4, 5)), "☕️ 😀");
        // Half of a character can't be kept.
        assert_eq!(content.quote(TextSpan::new(8, 3)), "\u{FFFD} é");
    }
}
