use std::{collections::HashMap, sync::LazyLock};

use serde::Deserialize;

use super::LocalizedArgument;

/// A string catalog of Xcode (.xcstrings).
#[derive(Debug, Clone, Default, Deserialize)]
pub struct StringCatalog {
    strings: HashMap<String, Entry>,
}

#[derive(Debug, Clone, Deserialize)]
struct Entry {
    /// Language → text.
    #[serde(default)]
    localizations: HashMap<String, Localization>,
}

#[derive(Debug, Clone, Deserialize)]
#[serde(rename_all = "camelCase")]
struct Localization {
    string_unit: Option<StringUnit>,
    variations: Option<Variations>,
}

#[derive(Debug, Clone, Deserialize)]
struct StringUnit {
    value: String,
}

#[derive(Debug, Clone, Deserialize)]
struct Variations {
    plural: Option<Plural>,
}

/// English has a separate text for one; Chinese doesn't.
#[derive(Debug, Clone, Deserialize)]
struct Plural {
    one: Option<Form>,
    other: Option<Form>,
}

#[derive(Debug, Clone, Deserialize)]
#[serde(rename_all = "camelCase")]
struct Form {
    string_unit: StringUnit,
}

impl StringCatalog {
    pub fn parse(json: &str) -> serde_json::Result<Self> {
        serde_json::from_str(json)
    }

    #[cfg(test)]
    pub fn keys(&self) -> impl Iterator<Item = &str> {
        self.strings.keys().map(String::as_str)
    }

    /// The text for a key. The first whole number among the arguments decides between singular and plural.
    pub fn find<'a>(
        &'a self,
        key: &str,
        language: &str,
        arguments: &[LocalizedArgument],
    ) -> Option<&'a str> {
        let (key, entry) = self.strings.get_key_value(key)?;
        let localization = entry.localizations.get(language)?;
        if let Some(unit) = &localization.string_unit {
            return Some(&unit.value);
        }
        let plural = localization.variations.as_ref()?.plural.as_ref()?;
        let number = arguments.iter().find_map(|argument| match argument {
            LocalizedArgument::Integer { value } => Some(*value),
            _ => None,
        });
        let one = plural.one.as_ref().filter(|_| number == Some(1));
        let form = one.or(plural.other.as_ref());
        Some(form.map_or(key, |form| &form.string_unit.value))
    }
}

/// The texts of both apps.
pub(super) fn shared() -> &'static StringCatalog {
    static CATALOG: LazyLock<StringCatalog> = LazyLock::new(|| {
        embedded(include_str!(concat!(
            env!("CARGO_MANIFEST_DIR"),
            "/../../Shared/Strings/Localizable.xcstrings"
        )))
    });
    &CATALOG
}

/// The messages of the core library.
pub(super) fn errors() -> &'static StringCatalog {
    static CATALOG: LazyLock<StringCatalog> = LazyLock::new(|| {
        embedded(include_str!(concat!(
            env!("CARGO_MANIFEST_DIR"),
            "/../../Shared/Strings/PackError.xcstrings"
        )))
    });
    &CATALOG
}

/// The tests make sure that these can be read. An app in English is still better than one that ends.
fn embedded(json: &str) -> StringCatalog {
    StringCatalog::parse(json).unwrap_or_default()
}

/// Puts arguments into the placeholders of a text. A placeholder without an argument stays as it is.
pub(super) fn format(format: &str, arguments: &[LocalizedArgument]) -> String {
    let mut result = String::with_capacity(format.len());
    let mut rest = format;
    let mut next = 0;
    while let Some(start) = rest.find('%') {
        result.push_str(&rest[..start]);
        rest = &rest[start..];
        let argument = Placeholder::read(rest).and_then(|(placeholder, after)| {
            let argument = arguments.get(placeholder.position.unwrap_or(next))?;
            next += usize::from(placeholder.position.is_none());
            Some((placeholder.fill(argument), after))
        });
        match argument {
            Some((text, after)) => {
                result.push_str(&text);
                rest = after;
            }
            None => {
                result.push('%');
                rest = &rest[1..];
            }
        }
    }
    result + rest
}

/// Such as %@, %lld, %.1f or, when a translation needs another order, %2$@.
struct Placeholder {
    /// Counted from 0.
    position: Option<usize>,
    /// Digits after the point.
    precision: Option<usize>,
    kind: PlaceholderKind,
}

#[derive(Clone, Copy, PartialEq)]
enum PlaceholderKind {
    Text,
    Integer,
    Number,
}

impl Placeholder {
    /// Reads a placeholder at the beginning of a text, and returns what follows it.
    fn read(text: &str) -> Option<(Self, &str)> {
        let mut rest = text.strip_prefix('%')?;
        let mut position = None;
        if let Some((number, after)) = number(rest)
            && let Some(after) = after.strip_prefix('$')
        {
            position = Some(number.checked_sub(1)?);
            rest = after;
        }
        let mut precision = None;
        if let Some((digits, after)) = rest.strip_prefix('.').and_then(number) {
            precision = Some(digits);
            rest = after;
        }
        let kinds = [
            ("@", PlaceholderKind::Text),
            ("lld", PlaceholderKind::Integer),
            ("f", PlaceholderKind::Number),
            ("lf", PlaceholderKind::Number),
        ];
        kinds.into_iter().find_map(|(name, kind)| {
            let placeholder = Self {
                position,
                precision,
                kind,
            };
            Some((placeholder, rest.strip_prefix(name)?))
        })
    }

    /// Both languages write numbers in the same way: 1,234.5.
    fn fill(&self, argument: &LocalizedArgument) -> String {
        match argument {
            LocalizedArgument::Text { value } => value.clone(),
            LocalizedArgument::Integer { value } if self.kind == PlaceholderKind::Integer => {
                grouped(&value.to_string())
            }
            LocalizedArgument::Integer { value } => value.to_string(),
            LocalizedArgument::Number { value } => match self.precision {
                Some(digits) => grouped(&format!("{value:.digits$}")),
                None => value.to_string(),
            },
        }
    }
}

fn number(text: &str) -> Option<(usize, &str)> {
    let end = text
        .find(|character: char| !character.is_ascii_digit())
        .unwrap_or(text.len());
    Some((text[..end].parse().ok()?, &text[end..]))
}

/// Writes 1234 as 1,234, as both systems do.
fn grouped(number: &str) -> String {
    let end = number.find('.').unwrap_or(number.len());
    let mut result = String::with_capacity(number.len() + end / 3);
    for (index, character) in number.char_indices() {
        let left = end.saturating_sub(index);
        if index > 0 && index < end && left.is_multiple_of(3) && !result.ends_with('-') {
            result.push(',');
        }
        result.push(character);
    }
    result
}
