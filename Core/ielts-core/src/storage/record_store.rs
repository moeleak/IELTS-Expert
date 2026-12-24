use std::{
    collections::{BTreeMap, BTreeSet, HashMap},
    sync::Arc,
    time::{Duration, SystemTime},
};

use rusqlite::{Connection, Params, Row, named_params, params, types::Type};
use serde::Serialize;
use serde::de::DeserializeOwned;
use uuid::Uuid;

use super::database::{RecordKind, query};
use super::{Annotation, Attempt, Essay, Mistake, RecordDatabase, RecordRevisions, SpellingRecord};
use crate::Num;
use crate::grading::UnitGrade;
use crate::model::{ExamUnit, Subject};
use crate::practice::{Clock, SystemClock};
use crate::text::{TextContent, TextSpan};

/// Reads and writes the records of one question pack.
#[derive(uniffi::Object)]
pub struct RecordStore {
    database: Arc<RecordDatabase>,
    pack_id: String,
    clock: Arc<dyn Clock>,
}

#[uniffi::export]
impl RecordStore {
    #[uniffi::constructor]
    pub fn new(database: Arc<RecordDatabase>, pack_id: String) -> Self {
        Self::with_clock(database, pack_id, Arc::new(SystemClock::default()))
    }

    pub fn pack_id(&self) -> String {
        self.pack_id.clone()
    }

    /// See [`RecordDatabase::revisions`].
    pub fn revisions(&self) -> RecordRevisions {
        self.database.revisions()
    }

    // MARK: Answering

    /// The latest first.
    pub fn attempts(&self) -> Vec<Attempt> {
        self.read_attempts("ORDER BY updated_at DESC, id", params![self.pack_id])
    }

    pub fn attempt(&self, id: Uuid) -> Option<Attempt> {
        let parameters = params![self.pack_id, id.to_string()];
        self.read_attempts("AND id = ?2", parameters).pop()
    }

    /// The unsubmitted attempt of a practice.
    pub fn unfinished_practice(&self, unit_id: String) -> Option<Attempt> {
        let rows = "AND NOT is_mock AND submitted_at IS NULL ORDER BY updated_at DESC, id";
        self.first_practice(&unit_id, rows)
    }

    /// The last practice that was submitted.
    pub fn submitted_practice(&self, unit_id: String) -> Option<Attempt> {
        let rows = "AND NOT is_mock AND submitted_at IS NOT NULL ORDER BY submitted_at DESC, updated_at DESC, id";
        self.first_practice(&unit_id, rows)
    }

    /// Adds or replaces an attempt.
    pub fn save_attempt(&self, attempt: &Attempt) -> bool {
        let saved = self.database.write(&[RecordKind::Attempts], |transaction| {
            put_attempt(transaction, attempt)
        });
        saved.is_some()
    }

    pub fn delete_attempt(&self, id: Uuid) -> bool {
        let deleted = self.database.write(&[RecordKind::Attempts], |transaction| {
            transaction.execute("DELETE FROM attempts WHERE id = ?1", [id.to_string()])
        });
        deleted.is_some()
    }

    // MARK: Mistakes

    /// The latest first.
    pub fn mistakes(&self) -> Vec<Mistake> {
        self.database.read(
            "SELECT id, unit_id, number, subject, wrong_count, last_wrong_at, mastered_at, last_response
             FROM mistakes WHERE pack_id = ?1 ORDER BY last_wrong_at DESC, id",
            [&self.pack_id],
            |row| {
                Ok(Mistake {
                    id: row.get(0)?,
                    unit_id: row.get(1)?,
                    number: number(row, 2)?,
                    subject: subject(row, 3)?,
                    wrong_count: number(row, 4)?,
                    last_wrong_at: date(row.get(5)?),
                    mastered_at: row.get::<_, Option<i64>>(6)?.map(date),
                    last_response: row.get(7)?,
                })
            },
        )
    }

    pub fn open_mistake_count(&self) -> Num {
        let counts = self.database.read(
            "SELECT count(*) FROM mistakes WHERE pack_id = ?1 AND mastered_at IS NULL",
            [&self.pack_id],
            |row| number(row, 0),
        );
        counts.first().copied().unwrap_or_default()
    }

