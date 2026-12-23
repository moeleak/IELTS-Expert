//! The records of the user: attempts, mistakes, annotations, essays and spelling.

mod database;
mod import;
mod record_store;
mod records;

pub use database::{RecordDatabase, RecordError};
pub use import::{ImportedAnnotation, ImportedMistake, ImportedRecords, ImportedSpelling};
pub use record_store::RecordStore;
pub use records::{Annotation, Attempt, Essay, Mistake, RecordRevisions, SpellingRecord};

#[cfg(test)]
mod tests;
