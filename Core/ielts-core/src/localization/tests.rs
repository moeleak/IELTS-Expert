use std::{cell::Cell, collections::BTreeSet, fs, path::Path};

use super::*;

thread_local! {
    static LANGUAGE_OF_TEST: Cell<Option<Language>> = const { Cell::new(None) };
}

pub(super) fn language_of_test() -> Option<Language> {
    LANGUAGE_OF_TEST.get()
}

/// Runs a part of a test in another language. Tests run at the same time, so they must not change the language of the process.
pub(crate) fn with_language<T>(language: Language, body: impl FnOnce() -> T) -> T {
    let before = LANGUAGE_OF_TEST.replace(Some(language));
    let result = body();
    LANGUAGE_OF_TEST.set(before);
    result
}

#[test]
fn texts_are_translated_with_their_arguments() {
    assert_eq!("1 question", text!("%lld questions", 1));
    assert_eq!("12 questions", text!("%lld questions", 12));
    assert_eq!("1,234 questions", text!("%lld questions", 1234_i64));
    assert_eq!("Wrong once", text!("Wrong %lld times", 1));
    with_language(Language::Chinese, || {
        assert_eq!("1 题", text!("%lld questions", 1));
        assert_eq!("1,234 题", text!("%lld questions", 1234));
        assert_eq!("高亮", text!("Highlight"));
        assert_eq!(
            "题库包已损坏：文件头中的位置无效",
            error_text!(
                "The question pack is damaged: %@",
                error_text!("an offset in the header is invalid")
            )
        );
        assert_eq!("Unknown 5", localize("Unknown %lld", &[5.into()]));
    });
}

#[test]
fn placeholders_are_filled_as_in_the_catalogs() {
    let format = |format: &str, arguments: &[LocalizedArgument]| catalog::format(format, arguments);
    assert_eq!(
        "2 of 10: a",
        format("%lld of %lld: %@", &[2.into(), 10.into(), "a".into()])
    );
    // A number in the place of a text isn't grouped.
    assert_eq!("HTTP 1234", format("HTTP %@", &[1234.into()]));
    assert_eq!("0.75 1", format("%@ %@", &[0.75.into(), 1.0.into()]));
    assert_eq!(
        "b, then a",
        format("%2$@, then %1$@", &["a".into(), "b".into()])
    );
    assert_eq!(
        "6.5 and 1,234.50",
        format("%.1f and %.2lf", &[6.5.into(), 1234.5.into()])
    );
    assert_eq!(
        "-123 -1,234,567",
        format("%lld %lld", &[(-123).into(), (-1_234_567).into()])
    );
    // What isn't a placeholder, or has no argument, stays.
    assert_eq!(
        "100% of a, %@ %0$@ %",
        format("100% of %@, %@ %0$@ %", &["a".into()])
    );
    // An argument may look like a placeholder.
    assert_eq!("%@ b", format("%@ %@", &["%@".into(), "b".into()]));
    assert_eq!("ü 茶", format("ü %@", &["茶".into()]));
}

#[test]
fn lists_follow_the_language() {
    let list = |items: &[&str]| join_list(items.iter().map(ToString::to_string).collect());
    assert_eq!("A, B, C", list(&["A", "B", "C"]));
    assert_eq!("A", list(&["A"]));
    with_language(Language::Chinese, || {
        assert_eq!("A、B、C", list(&["A", "B", "C"]))
    });
}

#[test]
fn the_system_language_decides() {
    let closest =
        |names: &[&str]| closest_language(names.iter().map(ToString::to_string).collect());
    assert_eq!(Language::Chinese, closest(&["zh-CN", "en-US"]));
    assert_eq!(Language::English, closest(&["de-DE", "en-GB", "zh-TW"]));
    assert_eq!(Language::English, closest(&[]));
    assert_eq!(Language::English, closest(&["en-GB"]));
    assert_eq!(Language::Chinese, closest(&["zh-Hans-CN", "en-CN"]));
    assert_eq!(Language::Chinese, closest(&["fr-FR", "zh-Hans-FR"]));
    assert_eq!(Language::English, closest(&["fr-FR"]));
    assert_eq!(Language::English, closest(&["", "é", "ZÜ", "EN"]));
}

#[test]
fn catalogs_can_be_read() {
    for catalog in [catalog::shared(), catalog::errors()] {
        assert!(catalog.keys().count() > 20);
        for key in catalog.keys() {
            let text = catalog.find(key, Language::Chinese.code(), &[]);
            assert!(text.is_some_and(|text| !text.is_empty()), "{key}");
        }
    }
    assert!(!register_catalog("{}".into()));
    assert!(!register_catalog("not a catalog".into()));
}