    pub fn set_mastered(&self, mistake_id: i64, is_mastered: bool) -> bool {
        let time = is_mastered.then(|| self.now());
        let updated = self.database.write(&[RecordKind::Mistakes], |transaction| {
            transaction.execute(
                "UPDATE mistakes SET mastered_at = ?2 WHERE id = ?1",
                params![mistake_id, time],
            )
        });
        updated.is_some()
    }

    // MARK: Annotations

    /// In the order they were made.
    pub fn annotations(&self, unit_id: String) -> Vec<Annotation> {
        self.database
            .read(ANNOTATIONS_OF_UNIT, [&self.pack_id, &unit_id], annotation)
    }

    /// Highlights a part of a text, or adds a note to it. `text` is the whole text at the anchor, as in [`TextContent::text`].
    ///
    /// Merges with overlapping highlights that have no note; those with a note stay separate.
    ///
    /// Returns the id of the new annotation, or null when it couldn't be saved.
    pub fn annotate(
        &self,
        unit_id: String,
        anchor: String,
        range: TextSpan,
        text: String,
        note: Option<String>,
    ) -> Option<i64> {
        let time = self.now();
        self.database.write(&[RecordKind::Annotations], |transaction| {
            let mut merged = range;
            let parameters = [&self.pack_id, &unit_id];
            for highlight in query(transaction, ANNOTATIONS_OF_UNIT, parameters, annotation)? {
                let is_replaced = highlight.anchor == anchor
                    && highlight.note.is_none()
                    && !highlight.range.intersect(range).is_empty();
                if !is_replaced {
                    continue;
                }
                if note.is_none() {
                    merged = merged.union(highlight.range);
                }
                transaction.execute("DELETE FROM annotations WHERE id = ?1", [highlight.id])?;
            }
            let quote = TextContent::from(text.as_str()).quote(merged);
            transaction.query_row(
                "INSERT INTO annotations (pack_id, unit_id, anchor, location, length, note, quote, created_at)
                 VALUES (?1, ?2, ?3, ?4, ?5, ?6, ?7, ?8) RETURNING id",
                params![self.pack_id, unit_id, anchor, merged.start, merged.length, note, quote, time],
                |row| row.get(0),
            )
        })
    }

    /// A note becomes a highlight without a text.
    pub fn update_note(&self, annotation_id: i64, note: Option<String>) -> bool {
        let updated = self
            .database
            .write(&[RecordKind::Annotations], |transaction| {
                transaction.execute(
                    "UPDATE annotations SET note = ?2 WHERE id = ?1",
                    params![annotation_id, note],
                )
            });
        updated.is_some()
    }

    pub fn delete_annotation(&self, id: i64) -> bool {
        let deleted = self
            .database
            .write(&[RecordKind::Annotations], |transaction| {
                transaction.execute("DELETE FROM annotations WHERE id = ?1", [id])
            });
        deleted.is_some()
    }

    // MARK: Writing

    /// The latest first.
    pub fn essays(&self) -> Vec<Essay> {
        let parameters = params![self.pack_id];
        self.read_essays("ORDER BY updated_at DESC, id", parameters)
    }

    pub fn essay(&self, id: Uuid) -> Option<Essay> {
        let parameters = params![self.pack_id, id.to_string()];
        self.read_essays("AND id = ?2", parameters).pop()
    }

    pub fn draft(&self, unit_id: String) -> Option<Essay> {
        let rows = "AND unit_id = ?2 AND submitted_at IS NULL AND NOT is_mock ORDER BY updated_at DESC, id LIMIT 1";
        self.read_essays(rows, params![self.pack_id, unit_id]).pop()
    }

    /// Adds or replaces essays.
    pub fn save_essays(&self, essays: &[Essay]) -> bool {
        if essays.is_empty() {
            return true;
        }
        let saved = self.database.write(&[RecordKind::Essays], |transaction| {
            essays
                .iter()
                .try_for_each(|essay| put_essay(transaction, essay))
        });
        saved.is_some()
    }

