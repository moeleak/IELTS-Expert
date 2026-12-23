use std::cmp::Ordering;
use std::fmt;
use std::hash::{Hash, Hasher};
use std::str::FromStr;

/// A dotted version such as 1.2.0, v1.10 or 2026.12.22, compared numerically.
#[derive(Debug, Clone)]
pub struct SemanticVersion {
    /// Without zeros at the end, because they don't matter: 1.2 equals 1.2.0.
    parts: Vec<i64>,
    text: String,
}

/// The text isn't a version.
#[derive(Debug, Clone, Copy, PartialEq, Eq, thiserror::Error)]
#[error("a version consists of numbers separated by dots")]
pub struct NotAVersion;

/// False when one of them isn't a version.
pub fn is_newer(candidate: &str, than: &str) -> bool {
    let versions = (candidate.parse::<SemanticVersion>(), than.parse());
    matches!(versions, (Ok(candidate), Ok(than)) if candidate > than)
}

impl FromStr for SemanticVersion {
    type Err = NotAVersion;

    fn from_str(text: &str) -> Result<Self, NotAVersion> {
        let text = text.trim();
        let text = text.strip_prefix(['v', 'V']).unwrap_or(text);
        let numbers = text.split('.').map(|piece| {
            let is_number = piece.bytes().all(|byte| byte.is_ascii_digit());
            let number = piece.parse().ok();
            number.filter(|_| is_number).ok_or(NotAVersion)
        });
        let mut parts = numbers.collect::<Result<Vec<i64>, _>>()?;
        while parts.last() == Some(&0) {
            parts.pop();
        }
        Ok(Self {
            parts,
            text: text.into(),
        })
    }
}

impl fmt::Display for SemanticVersion {
    fn fmt(&self, formatter: &mut fmt::Formatter) -> fmt::Result {
        formatter.write_str(&self.text)
    }
}

impl PartialEq for SemanticVersion {
    fn eq(&self, other: &Self) -> bool {
        self.parts == other.parts
    }
}

impl Eq for SemanticVersion {}

impl Hash for SemanticVersion {
    fn hash<H: Hasher>(&self, state: &mut H) {
        self.parts.hash(state);
    }
}

impl PartialOrd for SemanticVersion {
    fn partial_cmp(&self, other: &Self) -> Option<Ordering> {
        Some(self.cmp(other))
    }
}

impl Ord for SemanticVersion {
    fn cmp(&self, other: &Self) -> Ordering {
        self.parts.cmp(&other.parts)
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn version(text: &str) -> SemanticVersion {
        text.parse().unwrap()
    }

    #[test]
    fn versions_are_compared_by_their_numbers() {
        let ascending = [
            "0.9",
            "1",
            "1.0.1",
            "1.2",
            "1.9",
            "v1.10",
            "2",
            "2026.12.22",
            "2027.1.3",
        ];
        assert!(ascending.map(version).is_sorted());
        assert_eq!(version("1.2"), version(" V1.2.0\n"));
        assert_eq!(version(" v1.2.0 ").to_string(), "1.2.0");
    }

    #[test]
    fn other_texts_are_no_versions() {
        for text in [
            "",
            "v",
            "1.",
            "1..2",
            "1.2-beta",
            "abc",
            "1.-2",
            "+1",
            "vv1",
            "1 .2",
            "１.2",
            "99999999999999999999",
        ] {
            assert!(text.parse::<SemanticVersion>().is_err(), "{text}");
        }
    }

    #[test]
    fn only_versions_can_be_newer() {
        assert!(is_newer("v1.10", "1.9"));
        assert!(!is_newer("1.9", "1.9.0"));
        assert!(!is_newer("nightly", "1.0"));
        assert!(!is_newer("1.0", "nightly"));
    }
}
