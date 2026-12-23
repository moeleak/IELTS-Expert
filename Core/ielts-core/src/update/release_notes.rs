//! Release notes are written in Markdown, of which only the text is shown.

/// The text without the signs for bold text, code and links. List items get a bullet.
#[uniffi::export]
pub fn plain_release_notes(markdown: &str) -> String {
    let text = replace_all(markdown, link);
    let text = replace_all(&text, marked_text);
    let lines = text.split('\n').map(|line| {
        let line = without_heading(line);
        match list_item(line) {
            Some((indent, content)) => format!("{indent}• {content}"),
            None => line.into(),
        }
    });
    lines.collect::<Vec<_>>().join("\n")
}

/// Goes through the text and replaces what `find` recognizes at a place. It returns the length of what it found and the text to keep.
fn replace_all(text: &str, find: fn(&str) -> Option<(usize, &str)>) -> String {
    let mut result = String::with_capacity(text.len());
    let mut rest = text;
    while let Some(character) = rest.chars().next() {
        let length = match find(rest) {
            Some((length, content)) => {
                result.push_str(content);
                length
            }
            None => {
                result.push(character);
                character.len_utf8()
            }
        };
        rest = &rest[length..];
    }
    result
}

/// `[text](address)`, or an image with an exclamation mark before it.
fn link(text: &str) -> Option<(usize, &str)> {
    let start = text.strip_prefix('!').unwrap_or(text).strip_prefix('[')?;
    let end = start.find([']', '\n'])?;
    let address = start[end..].strip_prefix("](")?;
    let address_end =
        address.find(|character: char| character == ')' || character.is_whitespace())?;
    let rest = address[address_end..].strip_prefix(')')?;
    Some((text.len() - rest.len(), &start[..end]))
}

/// Text between two equal marks, without spaces next to them.
fn marked_text(text: &str) -> Option<(usize, &str)> {
    let mark = ["**", "__", "`"]
        .into_iter()
        .find(|mark| text.starts_with(mark))?;
    let content = &text[mark.len()..];
    if content.starts_with(char::is_whitespace) {
        return None;
    }
    let line = content.split('\n').next().unwrap_or_default();
    let ends = line.match_indices(mark.chars().next()?).map(|(end, _)| end);
    let end = ends
        .filter(|end| line[*end..].starts_with(mark))
        .find(|end| {
            let before = line[..*end].chars().next_back();
            before.is_some_and(|character| !character.is_whitespace())
        })?;
    Some((2 * mark.len() + end, &content[..end]))
}

fn without_heading(line: &str) -> &str {
    let text = line.trim_start_matches('#');
    let is_heading = (1..=6).contains(&(line.len() - text.len())) && text.starts_with(' ');
    if is_heading {
        text.trim_start_matches(' ')
    } else {
        line
    }
}

/// The spaces before the sign of a list, and the text after it.
fn list_item(line: &str) -> Option<(&str, &str)> {
    let item = line.trim_start_matches(' ');
    let content = item.strip_prefix(['-', '*', '+'])?;
    let indent = &line[..line.len() - item.len()];
    let is_item = content.starts_with(' ');
    is_item.then(|| (indent, content.trim_start_matches(' ')))
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn notes_are_shown_without_markdown() {
        for (markdown, expected) in [
            (
                "- **New:** dictation\n- See [the guide](https://example.org/a_b) and `make sample`",
                "• New: dictation\n• See the guide and make sample",
            ),
            (
                "### Fixed\n  * a\n\n1. 2 ** 3 is 8, snake_case__name",
                "Fixed\n  • a\n\n1. 2 ** 3 is 8, snake_case__name",
            ),
            (
                "- 听力、阅读做题与复盘，支持**定位原文**",
                "• 听力、阅读做题与复盘，支持定位原文",
            ),
            ("", ""),
            ("![Icon](a.png) [a [b](c) [d](e f)", "Icon a [b [d](e f)"),
            ("[a\nb](c) [](c)!", "[a\nb](c) !"),
            ("***a*** ** b** **c ** d**", "*a* ** b** c ** d"),
            ("`a **b** c` __d__ ``", "a **b** c d ``"),
            ("**a\nb** ****", "**a\nb** ****"),
            (
                "#a\n####### b\n# # c\n# - d\n#",
                "#a\n####### b\n# c\n• d\n#",
            ),
            ("-a\n+  b\n\t- c\r\n- d\r", "-a\n• b\n\t- c\r\n• d\r"),
        ] {
            assert_eq!(plain_release_notes(markdown), expected, "{markdown}");
        }
    }
}
