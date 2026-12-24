use std::collections::BTreeSet;
use std::mem;

use ielts_core::Num;
use ielts_core::model::{Block, BlockTable, BlockText, Inline, InlineStyle, TableCell};

use super::html_parser::{self, HtmlElement, HtmlNode};
use super::text::trimmed;

/// Converts question HTML into [`Block`]s. Borderless single-column tables are only used for layout and become plain paragraphs.
#[derive(Default)]
pub struct HtmlConverter {
    pub unknown_tags: BTreeSet<String>,
    pub unknown_entities: BTreeSet<String>,
}

const CONTAINERS: [&str; 8] = [
    "html", "body", "tbody", "thead", "tfoot", "section", "ul", "ol",
];
const BLOCK_TAGS: [&str; 8] = ["div", "p", "li", "table", "h1", "h2", "h3", "h4"];
const INLINE_TAGS: [&str; 10] = [
    "span", "strong", "b", "em", "i", "u", "font", "sup", "sub", "a",
];
const IGNORED: [&str; 9] = [
    "head", "title", "style", "script", "meta", "col", "colgroup", "link", "hr",
];

/// What the elements around a text say about it.
#[derive(Clone, Copy, Default)]
struct Context {
    style: InlineStyle,
    centered: bool,
    indent: Num,
}

impl Context {
    fn entering(mut self, element: &HtmlElement) -> Self {
        let tag = element.tag.as_str();
        let is_heavy = |weight: String| matches!(weight.as_str(), "bold" | "600" | "700");
        self.style.bold |= matches!(tag, "strong" | "b" | "th" | "h1" | "h2" | "h3" | "h4")
            || element.style("font-weight").is_some_and(is_heavy);
        self.style.italic |= matches!(tag, "em" | "i")
            || element
                .style("font-style")
                .is_some_and(|style| style == "italic");
        self.style.underline |= tag == "u";
        if let Some(alignment) = element.style("text-align") {
            self.centered = alignment == "center";
        }
        let padding = element
            .style("padding-left")
            .and_then(|padding| padding.replace("px", "").parse::<f64>().ok());
        if let Some(padding) = padding.filter(|padding| *padding >= 20.0) {
            self.indent += ((padding / 30.0).round() as Num).max(1);
        }
        self
    }

    fn text(self, value: &str) -> Inline {
        Inline::Text {
            value: value.into(),
            style: self.style,
        }
    }
}

impl HtmlConverter {
    pub fn blocks_from(&mut self, html: &str) -> Vec<Block> {
        let parsed = html_parser::parse(html);
        self.unknown_entities.extend(parsed.unknown_entities);
        self.blocks(&parsed.nodes, Context::default())
    }

    /// For single paragraphs such as prompts and instructions.
    pub fn inlines_from(&mut self, html: &str) -> Vec<Inline> {
        let mut result = Vec::new();
        for block in self.blocks_from(html) {
            let Block::Text { content } = block else {
                continue;
            };
            if !result.is_empty() {
                result.push(Inline::LineBreak);
            }
            if let Some(bullet) = content.bullet {
                result.push(Context::default().text(&format!("{bullet} ")));
            }
            result.extend(content.inlines);
        }
        result
    }

    fn blocks(&mut self, nodes: &[HtmlNode], context: Context) -> Vec<Block> {
        let mut result = Vec::new();
        let mut line = Vec::new();
        for node in nodes {
            let element = match node {
                HtmlNode::Text(text) => {
                    line.push(context.text(text));
                    continue;
                }
                HtmlNode::Element(element) => element,
            };
            let tag = element.tag.as_str();
            if IGNORED.contains(&tag) {
                continue;
            }
            let is_block = BLOCK_TAGS.contains(&tag);
            if !is_block && !CONTAINERS.contains(&tag) && !contains_block(element) {
                line.extend(self.inline(element, context));
                continue;
            }
            result.extend(text_block(mem::take(&mut line), context));
            let inner = context.entering(element);
            if tag == "table" {
                result.extend(self.table(element, inner));
            } else if is_block
                && element
                    .style("display")
                    .is_some_and(|display| display == "flex")
            {
                let line = self.flattened(&element.children, inner, true);
                result.extend(text_block(line, inner));
            } else {
                let content = self.blocks(&element.children, inner);
                result.extend(framed(content, is_block && is_bordered(element)));
            }
        }
        result.extend(text_block(line, context));
        result
    }

