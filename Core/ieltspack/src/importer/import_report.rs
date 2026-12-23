use std::collections::BTreeSet;

use serde::Serialize;

use super::html_converter::HtmlConverter;

/// What the import found. No pack is written while `problems` isn't empty.
#[derive(Debug, Default, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct ImportReport {
    pub problems: Vec<String>,
    pub fixes: Vec<String>,
    pub skipped: Vec<String>,
    pub unknown_tags: BTreeSet<String>,
    pub unknown_entities: BTreeSet<String>,
}

impl ImportReport {
    pub fn merge(&mut self, other: Self) {
        self.problems.extend(other.problems);
        self.fixes.extend(other.fixes);
        self.skipped.extend(other.skipped);
        self.unknown_tags.extend(other.unknown_tags);
        self.unknown_entities.extend(other.unknown_entities);
    }

    pub fn absorb(&mut self, converter: HtmlConverter) {
        self.unknown_tags.extend(converter.unknown_tags);
        self.unknown_entities.extend(converter.unknown_entities);
    }
}
