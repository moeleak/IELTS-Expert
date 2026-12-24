//! Builds a passage from its two sources. The segments with sentence indexes are authoritative; headings, introductions and footnotes are added back from the article.

use std::collections::{HashMap, HashSet};

use ielts_core::model::{
    Block, ParagraphRole, Passage, PassageParagraph, PassageSentence, plain_text,
};
use ielts_core::text::characters::{is_letter_or_number, lowercased};

use super::html_converter::HtmlConverter;
use super::raw_data::RawSegment;
use super::text::collapse;

pub struct BuiltPassage {
    pub passage: Passage,
    /// The index of each raw paragraph in the passage.
    pub positions: Vec<usize>,
}

pub fn build(segments: &[RawSegment], article: Option<&str>, fallback_title: &str) -> BuiltPassage {
    let raw = segments.iter().map(|segment| {
        let sentences = segment.sentences.iter().map(|sentence| PassageSentence {
            index: Some(sentence.index),
            text: collapse(&sentence.text),
        });
        PassageParagraph {
            role: ParagraphRole::Body,
            label: None,
            sentences: sentences.collect(),
        }
    });
    let (body, body_index) = labelled(raw.collect());

    let mut title = fallback_title.to_owned();
    // What comes before each paragraph of the body, and at the end.
    let mut notes: Vec<Vec<String>> = vec![Vec::new(); body.len() + 1];
    if let Some(article) = article {
        // The two sources may split the same paragraph differently, so compare with the whole text instead of paragraph by paragraph.
        let segments: Vec<_> = segments
            .iter()
            .map(|segment| words(&segment.text()))
            .collect();
        let mut owners: HashMap<&[String], HashSet<usize>> = HashMap::new();
        for (index, words) in segments.iter().enumerate() {
            for shingle in shingles(words) {
                owners.entry(shingle).or_default().insert(index);
            }
        }
        let mut next = 0;
        for (order, text) in paragraphs(article).into_iter().enumerate() {
            let words = words(&text);
            if order == 0 && words.len() <= 20 {
                title = text;
                continue;
            }
            let wanted = shingles(&words);
            let found: Vec<_> = wanted
                .iter()
                .filter_map(|shingle| owners.get(shingle))
                .collect();
            // A few words may differ; the paragraph counts as included when at least 60 % of its three-word sequences match.
            if !wanted.is_empty() && found.len() * 10 >= wanted.len() * 6 {
                // A short sentence may appear later by coincidence and can't be used to find a position.
                if words.len() < 15 {
                    continue;
                }
                let mut hits: HashMap<usize, usize> = HashMap::new();
                for index in found.iter().copied().flatten() {
                    *hits.entry(*index).or_default() += 1;
                }
                let hits = hits
                    .into_iter()
                    .filter(|(_, count)| count * 5 >= found.len());
                if let Some(last) = hits.map(|(index, _)| index).max() {
                    next = body_index[last] + 1;
                }
                continue;
            }
            // Paragraphs with a letter are another wording of the body; sentence indexes only match the segments, so those win.
            let label = parse_label(&text).map(|(label, _)| label);
            let position = label.and_then(|label| {
                body.iter()
                    .position(|paragraph| paragraph.label == Some(label.into()))
            });
            if let Some(position) = position {
                next = position + 1;
            } else {
                notes[next].push(text);
            }
        }
    }

    let mut paragraphs = Vec::new();
    let mut starts = Vec::new();
    for (notes, paragraph) in notes
        .into_iter()
        .zip(body.into_iter().map(Some).chain([None]))
    {
        paragraphs.extend(notes.into_iter().map(note));
        if let Some(paragraph) = paragraph {
            starts.push(paragraphs.len());
            paragraphs.push(paragraph);
        }
    }
    BuiltPassage {
        passage: Passage { title, paragraphs },
        positions: body_index.into_iter().map(|index| starts[index]).collect(),
    }
}

fn note(text: String) -> PassageParagraph {
    PassageParagraph {
        role: ParagraphRole::Note,
        label: None,
        sentences: vec![PassageSentence { index: None, text }],
    }
}