    fn inline(&mut self, element: &HtmlElement, context: Context) -> Vec<Inline> {
        match element.tag.as_str() {
            "br" => vec![Inline::LineBreak],
            "input" => {
                let number = element.attributes.get("placeholder");
                if let Some(number) = number.and_then(|number| trimmed(number).parse().ok()) {
                    vec![Inline::Blank { number }]
                } else {
                    self.unknown_tags.insert("input (without a number)".into());
                    vec![]
                }
            }
            tag => {
                if !INLINE_TAGS.contains(&tag) {
                    self.unknown_tags.insert(tag.into());
                }
                self.flattened(&element.children, context.entering(element), false)
            }
        }
    }

    /// Puts everything into one line. `is_separated` adds a space after each block.
    fn flattened(
        &mut self,
        nodes: &[HtmlNode],
        context: Context,
        is_separated: bool,
    ) -> Vec<Inline> {
        let mut result = Vec::new();
        for node in nodes {
            match node {
                HtmlNode::Text(text) => result.push(context.text(text)),
                HtmlNode::Element(element) if IGNORED.contains(&element.tag.as_str()) => {}
                HtmlNode::Element(element) if BLOCK_TAGS.contains(&element.tag.as_str()) => {
                    result.extend(self.flattened(
                        &element.children,
                        context.entering(element),
                        true,
                    ));
                    if is_separated {
                        result.push(Context::default().text(" "));
                    }
                }
                HtmlNode::Element(element) => result.extend(self.inline(element, context)),
            }
        }
        result
    }

    fn table(&mut self, element: &HtmlElement, context: Context) -> Vec<Block> {
        let mut rows = Vec::new();
        collect_rows(&element.children, &mut rows);

        let border = element
            .attributes
            .get("border")
            .and_then(|border| border.parse::<Num>().ok());
        let bordered = border.is_some_and(|border| border > 0) || is_bordered(element);
        if rows.iter().all(|row| row.len() == 1) {
            let mut content = Vec::new();
            for cell in rows.into_iter().flatten() {
                let inner = self.blocks(&cell.children, context.entering(cell));
                content.extend(framed(inner, is_bordered(cell)));
            }
            return framed(content, bordered);
        }
        let bordered = bordered || rows.iter().flatten().any(|cell| is_bordered(cell));
        let mut convert = |cell: &HtmlElement| {
            let span = |name| {
                cell.attributes
                    .get(name)
                    .and_then(|span| span.parse().ok())
                    .unwrap_or(1)
                    .max(1)
            };
            TableCell {
                blocks: self.blocks(&cell.children, context.entering(cell)),
                is_header: cell.tag == "th",
                column_span: span("colspan"),
                row_span: span("rowspan"),
            }
        };
        let rows = rows
            .into_iter()
            .map(|row| row.into_iter().map(&mut convert).collect());
        let content = BlockTable {
            bordered,
            rows: rows.collect(),
        };
        vec![Block::Table { content }]
    }
}

fn contains_block(element: &HtmlElement) -> bool {
    element.children.iter().any(|child| match child {
        HtmlNode::Element(child) => {
            BLOCK_TAGS.contains(&child.tag.as_str()) || contains_block(child)
        }
        HtmlNode::Text(_) => false,
    })
}

/// Leaves out rows without cells.
fn collect_rows<'a>(nodes: &'a [HtmlNode], rows: &mut Vec<Vec<&'a HtmlElement>>) {
    for node in nodes {
        let HtmlNode::Element(element) = node else {
            continue;
        };
        match element.tag.as_str() {
            "tr" => {
                let cells = element.children.iter().filter_map(|child| match child {
                    HtmlNode::Element(cell) if matches!(cell.tag.as_str(), "td" | "th") => {
                        Some(cell)
                    }
                    _ => None,
                });
                let cells: Vec<_> = cells.collect();
                if !cells.is_empty() {
                    rows.push(cells);
                }
            }
            "tbody" | "thead" | "tfoot" => collect_rows(&element.children, rows),
            _ => {}
        }
    }
}

fn is_bordered(element: &HtmlElement) -> bool {
    let border = element.style("border");
    border.is_some_and(|border| !border.starts_with('0') && !border.contains("none"))
}

