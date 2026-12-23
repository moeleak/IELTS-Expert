//! Takes over the records of earlier versions of the Mac app, which kept them in a file of SwiftData.

use std::time::SystemTime;

use rusqlite::{Connection, OptionalExtension, named_params, params};

use super::database::RecordKind;
use super::record_store::{milliseconds, put_attempt, put_essay, subject_name};
use super::{Attempt, Essay, RecordDatabase};
use crate::Num;
use crate::model::Subject;
use crate::text::{TextSpan, paragraph_anchor};

/// Exists only in files with imported records, so that all others look the same on every system. It isn't a step of the migrations for the same reason.
const IMPORTS: &str = "CREATE TABLE IF NOT EXISTS imports (source TEXT PRIMARY KEY, imported_at INTEGER NOT NULL) WITHOUT ROWID";
const SOURCE: &str = "SwiftData";

/// All records of all question packs.
#[derive(Debug, Clone, Default, PartialEq, uniffi::Record)]
pub struct ImportedRecords {
    pub attempts: Vec<Attempt>,
    pub mistakes: Vec<ImportedMistake>,
    pub annotations: Vec<ImportedAnnotation>,
    pub essays: Vec<Essay>,
    pub spelling: Vec<ImportedSpelling>,
}

#[derive(Debug, Clone, PartialEq, uniffi::Record)]
pub struct ImportedMistake {
    pub pack_id: String,
    pub unit_id: String,
    pub number: Num,
    pub subject: Subject,
    pub wrong_count: Num,
    pub last_wrong_at: SystemTime,
    pub mastered_at: Option<SystemTime>,
    pub last_response: String,
}

#[derive(Debug, Clone, PartialEq, uniffi::Record)]
pub struct ImportedAnnotation {
    pub pack_id: String,
    pub unit_id: String,
    /// Version 1.0 only recorded passage paragraphs and left this empty.
    pub anchor: Option<String>,
    /// The index of the paragraph, for annotations without an anchor.
    pub paragraph: Num,
    pub range: TextSpan,
    pub note: Option<String>,
    /// Version 1.0 didn't store the quoted text either. The list of notes takes it from the passage.
    pub quote: Option<String>,
    pub created_at: SystemTime,
}

#[derive(Debug, Clone, PartialEq, uniffi::Record)]
pub struct ImportedSpelling {
    pub pack_id: String,
    pub unit_id: String,
    pub item_id: String,
    pub attempts: Num,
    pub mistakes: Num,
    pub is_mastered: bool,
    pub updated_at: SystemTime,
}

#[uniffi::export]
impl RecordDatabase {
    /// Whether [`Self::import_records`] has already worked, so that the old file needn't be read again.
    pub fn has_imported(&self) -> bool {
        let tables = self.read(
            "SELECT count(*) FROM sqlite_schema WHERE type = 'table' AND name = 'imports'",
            [],
            |row| row.get::<_, i64>(0),
        );
        tables == [1]
            && !self
                .read("SELECT 1 FROM imports WHERE source = ?1", [SOURCE], |_| {
                    Ok(())
                })
                .is_empty()
    }

    /// Adds the records of the old file, all or none of them. It happens only once; later calls change nothing.
    ///
    /// Records that were made in the meantime are kept. Where both have counted the same question or word, the counts are added up and the later result is valid.
    ///
    /// Returns false when they couldn't be saved. The old file has to stay then, so that it can be tried again.
    pub fn import_records(&self, records: &ImportedRecords) -> bool {
        let kinds = [
            RecordKind::Attempts,
            RecordKind::Mistakes,
            RecordKind::Annotations,
            RecordKind::Essays,
            RecordKind::Spelling,
        ];
        self.has_imported()
            || self
                .write(&kinds, |transaction| import(transaction, records))
                .is_some()
    }
}