    pub fn delete_essays(&self, ids: &[Uuid]) -> bool {
        if ids.is_empty() {
            return true;
        }
        let deleted = self.database.write(&[RecordKind::Essays], |transaction| {
            ids.iter().try_for_each(|id| {
                transaction.execute("DELETE FROM essays WHERE id = ?1", [id.to_string()])?;
                Ok(())
            })
        });
        deleted.is_some()
    }

    // MARK: Spelling

    pub fn spelling(&self) -> Vec<SpellingRecord> {
        self.database.read(
            "SELECT unit_id, item_id, attempts, mistakes, is_mastered FROM spelling WHERE pack_id = ?1 ORDER BY unit_id, item_id",
            [&self.pack_id],
            |row| {
                Ok(SpellingRecord {
                    unit_id: row.get(0)?,
                    item_id: row.get(1)?,
                    attempts: number(row, 2)?,
                    mistakes: number(row, 3)?,
                    is_mastered: row.get(4)?,
                })
            },
        )
    }

    pub fn record_spelling(&self, unit_id: String, item_id: String, is_correct: bool) -> bool {
        let time = self.now();
        let saved = self.database.write(&[RecordKind::Spelling], |transaction| {
            transaction.execute(
                "INSERT INTO spelling VALUES (:pack, :item, :unit, 1, :wrong, :correct, :time)
                 ON CONFLICT (pack_id, item_id) DO UPDATE SET attempts = attempts + 1, mistakes = mistakes + :wrong, is_mastered = :correct, updated_at = :time",
                named_params! {":pack": self.pack_id, ":item": item_id, ":unit": unit_id, ":wrong": !is_correct, ":correct": is_correct, ":time": time},
            )
        });
        saved.is_some()
    }
}

impl RecordStore {
    pub(crate) fn with_clock(
        database: Arc<RecordDatabase>,
        pack_id: String,
        clock: Arc<dyn Clock>,
    ) -> Self {
        Self {
            database,
            pack_id,
            clock,
        }
    }