fn framed(content: Vec<Block>, has_frame: bool) -> Vec<Block> {
    if has_frame && !content.is_empty() {
        vec![Block::Box { content }]
    } else {
        content
    }
}

const BULLETS: [char; 6] = ['•', '◦', '▪', '○', '·', '●'];

/// How many steps of indentation a space at the start of a line stands for.
fn indentation(space: char) -> f64 {
    match space {
        '\u{2003}' | '\u{3000}' => 1.0,
        '\u{2002}' => 0.5,
        '\u{A0}' => 0.25,
        _ => 0.0,
    }
}

/// Merges neighbouring text, collapses spaces, and turns leading indents and bullets into attributes.
fn text_block(mut line: Vec<Inline>, context: Context) -> Option<Block> {
    let mut leading = 0.0;
    while let Some(Inline::Text { value, .. }) = line.first_mut() {
        let start = value.len() - value.trim_start().len();
        leading += value.drain(..start).map(indentation).sum::<f64>();
        if !value.is_empty() {
            break;
        }
        line.remove(0);
    }

    let mut bullet = None;
    let is_alone = line.len() == 1;
    if let Some(Inline::Text { value, .. }) = line.first_mut() {
        let mut characters = value.chars();
        let first = characters.next().filter(|first| BULLETS.contains(first));
        if first.is_some() && !(is_alone && characters.as_str().is_empty()) {
            bullet = first;
            *value = characters.as_str().into();
        }
    }

    let inlines = normalized(line);
    if inlines.is_empty() {
        return None;
    }
    let mut indent = context.indent + leading.round() as Num;
    if matches!(bullet, Some('◦' | '○')) {
        indent = indent.max(1);
    }
    let content = BlockText {
        inlines,
        centered: context.centered,
        indent,
        bullet: bullet.map(String::from),
    };
    Some(Block::Text { content })
}

fn normalized(line: Vec<Inline>) -> Vec<Inline> {
    let mut result: Vec<Inline> = Vec::new();
    let mut ends_with_space = true;
    for inline in line {
        let (raw, style) = match inline {
            Inline::Text { value, style } => (value, style),
            Inline::LineBreak => {
                trim_trailing_space(&mut result);
                ends_with_space = true;
                result.push(Inline::LineBreak);
                continue;
            }
            Inline::Blank { .. } => {
                ends_with_space = false;
                result.push(inline);
                continue;
            }
        };
        let mut text = String::new();
        for character in raw
            .chars()
            .filter(|character| !matches!(character, '\u{200B}' | '\u{FEFF}'))
        {
            let is_space = character.is_whitespace();
            if !is_space {
                text.push(character);
            } else if !ends_with_space {
                text.push(' ');
            }
            ends_with_space = is_space;
        }
        if text.is_empty() {
            continue;
        }
        match result.last_mut() {
            Some(Inline::Text {
                value,
                style: previous,
            }) if *previous == style || text == " " => value.push_str(&text),
            _ => result.push(Inline::Text { value: text, style }),
        }
    }
    while result.last() == Some(&Inline::LineBreak) {
        result.pop();
    }
    while result.first() == Some(&Inline::LineBreak) {
        result.remove(0);
    }
    trim_trailing_space(&mut result);
    result
}

fn trim_trailing_space(inlines: &mut Vec<Inline>) {
    if let Some(Inline::Text { value, .. }) = inlines.last_mut()
        && value.ends_with(' ')
    {
        value.pop();
        if value.is_empty() {
            inlines.pop();
        }
    }
}

#[cfg(test)]
mod tests {
    use ielts_core::model::{block_blanks, plain_text};

    use super::*;

    fn blocks(html: &str) -> Vec<Block> {
        HtmlConverter::default().blocks_from(html)
    }

    fn text(value: &str) -> Inline {
        Context::default().text(value)
    }

    fn bold(value: &str) -> Inline {
        let style = InlineStyle {
            bold: true,
            ..Default::default()
        };
        Inline::Text {
            value: value.into(),
            style,
        }
    }

    fn blank(number: Num) -> Inline {
        Inline::Blank { number }
    }

    fn line(inlines: Vec<Inline>) -> BlockText {
        BlockText {
            inlines,
            centered: false,
            indent: 0,
            bullet: None,
        }
    }

    fn texts<const COUNT: usize>(lines: [BlockText; COUNT]) -> Vec<Block> {
        lines.map(|content| Block::Text { content }).into()
    }

