//! Reads the simple HTML found in the data: no scripts, and closing tags may be missing.

use std::collections::{BTreeSet, HashMap};
use std::sync::LazyLock;

use regex::{Captures, Regex};

use super::text::trimmed;

#[derive(Debug)]
pub enum HtmlNode {
    Text(String),
    Element(HtmlElement),
}

#[derive(Debug)]
pub struct HtmlElement {
    pub tag: String,
    pub attributes: HashMap<String, String>,
    pub children: Vec<HtmlNode>,
}

impl HtmlElement {
    /// The value of a CSS property in the attribute `style`, in lower case.
    pub fn style(&self, property: &str) -> Option<String> {
        let declarations = self.attributes.get("style")?.split(';');
        let mut declarations = declarations.filter_map(|declaration| declaration.split_once(':'));
        // The last one wins.
        let is_wanted = |(name, value): &(&str, &str)| {
            !value.is_empty() && trimmed(name).to_lowercase() == property
        };
        let (_, value) = declarations.rfind(is_wanted)?;
        Some(trimmed(value).to_lowercase())
    }
}

pub struct ParsedHtml {
    pub nodes: Vec<HtmlNode>,
    pub unknown_entities: BTreeSet<String>,
}

pub fn parse(html: &str) -> ParsedHtml {
    let mut parser = HtmlParser {
        rest: html,
        nodes: Vec::new(),
        open: Vec::new(),
        unknown_entities: BTreeSet::new(),
    };
    parser.run();
    ParsedHtml {
        nodes: parser.nodes,
        unknown_entities: parser.unknown_entities,
    }
}

/// Elements that never have content.
const VOID: [&str; 7] = ["br", "input", "meta", "img", "hr", "col", "link"];

/// The open elements that a new one ends.
fn implicitly_closed(tag: &str) -> &'static [&'static str] {
    match tag {
        "td" | "th" => &["td", "th"],
        "tr" => &["td", "th", "tr"],
        "li" => &["li"],
        _ => &[],
    }
}

static ATTRIBUTE: LazyLock<Regex> = LazyLock::new(|| {
    Regex::new(r#"([A-Za-z_:][-\w:.]*)\s*(?:=\s*(?:"([^"]*)"|'([^']*)'|([^\s"'>]+)))?"#)
        .expect("a valid expression")
});
static ENTITY: LazyLock<Regex> = LazyLock::new(|| {
    Regex::new("&(#[0-9]+|#[xX][0-9A-Fa-f]+|[A-Za-z][A-Za-z0-9]*);").expect("a valid expression")
});

struct HtmlParser<'a> {
    rest: &'a str,
    nodes: Vec<HtmlNode>,
    /// The elements around the current position, from the outside in.
    open: Vec<HtmlElement>,
    unknown_entities: BTreeSet<String>,
}

impl<'a> HtmlParser<'a> {
    fn run(&mut self) {
        while let Some(start) = tag_start(self.rest) {
            let (text, rest) = self.rest.split_at(start);
            self.append_text(text);
            self.rest = rest;
            self.consume_tag();
        }
        self.append_text(self.rest);
        self.close_down_to(0);
    }

    fn consume_tag(&mut self) {
        if self.rest.starts_with("<!--") {
            self.rest = self.rest.split_once("-->").map_or("", |(_, rest)| rest);
            return;
        }
        let tag = self.take_tag();
        if tag.starts_with('!') {
            return;
        }
        if let Some(name) = tag.strip_prefix('/') {
            let name = trimmed(name).to_lowercase();
            if let Some(depth) = self.open.iter().rposition(|element| element.tag == name) {
                self.close_down_to(depth);
            }
            return;
        }
        let end = tag.find(|character: char| !character.is_alphanumeric());
        let (name, attributes) = tag.split_at(end.unwrap_or(tag.len()));
        let name = name.to_lowercase();
        let closed = implicitly_closed(&name);
        while self
            .open
            .last()
            .is_some_and(|element| closed.contains(&element.tag.as_str()))
        {
            self.close_down_to(self.open.len() - 1);
        }
        let attributes = ATTRIBUTE.captures_iter(attributes).map(|attribute| {
            let value = (2..=4).find_map(|group| attribute.get(group));
            let value = value.map_or("", |value| value.as_str());
            (attribute[1].to_lowercase(), self.decode(value))
        });
        let element = HtmlElement {
            attributes: attributes.collect(),
            tag: name,
            children: Vec::new(),
        };
        if VOID.contains(&element.tag.as_str()) {
            self.append(HtmlNode::Element(element));
        } else {
            self.open.push(element);
        }
    }