/// A leading "A " is a paragraph letter only when A, B, C… appear in sequence; otherwise it may be an article.
/// A separate "Section A" joins the next paragraph. The second list holds the new index of each paragraph.
fn labelled(paragraphs: Vec<PassageParagraph>) -> (Vec<PassageParagraph>, Vec<usize>) {
    let mut found: HashMap<usize, char> = HashMap::new();
    for (index, paragraph) in paragraphs.iter().enumerate() {
        let first = paragraph.sentences.first();
        let Some((label, _)) = first.and_then(|sentence| parse_label(&sentence.text)) else {
            continue;
        };
        if u32::from(label) == u32::from('A') + found.len() as u32 {
            found.insert(index, label);
        } else if label == 'A' && found.len() == 1 {
            found = HashMap::from([(index, label)]);
        }
    }
    if found.len() < 3 {
        let indexes = (0..paragraphs.len()).collect();
        return (paragraphs, indexes);
    }

    let count = paragraphs.len();
    let mut result: Vec<PassageParagraph> = Vec::new();
    let mut indexes = Vec::new();
    let mut pending = None;
    for (index, mut paragraph) in paragraphs.into_iter().enumerate() {
        indexes.push(result.len());
        let mut label = pending.take();
        if let Some(own) = found.get(&index) {
            label = Some(*own);
            let first = &mut paragraph.sentences[0];
            let rest = parse_label(&first.text)
                .map_or("", |(_, rest)| rest)
                .to_owned();
            if rest.is_empty() {
                paragraph.sentences.remove(0);
            } else {
                first.text = rest;
            }
            if paragraph.sentences.is_empty()
                && index + 1 < count
                && !found.contains_key(&(index + 1))
            {
                pending = label;
                continue;
            }
        }
        paragraph.label = label.map(String::from);
        result.push(paragraph);
    }
    (result, indexes)
}

/// Recognises "A …", "A.", "(A) …" and a separate "Section A", and returns the letter and the text after it.
fn parse_label(text: &str) -> Option<(char, &str)> {
    let letter = |text: &str| text.chars().next().filter(char::is_ascii_uppercase);
    if let Some(section) = text.strip_prefix("Section")
        && section.starts_with(char::is_whitespace)
    {
        let section = section.trim_start();
        let label = letter(section)?;
        return matches!(&section[1..], "" | ".").then_some((label, ""));
    }
    let (label, rest) = match text.strip_prefix('(') {
        Some(text) => (letter(text)?, text[1..].strip_prefix(')')?),
        None => (letter(text)?, &text[1..]),
    };
    let rest = rest.strip_prefix('.').unwrap_or(rest);
    let is_separate = rest.is_empty() || rest.starts_with(char::is_whitespace);
    is_separate.then(|| (label, rest.trim_start()))
}

fn paragraphs(article: &str) -> Vec<String> {
    let blocks = HtmlConverter::default().blocks_from(article);
    let texts = blocks.iter().filter_map(|block| match block {
        Block::Text { content } => Some(collapse(&plain_text(&content.inlines))),
        _ => None,
    });
    texts.filter(|text| !text.is_empty()).collect()
}

fn words(text: &str) -> Vec<String> {
    let text = lowercased(text);
    let words = text.split(|character| !is_letter_or_number(character));
    words
        .filter(|word| !word.is_empty())
        .map(String::from)
        .collect()
}

