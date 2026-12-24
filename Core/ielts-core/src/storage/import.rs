//! Takes over the records of earlier versions of the Mac app, which kept them in a file of SwiftData.

use std::time::SystemTime;

use rusqlite::{Connection, OptionalExtension, named_params, params};
use uuid::Uuid;

use super::database::RecordKind;
use super::record_store::{milliseconds, put_attempt, put_essay, subject_name};
use super::{Attempt, Essay, RecordDatabase};
use crate::Num;
use crate::model::Subject;
use crate::text::{TextSpan, paragraph_anchor};

/// Exists only in files with imported records, so that all others look the same on every system. It isn't a step of the migrations for the same reason.
const IMPORTS: &str = "CREATE TABLE IF NOT EXISTS imports (source TEXT PRIMARY KEY, changed_at INTEGER NOT NULL) WITHOUT ROWID";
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
    /// Whether [`Self::import_records`] has already taken over the old file as it is now, so that it needn't be read again.
    ///
    /// `changed_at`: when the old file was last changed.
    pub fn has_imported(&self, changed_at: SystemTime) -> bool {
        let tables = self.read(
            "SELECT count(*) FROM sqlite_schema WHERE type = 'table' AND name = 'imports'",
            [],
            |row| row.get::<_, i64>(0),
        );
        tables == [1]
            && !self
                .read(
                    "SELECT 1 FROM imports WHERE source = ?1 AND changed_at >= ?2",
                    params![SOURCE, milliseconds(changed_at)],
                    |_| Ok(()),
                )
                .is_empty()
    }

    /// Adds the records of the old file, all or none of them. Calling it again for the same file changes nothing.
    ///
    /// Records that were made in the meantime are kept. Where both have counted the same question or word, the counts are added up and the later result is valid.
    ///
    /// Somebody may go back to the old version for a while. The file has a later `changed_at` then, and only what is newer than the last time is taken over.
    ///
    /// Returns false when they couldn't be saved. The old file has to stay then, so that it can be tried again.
    pub fn import_records(&self, records: &ImportedRecords, changed_at: SystemTime) -> bool {
        let kinds = [
            RecordKind::Attempts,
            RecordKind::Mistakes,
            RecordKind::Annotations,
            RecordKind::Essays,
            RecordKind::Spelling,
        ];
        self.has_imported(changed_at)
            || self
                .write(&kinds, |transaction| {
                    import(transaction, records, milliseconds(changed_at))
                })
                .is_some()
    }
}

fn import(
    connection: &Connection,
    records: &ImportedRecords,
    changed_at: i64,
) -> rusqlite::Result<()> {
    connection.execute(IMPORTS, [])?;
    let sql = "SELECT changed_at FROM imports WHERE source = ?1";
    let before = connection.query_row(sql, [SOURCE], |row| row.get(0));
    let before: Option<i64> = before.optional()?;
    // Another window or program was faster.
    if before.is_some_and(|before| before >= changed_at) {
        return Ok(());
    }
    connection.execute(
        "INSERT INTO imports VALUES (?1, ?2) ON CONFLICT (source) DO UPDATE SET changed_at = ?2",
        params![SOURCE, changed_at],
    )?;
    // What the user has deleted since the last time must not come back.
    let is_new = |time: SystemTime| before.is_none_or(|before| milliseconds(time) > before);
    for attempt in &records.attempts {
        let sql = "SELECT updated_at FROM attempts WHERE id = ?1";
        if is_new(attempt.updated_at) && is_later(connection, sql, attempt.id, attempt.updated_at)?
        {
            put_attempt(connection, attempt)?;
        }
    }
    for essay in &records.essays {
        let sql = "SELECT updated_at FROM essays WHERE id = ?1";
        if is_new(essay.updated_at) && is_later(connection, sql, essay.id, essay.updated_at)? {
            put_essay(connection, essay)?;
        }
    }
    for mistake in &records.mistakes {
        if is_new(mistake.last_wrong_at) || mistake.mastered_at.is_some_and(is_new) {
            import_mistake(connection, mistake, before.is_some())?;
        }
    }
    for annotation in &records.annotations {
        if is_new(annotation.created_at) {
            import_annotation(connection, annotation)?;
        }
    }
    for record in &records.spelling {
        if is_new(record.updated_at) {
            import_spelling(connection, record, before.is_some())?;
        }
    }
    Ok(())
}

/// Whether there is no record with this id, or an earlier state of it.
fn is_later(
    connection: &Connection,
    sql: &str,
    id: Uuid,
    updated_at: SystemTime,
) -> rusqlite::Result<bool> {
    let known = connection.query_row(sql, [id.to_string()], |row| row.get::<_, i64>(0));
    let known = known.optional()?;
    Ok(known.is_none_or(|known| known < milliseconds(updated_at)))
}

/// `is_counted`: the last import has already added a part of the count.
fn import_mistake(
    connection: &Connection,
    mistake: &ImportedMistake,
    is_counted: bool,
) -> rusqlite::Result<()> {
    connection.execute(
        // In an update, every expression sees the row as it was before.
        "INSERT INTO mistakes (pack_id, unit_id, number, subject, wrong_count, last_wrong_at, mastered_at, last_response)
         VALUES (:pack, :unit, :number, :subject, :count, :time, :mastered, :response)
         ON CONFLICT (pack_id, unit_id, number) DO UPDATE SET
            wrong_count = CASE WHEN :counted THEN max(wrong_count, :count) ELSE wrong_count + :count END,
            mastered_at = CASE WHEN max(last_wrong_at, coalesce(mastered_at, last_wrong_at)) < max(:time, coalesce(:mastered, :time)) THEN :mastered ELSE mastered_at END,
            last_response = CASE WHEN last_wrong_at < :time THEN :response ELSE last_response END,
            last_wrong_at = max(last_wrong_at, :time)",
        named_params! {
            ":pack": mistake.pack_id,
            ":unit": mistake.unit_id,
            ":number": mistake.number,
            ":subject": subject_name(mistake.subject),
            ":count": mistake.wrong_count,
            ":counted": is_counted,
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

/// `is_counted`: see [`import_mistake`].
fn import_spelling(
    connection: &Connection,
    record: &ImportedSpelling,
    is_counted: bool,
) -> rusqlite::Result<()> {
    connection.execute(
        "INSERT INTO spelling VALUES (:pack, :item, :unit, :attempts, :mistakes, :mastered, :time)
         ON CONFLICT (pack_id, item_id) DO UPDATE SET
            attempts = CASE WHEN :counted THEN max(attempts, :attempts) ELSE attempts + :attempts END,
            mistakes = CASE WHEN :counted THEN max(mistakes, :mistakes) ELSE mistakes + :mistakes END,
            is_mastered = CASE WHEN updated_at < :time THEN :mastered ELSE is_mastered END,
            unit_id = CASE WHEN updated_at < :time THEN :unit ELSE unit_id END,
            updated_at = max(updated_at, :time)",
        named_params! {
            ":pack": record.pack_id,
            ":item": record.item_id,
            ":unit": record.unit_id,
            ":attempts": record.attempts,
            ":mistakes": record.mistakes,
            ":counted": is_counted,
            ":mastered": record.is_mastered,
            ":time": milliseconds(record.updated_at),
        },
    )?;
    Ok(())
}