    #[test]
    fn single_column_table_becomes_paragraphs() {
        let result = blocks(
            "<table border=\"0\"><tr><td><strong>Fees</strong></td></tr>
            <tr><td>•\u{2002}Cost: £<input placeholder=\"4\"> each<br>per week</td></tr>
            <tr><td style=\"padding-left: 30px\">◦ extra</td></tr></table>",
        );
        let expected = [
            line(vec![bold("Fees")]),
            BlockText {
                bullet: Some("•".into()),
                ..line(vec![
                    text("Cost: £"),
                    blank(4),
                    text(" each"),
                    Inline::LineBreak,
                    text("per week"),
                ])
            },
            BlockText {
                indent: 1,
                bullet: Some("◦".into()),
                ..line(vec![text("extra")])
            },
        ];
        assert_eq!(result, texts(expected));
        assert_eq!(block_blanks(&result), [4]);
    }

    #[test]
    fn real_table_keeps_spans_and_headers() {
        let result = blocks(
            r#"<table border="1"><thead><tr><th colspan="2">Tour</th></tr></thead>
            <tbody><tr><td rowspan="2">East</td><td><input placeholder="1"></td></tr><tr><td>West</td></tr></tbody></table>"#,
        );
        let [Block::Table { content: table }] = result.as_slice() else {
            panic!("expected a table");
        };
        assert!(table.bordered);
        let lengths: Vec<_> = table.rows.iter().map(Vec::len).collect();
        assert_eq!(lengths, [1, 2, 1]);
        assert!(table.rows[0][0].is_header && table.rows[0][0].column_span == 2);
        assert_eq!(table.rows[1][0].row_span, 2);
        assert_eq!(table.rows[0][0].blocks, texts([line(vec![bold("Tour")])]));
    }

    #[test]
    fn bordered_nested_table_becomes_box_with_its_own_alignment() {
        let result = blocks(
            r#"<table><tr><td style="text-align: center"><div style="border: 1px solid #000"><table style="text-align: left"><tr><td>Impact on <input placeholder="26"></td></tr></table></div></td></tr>
            <tr><td style="text-align: center">↓</td></tr></table>"#,
        );
        let mut expected = vec![Block::Box {
            content: texts([line(vec![text("Impact on "), blank(26)])]),
        }];
        expected.extend(texts([BlockText {
            centered: true,
            ..line(vec![text("↓")])
        }]));
        assert_eq!(result, expected);
    }

    #[test]
    fn flex_row_stays_on_one_line() {
        let html = r#"<div style="display: flex"><div style="font-weight: bold">20</div> <div>It is good. <input placeholder="20"></div></div>"#;
        assert_eq!(
            blocks(html),
            texts([line(vec![bold("20 "), text("It is good. "), blank(20)])])
        );
    }

    #[test]
    fn document_shell_entities_and_loose_markup() {
        let html = "<!DOCTYPE html><html><head><title>模式二</title><style>td{}</style></head><body><!-- x --><p>a &lt; b &amp; c&nbsp;&#8217;s 3 < 5</p></body></html>";
        assert_eq!(
            blocks(html),
            texts([line(vec![text("a < b & c ’s 3 < 5")])])
        );
        assert_eq!(
            blocks("<table><tr><td>one<tr><td>two</table>"),
            texts([line(vec![text("one")]), line(vec![text("two")])])
        );
    }

    #[test]
    fn unknown_markup_is_reported_but_text_is_kept() {
        let mut converter = HtmlConverter::default();
        let inlines = converter.inlines_from("x <blink>y</blink> &bogus;");
        assert_eq!(plain_text(&inlines), "x y &bogus;");
        assert_eq!(Vec::from_iter(converter.unknown_tags), ["blink"]);
        assert_eq!(Vec::from_iter(converter.unknown_entities), ["bogus"]);
    }

    #[test]
    fn broken_markup_ends_with_the_text() {
        for (html, expected) in [
            ("a <!-- b", "a"),
            ("a <b title='>' x", "a"),
            ("a </b> <i>b", "a b"),
            ("a <", "a <"),
            (
                "&#xD800; &#99999999999; &#x41;",
                "&#xD800; &#99999999999; A",
            ),
        ] {
            let inlines = HtmlConverter::default().inlines_from(html);
            assert_eq!(plain_text(&inlines), expected, "{html}");
        }
    }
}
