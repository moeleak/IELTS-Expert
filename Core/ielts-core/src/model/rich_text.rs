use serde::de::IgnoredAny;
use serde::{Deserialize, Deserializer, Serialize};

use super::json::{number, optional_number};
use crate::Num;

/// How a piece of text looks. As JSON it is a sum: 1 for bold, 2 for italic and 4 for underlined text.
#[derive(Debug, Clone, Copy, Default, PartialEq, Eq, Hash, uniffi::Record)]
pub struct InlineStyle {
    #[uniffi(default = false)]
    pub bold: bool,
    #[uniffi(default = false)]
    pub italic: bool,
    #[uniffi(default = false)]
    pub underline: bool,
}

impl From<Num> for InlineStyle {
    fn from(bits: Num) -> Self {
        Self {
            bold: bits & 1 != 0,
            italic: bits & 2 != 0,
            underline: bits & 4 != 0,
        }
    }
}

impl From<InlineStyle> for Num {
    fn from(style: InlineStyle) -> Self {
        Num::from(style.bold) + 2 * Num::from(style.italic) + 4 * Num::from(style.underline)
    }
}

/// Inline content: styled text, a line break, or a blank with the number of its question. As JSON: `{"text":"…","style":1}`, `{"break":true}`, `{"blank":3}`.
#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize, uniffi::Enum)]
#[serde(try_from = "InlineFields", into = "InlineFields")]
pub enum Inline {
    Text { value: String, style: InlineStyle },
    LineBreak,
    Blank { number: Num },
}

#[derive(Default, Serialize, Deserialize)]
struct InlineFields {
    #[serde(skip_serializing_if = "Option::is_none")]
    text: Option<String>,
    #[serde(
        default,
        deserialize_with = "optional_number",
        skip_serializing_if = "Option::is_none"
    )]
    style: Option<Num>,
    #[serde(
        default,
        deserialize_with = "optional_number",
        skip_serializing_if = "Option::is_none"
    )]
    blank: Option<Num>,
    /// The value doesn't matter.
    #[serde(
        rename = "break",
        default,
        deserialize_with = "is_present",
        skip_serializing_if = "std::ops::Not::not"
    )]
    is_break: bool,
}

fn is_present<'de, D: Deserializer<'de>>(json: D) -> Result<bool, D::Error> {
    IgnoredAny::deserialize(json).map(|_| true)
}

impl TryFrom<InlineFields> for Inline {
    type Error = &'static str;

    fn try_from(fields: InlineFields) -> Result<Self, Self::Error> {
        match fields {
            InlineFields {
                blank: Some(number),
                ..
            } => Ok(Self::Blank { number }),
            InlineFields {
                text: Some(value),
                style,
                ..
            } => Ok(Self::Text {
                value,
                style: style.unwrap_or_default().into(),
            }),
            InlineFields { is_break: true, .. } => Ok(Self::LineBreak),
            _ => Err("unknown inline content"),
        }
    }
}

impl From<Inline> for InlineFields {
    fn from(inline: Inline) -> Self {
        match inline {
            Inline::Text { value, style } => Self {
                text: Some(value),
                style: Some(style.into()).filter(|bits| *bits != 0),
                ..Self::default()
            },
            Inline::LineBreak => Self {
                is_break: true,
                ..Self::default()
            },
            Inline::Blank { number } => Self {
                blank: Some(number),
                ..Self::default()
            },
        }
    }
}

/// A block of text, a table, or a bordered box of a flow chart. As JSON: `{"text":{…}}`, `{"table":{…}}`, `{"box":[…]}`.
#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize, uniffi::Enum)]
#[serde(try_from = "BlockFields", into = "BlockFields")]
pub enum Block {
    Text { content: BlockText },
    Table { content: BlockTable },
    Box { content: Vec<Block> },
}

#[derive(Default, Serialize, Deserialize)]
struct BlockFields {
    #[serde(skip_serializing_if = "Option::is_none")]
    text: Option<BlockText>,
    #[serde(skip_serializing_if = "Option::is_none")]
    table: Option<BlockTable>,
    #[serde(rename = "box", skip_serializing_if = "Option::is_none")]
    blocks: Option<Vec<Block>>,
}

impl TryFrom<BlockFields> for Block {
    type Error = &'static str;

    fn try_from(fields: BlockFields) -> Result<Self, Self::Error> {
        let text = fields.text.map(|content| Self::Text { content });
        let table = fields.table.map(|content| Self::Table { content });
        let blocks = fields.blocks.map(|content| Self::Box { content });
        text.or(table).or(blocks).ok_or("unknown block")
    }
}

