//! Interface texts. The code contains the English text, and the string catalogs contain the translations.

mod catalog;
mod labels;

use std::sync::{Mutex, RwLock};

use crate::ffi::lock;

pub use catalog::StringCatalog;
pub use labels::{FileSizeStyle, answer_state, band_text, file_size, file_size_in};

/// A language of the interface. The style of the computer-delivered exam is English in both.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, uniffi::Enum)]
pub enum Language {
    English,
    Chinese,
}

impl Language {
    /// The name in the string catalogs and in the settings of both apps.
    pub const fn code(self) -> &'static str {
        match self {
            Self::English => "en",
            Self::Chinese => "zh-Hans",
        }
    }
}

/// What takes the place of a placeholder.
#[derive(Debug, Clone, PartialEq, uniffi::Enum)]
pub enum LocalizedArgument {
    Text {
        value: String,
    },
    /// The first of these decides between singular and plural.
    Integer {
        value: i64,
    },
    Number {
        value: f64,
    },
}

impl From<&str> for LocalizedArgument {
    fn from(value: &str) -> Self {
        Self::Text {
            value: value.into(),
        }
    }
}

impl From<&String> for LocalizedArgument {
    fn from(value: &String) -> Self {
        value.as_str().into()
    }
}

impl From<String> for LocalizedArgument {
    fn from(value: String) -> Self {
        Self::Text { value }
    }
}

impl From<f64> for LocalizedArgument {
    fn from(value: f64) -> Self {
        Self::Number { value }
    }
}

macro_rules! integer_arguments {
    ($($type:ty),*) => {
        $(impl From<$type> for LocalizedArgument {
            fn from(value: $type) -> Self {
                Self::Integer { value: value as i64 }
            }
        })*
    };
}
integer_arguments!(i32, i64, isize, u16, u32, usize);

/// A text in the interface language: `text!("Question %lld", number)`.
macro_rules! text {
    ($key:expr $(, $argument:expr)* $(,)?) => {
        $crate::localization::localize($key, &[$($crate::localization::LocalizedArgument::from($argument)),*])
    };
}

/// A message for an error of the core library in the interface language, from its own catalog.
macro_rules! error_text {
    ($key:expr $(, $argument:expr)* $(,)?) => {
        $crate::localization::localize_error($key, &[$($crate::localization::LocalizedArgument::from($argument)),*])
    };
}

pub(crate) use {error_text, text};

static LANGUAGE: Mutex<Language> = Mutex::new(Language::English);
/// The catalogs of the app itself, which come before those of the core.
static REGISTERED: RwLock<Vec<StringCatalog>> = RwLock::new(Vec::new());

/// The language of the interface.
#[uniffi::export]
pub fn language() -> Language {
    #[cfg(test)]
    if let Some(language) = tests::language_of_test() {
        return language;
    }
    *lock(&LANGUAGE)
}

/// Sets the language for the whole process. The app calls this before it shows anything.
#[uniffi::export]
pub fn set_language(language: Language) {
    *lock(&LANGUAGE) = language;
}

/// Chooses the interface language for the languages that the user prefers, such as zh-CN, in this order.
#[uniffi::export]
pub fn closest_language(preferred: Vec<String>) -> Language {
    let starts_with = |name: &str, language: &str| {
        name.get(..language.len())
            .is_some_and(|start| start.eq_ignore_ascii_case(language))
    };
    preferred
        .iter()
        .find_map(|name| {
            if starts_with(name, "zh") {
                Some(Language::Chinese)
            } else if starts_with(name, "en") {
                Some(Language::English)
            } else {
                None
            }
        })
        .unwrap_or(Language::English)
}

/// Adds a string catalog (.xcstrings) with texts that only one app has. Its translations come before those that both apps share.
///
/// Returns false when the text isn't a string catalog.
#[uniffi::export]
pub fn register_catalog(json: String) -> bool {
    let Ok(catalog) = StringCatalog::parse(&json) else {
        return false;
    };
    REGISTERED
        .write()
        .unwrap_or_else(|error| error.into_inner())
        .push(catalog);
    true
}

/// A text of the interface. Placeholders are written as in the catalogs: "Question %lld".
#[uniffi::export]
pub fn translate(key: String, arguments: Vec<LocalizedArgument>) -> String {
    localize(&key, &arguments)
}

/// A message for an error of the core library.
#[uniffi::export]
pub fn translate_error(key: String, arguments: Vec<LocalizedArgument>) -> String {
    localize_error(&key, &arguments)
}

/// "A, B, C" in the interface language.
#[uniffi::export]
pub fn join_list(items: Vec<String>) -> String {
    items.join(match language() {
        Language::English => ", ",
        Language::Chinese => "、",
    })
}

pub(crate) fn localize(key: &str, arguments: &[LocalizedArgument]) -> String {
    find(catalog::shared(), key, arguments)
}

pub(crate) fn localize_error(key: &str, arguments: &[LocalizedArgument]) -> String {
    find(catalog::errors(), key, arguments)
}

fn find(catalog: &StringCatalog, key: &str, arguments: &[LocalizedArgument]) -> String {
    let language = language().code();
    let registered = REGISTERED.read().unwrap_or_else(|error| error.into_inner());
    let format = registered
        .iter()
        .chain([catalog])
        .find_map(|catalog| catalog.find(key, language, arguments))
        .unwrap_or(key);
    catalog::format(format, arguments)
}

#[cfg(test)]
pub(crate) mod tests;