    /// Returns the text between "<" and ">". A quoted value may contain ">".
    fn take_tag(&mut self) -> &'a str {
        let content = &self.rest[1..];
        let mut quote = None;
        let end = content.find(|character: char| {
            match quote {
                Some(open) if character == open => quote = None,
                None if matches!(character, '"' | '\'') => quote = Some(character),
                None => return character == '>',
                Some(_) => {}
            }
            false
        });
        let (tag, rest) = end.map_or((content, ""), |end| (&content[..end], &content[end + 1..]));
        self.rest = rest;
        tag
    }

    fn close_down_to(&mut self, depth: usize) {
        while self.open.len() > depth
            && let Some(element) = self.open.pop()
        {
            self.append(HtmlNode::Element(element));
        }
    }

    fn append(&mut self, node: HtmlNode) {
        let parent = self.open.last_mut();
        parent
            .map_or(&mut self.nodes, |parent| &mut parent.children)
            .push(node);
    }

    fn append_text(&mut self, text: &str) {
        if !text.is_empty() {
            let text = self.decode(text);
            self.append(HtmlNode::Text(text));
        }
    }

    fn decode(&mut self, text: &str) -> String {
        let decoded = ENTITY.replace_all(text, |found: &Captures| {
            let name = &found[1];
            character(name)
                .map(String::from)
                .or_else(|| entity(name).map(String::from))
                .unwrap_or_else(|| {
                    self.unknown_entities.insert(name.into());
                    found[0].into()
                })
        });
        decoded.into_owned()
    }
}

/// A "<" in the text is not a tag.
fn tag_start(html: &str) -> Option<usize> {
    let mut candidates = html.match_indices('<').map(|(start, _)| start);
    candidates.find(|start| {
        let next = html[start + 1..].chars().next();
        next.is_some_and(|next| matches!(next, '/' | '!') || next.is_ascii_alphabetic())
    })
}

/// A character given by its number, such as "#8217" or "#x2019".
fn character(name: &str) -> Option<char> {
    let number = name.strip_prefix('#')?;
    let code = match number.strip_prefix(['x', 'X']) {
        Some(digits) => u32::from_str_radix(digits, 16),
        None => number.parse(),
    };
    char::from_u32(code.ok()?)
}

fn entity(name: &str) -> Option<&'static str> {
    Some(match name {
        "nbsp" => "\u{A0}",
        "amp" => "&",
        "lt" => "<",
        "gt" => ">",
        "quot" => "\"",
        "apos" => "'",
        "lsquo" => "‘",
        "rsquo" => "’",
        "ldquo" => "“",
        "rdquo" => "”",
        "ndash" => "–",
        "mdash" => "—",
        "hellip" => "…",
        "bull" => "•",
        "middot" => "·",
        "pound" => "£",
        "euro" => "€",
        "deg" => "°",
        "times" => "×",
        "frac12" => "½",
        "frac14" => "¼",
        "eacute" => "é",
        "egrave" => "è",
        "aacute" => "á",
        "iacute" => "í",
        "oacute" => "ó",
        "uuml" => "ü",
        "ouml" => "ö",
        "auml" => "ä",
        "ntilde" => "ñ",
        "ccedil" => "ç",
        "emsp" => "\u{2003}",
        "ensp" => "\u{2002}",
        "thinsp" => "\u{2009}",
        "darr" => "↓",
        "rarr" => "→",
        "uarr" => "↑",
        "larr" => "←",
        "sup2" => "²",
        "sup3" => "³",
        "acirc" => "â",
        "ecirc" => "ê",
        "ocirc" => "ô",
        "agrave" => "à",
        "atilde" => "ã",
        "zwnj" | "shy" => "",
        _ => return None,
    })
}