    /// Saves a submitted attempt together with its mistakes.
    pub fn submit<'a>(
        &self,
        attempt: &Attempt,
        units: impl IntoIterator<Item = &'a ExamUnit>,
        grade: &UnitGrade,
    ) -> bool {
        let time = self.now();
        let kinds = [RecordKind::Attempts, RecordKind::Mistakes];
        let saved = self.database.write(&kinds, |transaction| {
            put_attempt(transaction, attempt)?;
            for unit in units {
                for question in unit.questions() {
                    if grade.results.get(&question.number) == Some(&true) {
                        self.master(transaction, unit, question.number, time)?;
                    } else {
                        let response = attempt.responses.get(&question.number);
                        let response = response.map_or("", String::as_str);
                        self.count_mistake(transaction, unit, question.number, response, time)?;
                    }
                }
            }
            Ok(())
        });
        saved.is_some()
    }

    /// Unit → words not yet spelled correctly.
    pub fn spelling_mistakes(&self) -> BTreeMap<String, BTreeSet<String>> {
        let mut mistakes = BTreeMap::<_, BTreeSet<_>>::new();
        for record in self
            .spelling()
            .into_iter()
            .filter(|record| !record.is_mastered)
        {
            mistakes
                .entry(record.unit_id)
                .or_default()
                .insert(record.item_id);
        }
        mistakes
    }

    fn now(&self) -> i64 {
        milliseconds(self.clock.now())
    }

    fn first_practice(&self, unit_id: &str, rows: &str) -> Option<Attempt> {
        let attempts = self.read_attempts(rows, params![self.pack_id]);
        attempts
            .into_iter()
            .find(|attempt| attempt.unit_ids == [unit_id])
    }

    fn master(
        &self,
        connection: &Connection,
        unit: &ExamUnit,
        number: Num,
        time: i64,
    ) -> rusqlite::Result<()> {
        connection.execute(
            "UPDATE mistakes SET mastered_at = ?4 WHERE pack_id = ?1 AND unit_id = ?2 AND number = ?3 AND mastered_at IS NULL",
            params![self.pack_id, unit.id, number, time],
        )?;
        Ok(())
    }

    fn count_mistake(
        &self,
        connection: &Connection,
        unit: &ExamUnit,
        number: Num,
        response: &str,
        time: i64,
    ) -> rusqlite::Result<()> {
        connection.execute(
            "INSERT INTO mistakes (pack_id, unit_id, number, subject, wrong_count, last_wrong_at, last_response) VALUES (?1, ?2, ?3, ?4, 1, ?5, ?6)
             ON CONFLICT (pack_id, unit_id, number) DO UPDATE SET wrong_count = wrong_count + 1, last_wrong_at = ?5, mastered_at = NULL, last_response = ?6",
            params![self.pack_id, unit.id, number, subject_name(unit.subject), time, response],
        )?;
        Ok(())
    }

    /// The first parameter is the question pack.
    fn read_attempts(&self, rows: &str, parameters: impl Params) -> Vec<Attempt> {
        let sql = format!(
            "SELECT id, pack_id, subject, is_mock, title, unit_ids, started_at, updated_at, submitted_at, elapsed, responses, flagged, correct, total
             FROM attempts WHERE pack_id = ?1 {rows}"
        );
        self.database.read(&sql, parameters, |row| {
            Ok(Attempt {
                id: id(row, 0)?,
                pack_id: row.get(1)?,
                subject: subject(row, 2)?,
                is_mock: row.get(3)?,
                title: row.get(4)?,
                unit_ids: json(row, 5)?,
                started_at: date(row.get(6)?),
                updated_at: date(row.get(7)?),
                submitted_at: row.get::<_, Option<i64>>(8)?.map(date),
                elapsed: row.get(9)?,
                responses: json::<HashMap<i32, String>>(row, 10)?
                    .into_iter()
                    .map(|(number, response)| (number as Num, response))
                    .collect(),
                flagged: json::<Vec<i32>>(row, 11)?
                    .into_iter()
                    .map(|number| number as Num)
                    .collect(),
                correct: number(row, 12)?,
                total: number(row, 13)?,
            })
        })
    }

    /// The first parameter is the question pack.
    fn read_essays(&self, rows: &str, parameters: impl Params) -> Vec<Essay> {
        let sql = format!(
            "SELECT id, pack_id, unit_id, text, started_at, updated_at, submitted_at, elapsed, is_mock
             FROM essays WHERE pack_id = ?1 {rows}"
        );
        self.database.read(&sql, parameters, |row| {
            Ok(Essay {
                id: id(row, 0)?,
                pack_id: row.get(1)?,
                unit_id: row.get(2)?,
                text: row.get(3)?,
                started_at: date(row.get(4)?),
                updated_at: date(row.get(5)?),
                submitted_at: row.get::<_, Option<i64>>(6)?.map(date),
                elapsed: row.get(7)?,
                is_mock: row.get(8)?,
            })
        })
    }
}

// MARK: Rows

const ANNOTATIONS_OF_UNIT: &str =
    "SELECT id, unit_id, anchor, location, length, note, quote, created_at
     FROM annotations WHERE pack_id = ?1 AND unit_id = ?2 ORDER BY created_at, id";

fn annotation(row: &Row) -> rusqlite::Result<Annotation> {
    Ok(Annotation {
        id: row.get(0)?,
        unit_id: row.get(1)?,
        anchor: row.get(2)?,
        range: TextSpan {
            start: number(row, 3)?,
            length: number(row, 4)?,
        },
        note: row.get(5)?,
        quote: row.get(6)?,
        created_at: date(row.get(7)?),
    })
}