/// All sequences of three words, or the whole text if it is shorter.
fn shingles(words: &[String]) -> HashSet<&[String]> {
    match words.len() {
        0 => HashSet::new(),
        1..3 => HashSet::from([words]),
        _ => words.windows(3).collect(),
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::importer::raw_data::RawSentence;

    fn segments(paragraphs: &[&[&str]]) -> Vec<RawSegment> {
        let mut indexes = 0..;
        let mut segment = |sentences: &&[&str]| RawSegment {
            speaker: None,
            sentences: sentences
                .iter()
                .zip(&mut indexes)
                .map(|(text, index)| RawSentence {
                    index,
                    text: (*text).into(),
                    start: None,
                    end: None,
                })
                .collect(),
            words: None,
        };
        paragraphs.iter().map(&mut segment).collect()
    }

    fn built(paragraphs: &[&[&str]]) -> BuiltPassage {
        build(&segments(paragraphs), None, "T")
    }

    fn labels(passage: &Passage) -> Vec<Option<&str>> {
        passage
            .paragraphs
            .iter()
            .map(|paragraph| paragraph.label.as_deref())
            .collect()
    }

    fn sentence(index: isize, text: &str) -> PassageSentence {
        PassageSentence {
            index: Some(index),
            text: text.into(),
        }
    }

    #[test]
    fn label_styles() {
        for first in ["A First point.", "(A) First point.", "A. First point."] {
            let passage = built(&[&[first], &["B Second."], &["C Third."]]).passage;
            assert_eq!(labels(&passage), [Some("A"), Some("B"), Some("C")]);
            assert_eq!(
                passage.paragraphs[0].sentences,
                [sentence(0, "First point.")]
            );
        }
    }

    #[test]
    fn label_as_its_own_sentence_or_paragraph() {
        let own = built(&[&["A.", "One."], &["B.", "Two."], &["C.", "Three."]]).passage;
        let sentences: Vec<_> = own
            .paragraphs
            .into_iter()
            .map(|paragraph| paragraph.sentences)
            .collect();
        assert_eq!(
            sentences,
            [
                [sentence(1, "One.")],
                [sentence(3, "Two.")],
                [sentence(5, "Three.")]
            ]
        );

        let sections = built(&[
            &["Section A"],
            &["One."],
            &["More."],
            &["Section B"],
            &["Two."],
            &["Section C"],
            &["Three."],
        ]);
        assert_eq!(
            labels(&sections.passage),
            [Some("A"), None, Some("B"), Some("C")]
        );
        assert_eq!(sections.positions, [0, 0, 1, 2, 2, 3, 3]);
    }

    #[test]
    fn article_beginning_with_an_article_is_not_a_label() {
        let passage = built(&[
            &["A new study began."],
            &["Between 1990 and 2000."],
            &["Costs rose."],
        ])
        .passage;
        assert_eq!(labels(&passage), [None; 3]);
        assert_eq!(
            passage.paragraphs[0].sentences[0].text,
            "A new study began."
        );
    }

    #[test]
    fn title_intro_and_footnote_are_restored_in_place() {
        let one = "Tea was first grown in the hills of southern China many centuries ago by farmers who sold leaves.";
        let two = "Traders carried it west along the river and the drink called green tea became popular in every port city.";
        let other = two.replace("every", "each");
        let article = format!(
            "<div><strong>Green Tea</strong></div><div>&nbsp;</div><div><em>How a leaf conquered everything.</em></div><p>{one}</p><p>{other}</p><p>*Port: a harbour town.</p>"
        );
        let BuiltPassage { passage, positions } =
            build(&segments(&[&[one], &[two]]), Some(&article), "Fallback");
        assert_eq!(passage.title, "Green Tea");
        let roles: Vec<_> = passage
            .paragraphs
            .iter()
            .map(|paragraph| paragraph.role)
            .collect();
        let (body, note) = (ParagraphRole::Body, ParagraphRole::Note);
        assert_eq!(roles, [note, body, body, note]);
        assert_eq!(
            passage.paragraphs[0].sentences[0].text,
            "How a leaf conquered everything."
        );
        assert_eq!(positions, [1, 2]);
    }

    /// The article may have another wording of a paragraph than the segments.
    #[test]
    fn paragraphs_with_a_known_letter_are_not_repeated() {
        let article = "<p>T</p><p>A Something else entirely.</p><p>Between the two.</p><p>B Also different.</p><p>D Unknown letter.</p>";
        let passage = build(
            &segments(&[&["A One."], &["B Two."], &["C Three."]]),
            Some(article),
            "",
        )
        .passage;
        let texts: Vec<_> = passage
            .paragraphs
            .iter()
            .map(|paragraph| paragraph.sentences[0].text.as_str())
            .collect();
        assert_eq!(
            texts,
            [
                "One.",
                "Between the two.",
                "Two.",
                "D Unknown letter.",
                "Three."
            ]
        );
    }

    #[test]
    fn letters_stand_alone() {
        for (text, expected) in [
            ("A text", Some(('A', "text"))),
            ("(B). text", Some(('B', "text"))),
            ("C.", Some(('C', ""))),
            ("Section D", Some(('D', ""))),
            ("Section E.", Some(('E', ""))),
            ("Section F text", None),
            ("Sections", None),
            ("Apple", None),
            ("(A text", None),
            ("a text", None),
            ("A.B", None),
            ("", None),
        ] {
            assert_eq!(parse_label(text), expected, "{text}");
        }
    }
}
