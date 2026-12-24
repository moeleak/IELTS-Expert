//! Cleans recall documents exported from Feishu and pairs English sentences with translations.

use ielts_core::model::{RecallEntry, RecallSection};

use super::text::collapse;

const NOISE: [&str; 3] = [
    "登录/注册",
    "这套题为什么是这样的？什么是机经？",
    "什么是听力 P4 全词表？",
];

const NEWLINES: [char; 7] = [
    '\n', '\r', '\u{B}', '\u{C}', '\u{85}', '\u{2028}', '\u{2029}',
];

const TITLES: [&str; 6] = ["答案句+答案词", "翻译", "题目", "答案", "答案句", "答案词"];

pub fn parse(text: &str) -> Vec<RecallSection> {
    let lines = text
        .split(NEWLINES)
        .map(|line| collapse(&line.replace('\u{FEFF}', "")));
    let mut lines = lines
        .filter(|line| !line.is_empty() && !NOISE.contains(&line.as_str()))
        .peekable();
    lines.next_if(|line| line.starts_with("机经") || line.starts_with("梗概"));

    let mut sections = vec![(None, Vec::new())];
    for line in lines {
        let key = line.replace(' ', "");
        if let Some(title) = TITLES.into_iter().find(|title| *title == key) {
            let title = if title == "答案句+答案词" {
                "答案句"
            } else {
                title
            };
            sections.push((Some(title), Vec::new()));
        } else if let Some((_, lines)) = sections.last_mut() {
            lines.push(line);
        }
    }

    let mut result: Vec<RecallSection> = Vec::new();
    for (title, lines) in sections.into_iter().filter(|(_, lines)| !lines.is_empty()) {
        match result.last_mut() {
            Some(previous)
                if title == Some("翻译") && is_missing_translation(previous, lines.len()) =>
            {
                for (entry, line) in previous.entries.iter_mut().zip(lines) {
                    entry.chinese = Some(line);
                }
            }
            _ => result.push(RecallSection {
                title: title.map(String::from),
                entries: paired(lines),
            }),
        }
    }
    result
}

fn is_missing_translation(section: &RecallSection, count: usize) -> bool {
    section.entries.len() == count && section.entries.iter().all(|entry| entry.chinese.is_none())
}

/// Summaries alternate between an English and a Chinese paragraph.
fn paired(lines: Vec<String>) -> Vec<RecallEntry> {
    let mut entries: Vec<RecallEntry> = Vec::new();
    for line in lines {
        if !is_chinese(&line) {
            entries.push(RecallEntry {
                english: Some(line),
                chinese: None,
            });
        } else if let Some(entry) = entries.last_mut().filter(|entry| entry.chinese.is_none()) {
            entry.chinese = Some(line);
        } else {
            entries.push(RecallEntry {
                english: None,
                chinese: Some(line),
            });
        }
    }
    entries
}

fn is_chinese(text: &str) -> bool {
    let is_han = |character: &char| ('\u{4E00}'..='\u{9FFF}').contains(character);
    text.chars().filter(is_han).count() * 4 >= text.chars().count()
}

#[cfg(test)]
mod tests {
    use super::*;

    fn entry(english: &str, chinese: &str) -> RecallEntry {
        RecallEntry {
            english: Some(english.into()),
            chinese: Some(chinese.into()),
        }
    }

    #[test]
    fn pairs_sentences_with_translation() {
        let sections = parse(
            "登录/注册\n机经：Tortoises 乌龟\u{200B}\n这套题为什么是这样的？什么是机经？\n答案句 + 答案词\u{200B}\nOne.\r\nTwo.\n翻译\n一。\n二。",
        );
        let section = RecallSection {
            title: Some("答案句".into()),
            entries: vec![entry("One.", "一。"), entry("Two.", "二。")],
        };
        assert_eq!(sections, [section]);
    }

    #[test]
    fn keeps_uneven_translation_separate() {
        let sections = parse("答案句+答案词\nOne.\nTwo.\n翻译\n一。");
        let titles: Vec<_> = sections
            .iter()
            .map(|section| section.title.as_deref())
            .collect();
        assert_eq!(titles, [Some("答案句"), Some("翻译")]);
    }

    #[test]
    fn alternating_summary_is_paired() {
        let sections =
            parse("梗概：Film 电影\nFilm matters.\n电影很重要。\nIt is popular.\n它很受欢迎。");
        let section = RecallSection {
            title: None,
            entries: vec![
                entry("Film matters.", "电影很重要。"),
                entry("It is popular.", "它很受欢迎。"),
            ],
        };
        assert_eq!(sections, [section]);
    }
}