fn import(connection: &Connection, records: &ImportedRecords) -> rusqlite::Result<()> {
    connection.execute(IMPORTS, [])?;
    let is_new = connection.execute(
        "INSERT OR IGNORE INTO imports VALUES (?1, ?2)",
        params![SOURCE, milliseconds(SystemTime::now())],
    )?;
    // Another window or program was faster.
    if is_new == 0 {
        return Ok(());
    }
    for attempt in &records.attempts {
        let id = attempt.id.to_string();
        if !exists(connection, "SELECT 1 FROM attempts WHERE id = ?1", &id)? {
            put_attempt(connection, attempt)?;
        }
    }
    for essay in &records.essays {
        let id = essay.id.to_string();
        if !exists(connection, "SELECT 1 FROM essays WHERE id = ?1", &id)? {
            put_essay(connection, essay)?;
        }
    }
    for mistake in &records.mistakes {
        import_mistake(connection, mistake)?;
    }
    for annotation in &records.annotations {
        import_annotation(connection, annotation)?;
    }
    for record in &records.spelling {
        import_spelling(connection, record)?;
    }
    Ok(())
}

fn exists(connection: &Connection, sql: &str, id: &str) -> rusqlite::Result<bool> {
    let row = connection.query_row(sql, [id], |_| Ok(())).optional()?;
    Ok(row.is_some())
}

fn import_mistake(connection: &Connection, mistake: &ImportedMistake) -> rusqlite::Result<()> {
    connection.execute(
        // In an update, every expression sees the row as it was before.
        "INSERT INTO mistakes (pack_id, unit_id, number, subject, wrong_count, last_wrong_at, mastered_at, last_response)
         VALUES (:pack, :unit, :number, :subject, :count, :time, :mastered, :response)
         ON CONFLICT (pack_id, unit_id, number) DO UPDATE SET
            wrong_count = wrong_count + :count,
            mastered_at = CASE WHEN last_wrong_at < :time THEN :mastered ELSE mastered_at END,
            last_response = CASE WHEN last_wrong_at < :time THEN :response ELSE last_response END,
            last_wrong_at = max(last_wrong_at, :time)",
        named_params! {
            ":pack": mistake.pack_id,
            ":unit": mistake.unit_id,
            ":number": mistake.number,
            ":subject": subject_name(mistake.subject),
            ":count": mistake.wrong_count,
            ":time": milliseconds(mistake.last_wrong_at),
            ":mastered": mistake.mastered_at.map(milliseconds),
            ":response": mistake.last_response,
        },
    )?;
    Ok(())
}

/// The same highlight twice would have to be removed twice, so it is only added when there is none like it.
fn import_annotation(
    connection: &Connection,
    annotation: &ImportedAnnotation,
) -> rusqlite::Result<()> {
    let anchor = annotation.anchor.clone();
    let anchor = anchor.unwrap_or_else(|| paragraph_anchor(annotation.paragraph));
    connection.execute(
        "INSERT INTO annotations (pack_id, unit_id, anchor, location, length, note, quote, created_at)
         SELECT :pack, :unit, :anchor, :start, :length, :note, :quote, :time
         WHERE NOT EXISTS (
            SELECT 1 FROM annotations WHERE pack_id = :pack AND unit_id = :unit AND anchor = :anchor AND location = :start AND length = :length AND note IS :note)",
        named_params! {
            ":pack": annotation.pack_id,
            ":unit": annotation.unit_id,
            ":anchor": anchor,
            ":start": annotation.range.start,
            ":length": annotation.range.length,
            ":note": annotation.note,
            ":quote": annotation.quote.as_deref().unwrap_or_default(),
            ":time": milliseconds(annotation.created_at),
        },
    )?;
    Ok(())
}

fn import_spelling(connection: &Connection, record: &ImportedSpelling) -> rusqlite::Result<()> {
    connection.execute(
        "INSERT INTO spelling VALUES (:pack, :item, :unit, :attempts, :mistakes, :mastered, :time)
         ON CONFLICT (pack_id, item_id) DO UPDATE SET
            attempts = attempts + :attempts,
            mistakes = mistakes + :mistakes,
            is_mastered = CASE WHEN updated_at < :time THEN :mastered ELSE is_mastered END,
            unit_id = CASE WHEN updated_at < :time THEN :unit ELSE unit_id END,
            updated_at = max(updated_at, :time)",
        named_params! {
            ":pack": record.pack_id,
            ":item": record.item_id,
            ":unit": record.unit_id,
            ":attempts": record.attempts,
            ":mistakes": record.mistakes,
            ":mastered": record.is_mastered,
            ":time": milliseconds(record.updated_at),
        },
    )?;
    Ok(())
}