impl From<Block> for BlockFields {
    fn from(block: Block) -> Self {
        let mut fields = Self::default();
        match block {
            Block::Text { content } => fields.text = Some(content),
            Block::Table { content } => fields.table = Some(content),
            Block::Box { content } => fields.blocks = Some(content),
        }
        fields
    }
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize, uniffi::Record)]
pub struct BlockText {
    pub inlines: Vec<Inline>,
    pub centered: bool,
    #[serde(deserialize_with = "number")]
    pub indent: Num,
    pub bullet: Option<String>,
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize, uniffi::Record)]
pub struct BlockTable {
    pub bordered: bool,
    pub rows: Vec<Vec<TableCell>>,
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize, uniffi::Record)]
#[serde(rename_all = "camelCase")]
pub struct TableCell {
    pub blocks: Vec<Block>,
    pub is_header: bool,
    #[serde(deserialize_with = "number")]
    pub column_span: Num,
    #[serde(deserialize_with = "number")]
    pub row_span: Num,
}

pub fn plain_text(inlines: &[Inline]) -> String {
    let texts = inlines.iter().map(|inline| match inline {
        Inline::Text { value, .. } => value,
        Inline::LineBreak => "\n",
        Inline::Blank { .. } => "____",
    });
    texts.collect()
}

pub fn inline_blanks(inlines: &[Inline]) -> Vec<Num> {
    let numbers = inlines.iter().filter_map(|inline| match inline {
        Inline::Blank { number } => Some(*number),
        _ => None,
    });
    numbers.collect()
}

/// The numbers of all blanks in reading order.
pub fn block_blanks(blocks: &[Block]) -> Vec<Num> {
    let numbers = blocks.iter().flat_map(|block| match block {
        Block::Text { content } => inline_blanks(&content.inlines),
        Block::Table { content } => {
            let cells = content.rows.iter().flatten();
            cells.flat_map(|cell| block_blanks(&cell.blocks)).collect()
        }
        Block::Box { content } => block_blanks(content),
    });
    numbers.collect()
}

#[cfg(test)]
mod tests {
    use serde_json::{from_slice, from_str};

    use super::*;
    use crate::model::json;

    fn text(value: &str, bits: Num) -> Inline {
        Inline::Text {
            value: value.into(),
            style: bits.into(),
        }
    }

    #[test]
    fn inline_content_is_short() {
        for (inline, expected) in [
            (text("a", 0), r#"{"text":"a"}"#),
            (text("", 0), r#"{"text":""}"#),
            (text("a", 5), r#"{"style":5,"text":"a"}"#),
            (text("a", 2), r#"{"style":2,"text":"a"}"#),
            (Inline::LineBreak, r#"{"break":true}"#),
            (Inline::Blank { number: 3 }, r#"{"blank":3}"#),
        ] {
            let written = json::write(&inline);
            assert_eq!(String::from_utf8_lossy(&written), expected);
            assert_eq!(from_slice::<Inline>(&written).unwrap(), inline);
        }
    }

    #[test]
    fn styles_are_a_sum() {
        for bits in 0..8 {
            assert_eq!(Num::from(InlineStyle::from(bits)), bits);
        }
        let style = InlineStyle {
            bold: true,
            underline: true,
            ..Default::default()
        };
        assert_eq!(
            from_str::<Inline>(r#"{"text":"a","style":5}"#).unwrap(),
            Inline::Text {
                value: "a".into(),
                style
            }
        );
    }

    #[test]
    fn plain_text_shows_blanks_as_underscores() {
        let inlines = [
            text("Cost: £", 1),
            Inline::Blank { number: 4 },
            Inline::LineBreak,
            text("per day", 0),
            Inline::Blank { number: 5 },
        ];
        assert_eq!(plain_text(&inlines), "Cost: £____\nper day____");
        assert_eq!(inline_blanks(&inlines), [4, 5]);
    }

    #[test]
    fn blanks_are_in_reading_order() {
        let line = |number| Block::Text {
            content: BlockText {
                inlines: vec![Inline::Blank { number }],
                centered: false,
                indent: 0,
                bullet: None,
            },
        };
        let cell = |number| TableCell {
            blocks: vec![line(number)],
            is_header: false,
            column_span: 1,
            row_span: 1,
        };
        let table = Block::Table {
            content: BlockTable {
                bordered: true,
                rows: vec![vec![cell(2), cell(3)], vec![cell(4)]],
            },
        };
        let blocks = [
            line(1),
            Block::Box {
                content: vec![table, line(5)],
            },
            line(6),
        ];
        assert_eq!(block_blanks(&blocks), [1, 2, 3, 4, 5, 6]);
    }
}
