//! Fixed paths inside the pack.

use crate::PackError;

pub const MANIFEST: &str = "manifest.json";
pub const CATALOG: &str = "catalog.json";

pub fn exam(id: &str) -> String {
    format!("units/{id}.json")
}

pub fn transcript(id: &str) -> String {
    format!("transcripts/{id}.json")
}

pub fn writing(id: &str) -> String {
    format!("writing/{id}.json")
}

pub fn spelling(id: &str) -> String {
    format!("spelling/{id}.json")
}

pub fn recall(id: &str) -> String {
    format!("recall/{id}.json")
}

/// Only relative paths are accepted, so that extracting never writes outside the destination.
pub fn validate(path: &str) -> Result<(), PackError> {
    let is_valid = path.len() <= 1024
        && !path.contains(['\\', '\0'])
        && path.split('/').all(|part| !matches!(part, "" | "." | ".."));
    if is_valid {
        Ok(())
    } else {
        Err(PackError::InvalidPath(path.into()))
    }
}