/// Every text in the code needs a Chinese translation with the same placeholders.
#[test]
fn every_text_in_the_code_is_translated() {
    let mut problems = BTreeSet::new();
    let mut count = 0;
    visit(
        &Path::new(env!("CARGO_MANIFEST_DIR")).join("src"),
        &mut |path, code| {
            // Code after the tests of a file isn't part of the app.
            let code = code
                .split("#[cfg(test)]\nmod tests {")
                .next()
                .unwrap_or_default();
            for (kind, key) in texts_in(code) {
                count += 1;
                let catalog = if kind == "text!(" {
                    catalog::shared()
                } else {
                    catalog::errors()
                };
                match catalog.find(&key, Language::Chinese.code(), &[]) {
                    None => problems.insert(format!("{path}: no translation of “{key}”")),
                    Some(text) if placeholders(text) != placeholders(&key) => problems.insert(
                        format!("{path}: other placeholders in the translation of “{key}”"),
                    ),
                    Some(_) => false,
                };
            }
        },
    );
    assert!(count > 50, "the texts were not found");
    assert!(problems.is_empty(), "{problems:#?}");
}

fn visit(folder: &Path, use_file: &mut impl FnMut(&str, &str)) {
    for entry in fs::read_dir(folder).unwrap() {
        let path = entry.unwrap().path();
        let name = path.file_name().unwrap().to_string_lossy().into_owned();
        if name.contains("test") {
            continue;
        }
        if path.is_dir() {
            visit(&path, use_file);
        } else if name.ends_with(".rs") {
            use_file(&name, &fs::read_to_string(&path).unwrap());
        }
    }
}

/// The string literals that follow the start of a translated text, with what starts it.
fn texts_in(code: &str) -> Vec<(&'static str, String)> {
    let mut texts = Vec::new();
    for start in [
        "error_text!(",
        "text!(",
        "Corrupted(",
        "corrupted(",
        "Network(",
    ] {
        for (index, _) in code.match_indices(start) {
            let line = code[..index].rsplit('\n').next().unwrap_or_default();
            let is_comment = line.trim_start().starts_with("//");
            let is_longer_name =
                line.ends_with(|character: char| character.is_alphanumeric() || character == '_');
            let Some(literal) = code[index + start.len()..].trim_start().strip_prefix('"') else {
                continue;
            };
            if is_comment || is_longer_name {
                continue;
            }
            let mut key = String::new();
            let mut characters = literal.chars();
            while let Some(character) = characters.next().filter(|&character| character != '"') {
                key.push(match character {
                    '\\' => match characters.next() {
                        Some('n') => '\n',
                        Some(other) => other,
                        None => break,
                    },
                    other => other,
                });
            }
            texts.push((start, key));
        }
    }
    texts
}

fn placeholders(text: &str) -> Vec<&'static str> {
    let mut found: Vec<_> = ["%lld", "%@"]
        .into_iter()
        .flat_map(|name| text.match_indices(name))
        .collect();
    found.sort_unstable();
    found
        .into_iter()
        .map(|(_, name)| if name == "%@" { "%@" } else { "%lld" })
        .collect()
}

/// Messages of errors are looked up by their English text, so every one of them needs an entry.
#[test]
fn pack_errors_have_a_chinese_text() {
    use crate::PackError::*;
    let errors = [
        NotAPack,
        UnsupportedVersion { major: 9, minor: 1 },
        Corrupted("the data is truncated".into()),
        ChecksumMismatch("a".into()),
        EntryNotFound("a".into()),
        InvalidPath("a".into()),
        DuplicatePath("a".into()),
        Io("a".into()),
        RangeNotSupported,
        RemoteChanged,
        Http(500),
        Network("the connection was interrupted".into()),
        AppUpdateRequired("9.0".into()),
        InvalidInstaller,
        InstallerUnavailable,
        Audio("a".into()),
        AttemptNotFound,
    ];
    let is_chinese =
        |text: &str| text.contains(|character| ('\u{4e00}'..'\u{9fff}').contains(&character));
    for error in &errors {
        let english = error.to_string();
        assert!(!is_chinese(&english) && !english.contains('%'), "{english}");
        let chinese = with_language(Language::Chinese, || error.to_string());
        assert!(is_chinese(&chinese) && !chinese.contains('%'), "{chinese}");
    }
    assert_eq!(
        "The question pack server returned an error (HTTP 500).",
        Http(500).to_string()
    );
    assert_eq!(
        "This question pack uses the newer format version 9.1. Update the app first.",
        UnsupportedVersion { major: 9, minor: 1 }.to_string()
    );
    // A reason of the system has no translation.
    let unknown = with_language(Language::Chinese, || Network("no route".into()).to_string());
    assert!(unknown.ends_with("no route"), "{unknown}");
}