pub(super) fn put_attempt(connection: &Connection, attempt: &Attempt) -> rusqlite::Result<()> {
    // Sorted, so that the same answers always give the same text.
    let responses: BTreeMap<_, _> = attempt.responses.iter().collect();
    connection.execute(
        "INSERT INTO attempts VALUES (:id, :pack, :subject, :mock, :title, :units, :started, :updated, :submitted, :elapsed, :responses, :flagged, :correct, :total)
         ON CONFLICT (id) DO UPDATE SET updated_at = :updated, submitted_at = :submitted, elapsed = :elapsed, responses = :responses, flagged = :flagged, correct = :correct, total = :total",
        named_params! {
            ":id": attempt.id.to_string(),
            ":pack": attempt.pack_id,
            ":subject": subject_name(attempt.subject),
            ":mock": attempt.is_mock,
            ":title": attempt.title,
            ":units": to_json(&attempt.unit_ids)?,
            ":started": milliseconds(attempt.started_at),
            ":updated": milliseconds(attempt.updated_at),
            ":submitted": attempt.submitted_at.map(milliseconds),
            ":elapsed": attempt.elapsed,
            ":responses": to_json(&responses)?,
            ":flagged": to_json(&attempt.flagged)?,
            ":correct": attempt.correct,
            ":total": attempt.total,
        },
    )?;
    Ok(())
}

pub(super) fn put_essay(connection: &Connection, essay: &Essay) -> rusqlite::Result<()> {
    connection.execute(
        "INSERT INTO essays VALUES (:id, :pack, :unit, :text, :started, :updated, :submitted, :elapsed, :mock)
         ON CONFLICT (id) DO UPDATE SET text = :text, updated_at = :updated, submitted_at = :submitted, elapsed = :elapsed",
        named_params! {
            ":id": essay.id.to_string(),
            ":pack": essay.pack_id,
            ":unit": essay.unit_id,
            ":text": essay.text,
            ":started": milliseconds(essay.started_at),
            ":updated": milliseconds(essay.updated_at),
            ":submitted": essay.submitted_at.map(milliseconds),
            ":elapsed": essay.elapsed,
            ":mock": essay.is_mock,
        },
    )?;
    Ok(())
}

// MARK: Values

/// Times are stored in milliseconds since 1970.
pub(super) fn milliseconds(time: SystemTime) -> i64 {
    let whole = |duration: Duration| i64::try_from(duration.as_millis()).unwrap_or(i64::MAX);
    match time.duration_since(SystemTime::UNIX_EPOCH) {
        Ok(after) => whole(after),
        Err(before) => {
            let before = before.duration();
            let is_whole = before.subsec_nanos().is_multiple_of(1_000_000);
            -whole(before) - i64::from(!is_whole)
        }
    }
}

fn date(milliseconds: i64) -> SystemTime {
    let distance = Duration::from_millis(milliseconds.unsigned_abs());
    let date = if milliseconds < 0 {
        SystemTime::UNIX_EPOCH.checked_sub(distance)
    } else {
        SystemTime::UNIX_EPOCH.checked_add(distance)
    };
    date.unwrap_or(SystemTime::UNIX_EPOCH)
}

/// Every number has to fit into an `int` of C#.
fn number(row: &Row, column: usize) -> rusqlite::Result<Num> {
    Ok(row.get::<_, i32>(column)? as Num)
}

fn id(row: &Row, column: usize) -> rusqlite::Result<Uuid> {
    let text: String = row.get(column)?;
    Uuid::parse_str(&text).map_err(|error| {
        rusqlite::Error::FromSqlConversionFailure(column, Type::Text, Box::new(error))
    })
}

pub(super) fn subject_name(subject: Subject) -> &'static str {
    match subject {
        Subject::Listening => "Listening",
        Subject::Reading => "Reading",
        Subject::Writing => "Writing",
    }
}

fn subject(row: &Row, column: usize) -> rusqlite::Result<Subject> {
    let name: String = row.get(column)?;
    let subjects = [Subject::Listening, Subject::Writing];
    let subject = subjects
        .into_iter()
        .find(|subject| subject_name(*subject) == name);
    Ok(subject.unwrap_or(Subject::Reading))
}

fn to_json(value: &impl Serialize) -> rusqlite::Result<String> {
    serde_json::to_string(value)
        .map_err(|error| rusqlite::Error::ToSqlConversionFailure(Box::new(error)))
}

/// A record that can't be read appears empty instead of hiding all others.
fn json<T: DeserializeOwned + Default>(row: &Row, column: usize) -> rusqlite::Result<T> {
    let text: String = row.get(column)?;
    Ok(serde_json::from_str(&text).unwrap_or_default())
}
