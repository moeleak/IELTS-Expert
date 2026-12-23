use std::{fmt, fs, path::Path, sync::Mutex, time::Duration};

use rusqlite::{Connection, OpenFlags, Params, Row, Transaction, TransactionBehavior};

use super::RecordRevisions;
use crate::error::system_message;
use crate::ffi::lock;
use crate::localization::text;

/// Each step brings the file from one version to the next. Never change a step that was released; add another one.
const MIGRATIONS: [&str; 1] = [r#"CREATE TABLE attempts (
    id TEXT PRIMARY KEY, pack_id TEXT NOT NULL, subject TEXT NOT NULL, is_mock INTEGER NOT NULL, title TEXT NOT NULL, unit_ids TEXT NOT NULL,
    started_at INTEGER NOT NULL, updated_at INTEGER NOT NULL, submitted_at INTEGER, elapsed REAL NOT NULL, responses TEXT NOT NULL, flagged TEXT NOT NULL,
    correct INTEGER NOT NULL, total INTEGER NOT NULL) WITHOUT ROWID;
CREATE INDEX attempts_by_pack ON attempts (pack_id, updated_at);
CREATE TABLE mistakes (
    id INTEGER PRIMARY KEY, pack_id TEXT NOT NULL, unit_id TEXT NOT NULL, number INTEGER NOT NULL, subject TEXT NOT NULL, wrong_count INTEGER NOT NULL,
    last_wrong_at INTEGER NOT NULL, mastered_at INTEGER, last_response TEXT NOT NULL, UNIQUE (pack_id, unit_id, number));
CREATE TABLE annotations (
    id INTEGER PRIMARY KEY AUTOINCREMENT, pack_id TEXT NOT NULL, unit_id TEXT NOT NULL, anchor TEXT NOT NULL, location INTEGER NOT NULL, length INTEGER NOT NULL,
    note TEXT, quote TEXT NOT NULL, created_at INTEGER NOT NULL);
CREATE INDEX annotations_by_unit ON annotations (pack_id, unit_id);
CREATE TABLE essays (
    id TEXT PRIMARY KEY, pack_id TEXT NOT NULL, unit_id TEXT NOT NULL, text TEXT NOT NULL, started_at INTEGER NOT NULL, updated_at INTEGER NOT NULL,
    submitted_at INTEGER, elapsed REAL NOT NULL, is_mock INTEGER NOT NULL) WITHOUT ROWID;
CREATE INDEX essays_by_pack ON essays (pack_id, updated_at);
CREATE TABLE spelling (
    pack_id TEXT NOT NULL, item_id TEXT NOT NULL, unit_id TEXT NOT NULL, attempts INTEGER NOT NULL, mistakes INTEGER NOT NULL, is_mastered INTEGER NOT NULL,
    updated_at INTEGER NOT NULL, PRIMARY KEY (pack_id, item_id)) WITHOUT ROWID;"#];

/// Why the file with the records can't be opened. The text is in the interface language, unless it comes from the system.
#[derive(Debug, Clone, PartialEq, Eq, uniffi::Error)]
#[uniffi(flat_error)]
pub enum RecordError {
    NewerVersion,
    Io(String),
    Database(String),
}

impl fmt::Display for RecordError {
    fn fmt(&self, formatter: &mut fmt::Formatter<'_>) -> fmt::Result {
        match self {
            Self::NewerVersion => formatter.write_str(&text!(
                "They were saved by a newer version of the app. Update the app first."
            )),
            Self::Io(reason) | Self::Database(reason) => formatter.write_str(reason),
        }
    }
}

impl std::error::Error for RecordError {}

impl From<rusqlite::Error> for RecordError {
    fn from(error: rusqlite::Error) -> Self {
        Self::Database(error.to_string())
    }
}

/// What a change concerns.
#[derive(Debug, Clone, Copy)]
pub(super) enum RecordKind {
    Attempts,
    Mistakes,
    Annotations,
    Essays,
    Spelling,
}

/// The file with all records, for every question pack.
///
/// A file that can't be opened is never replaced, so that the user's records are not wiped.
#[derive(Debug, uniffi::Object)]
pub struct RecordDatabase(Mutex<State>);

#[derive(Debug)]
struct State {
    /// None after [`RecordDatabase::close`].
    connection: Option<Connection>,
    revisions: RecordRevisions,
    last_failure: Option<String>,
    has_read_failed: bool,
}

#[uniffi::export]
impl RecordDatabase {
    /// Opens a file, which is created together with its folder; ":memory:" for tests.
    #[uniffi::constructor]
    pub fn new(path: String) -> Result<Self, RecordError> {
        if let Some(folder) = Path::new(&path).parent() {
            fs::create_dir_all(folder).map_err(|error| RecordError::Io(system_message(&error)))?;
        }
        let flags = OpenFlags::SQLITE_OPEN_READ_WRITE
            | OpenFlags::SQLITE_OPEN_CREATE
            | OpenFlags::SQLITE_OPEN_NO_MUTEX;
        let mut connection = Connection::open_with_flags(path, flags)?;
        // The time that the window stands still when another program locks the file.
        connection.busy_timeout(Duration::from_secs(1))?;
        // Answers are saved with every change, so writing has to be quick.
        connection.execute_batch("PRAGMA journal_mode = WAL; PRAGMA synchronous = NORMAL;")?;
        migrate(&mut connection)?;
        Ok(Self(Mutex::new(State {
            connection: Some(connection),
            revisions: RecordRevisions::default(),
            last_failure: None,
            has_read_failed: false,
        })))
    }

    /// Grows with every change of any question pack.
    pub fn revisions(&self) -> RecordRevisions {
        lock(&self.0).revisions
    }

    /// Why records could not be saved, for example because the disk is full, or could not be read, for example because a part of the file is damaged. The message is in the interface language.
    ///
    /// It is a new one when `failures` in [`Self::revisions`] has grown. Reading is reported only once.
    pub fn last_failure(&self) -> Option<String> {
        lock(&self.0).last_failure.clone()
    }

    /// Closes the file. Afterwards nothing is saved any more, and all records appear empty.
    pub fn close(&self) {
        lock(&self.0).connection = None;
    }
}

impl RecordDatabase {
    /// Runs changes in one transaction. A failure must not interrupt an exam, so it is only reported.
    pub(super) fn write<T>(
        &self,
        kinds: &[RecordKind],
        changes: impl FnOnce(&Transaction) -> rusqlite::Result<T>,
    ) -> Option<T> {
        let mut state = lock(&self.0);
        let connection = state.connection.as_mut()?;
        let result = connection
            .transaction_with_behavior(TransactionBehavior::Immediate)
            .and_then(|transaction| {
                let result = changes(&transaction)?;
                transaction.commit()?;
                Ok(result)
            });
        match result {
            Ok(result) => {
                for kind in kinds {
                    *state.revisions.of(*kind) += 1;
                }
                Some(result)
            }
            Err(error) => {
                state.fail(text!("Can’t save your records: %@", error.to_string()));
                None
            }
        }
    }

    /// Reads outside of a transaction. Records that can't be read appear empty, so that the question pack stays usable.
    pub(super) fn read<T>(
        &self,
        sql: &str,
        parameters: impl Params,
        read: impl FnMut(&Row) -> rusqlite::Result<T>,
    ) -> Vec<T> {
        let mut state = lock(&self.0);
        let Some(connection) = &state.connection else {
            return Vec::new();
        };
        query(connection, sql, parameters, read).unwrap_or_else(|error| {
            if !state.has_read_failed {
                state.fail(text!("Can’t read your records: %@", error.to_string()));
            }
            state.has_read_failed = true;
            Vec::new()
        })
    }

    #[cfg(test)]
    pub(crate) fn execute(&self, sql: &str) {
        let state = lock(&self.0);
        state
            .connection
            .as_ref()
            .unwrap()
            .execute_batch(sql)
            .unwrap();
    }
}

impl State {
    fn fail(&mut self, message: String) {
        self.last_failure = Some(message);
        self.revisions.failures += 1;
    }
}

impl RecordRevisions {
    fn of(&mut self, kind: RecordKind) -> &mut u64 {
        match kind {
            RecordKind::Attempts => &mut self.attempts,
            RecordKind::Mistakes => &mut self.mistakes,
            RecordKind::Annotations => &mut self.annotations,
            RecordKind::Essays => &mut self.essays,
            RecordKind::Spelling => &mut self.spelling,
        }
    }
}

/// All rows of a query. A transaction can be used as a connection.
pub(super) fn query<T>(
    connection: &Connection,
    sql: &str,
    parameters: impl Params,
    read: impl FnMut(&Row) -> rusqlite::Result<T>,
) -> rusqlite::Result<Vec<T>> {
    connection
        .prepare(sql)?
        .query_map(parameters, read)?
        .collect()
}

fn migrate(connection: &mut Connection) -> Result<(), RecordError> {
    let version: i64 = connection.query_row("PRAGMA user_version", [], |row| row.get(0))?;
    let done = usize::try_from(version).unwrap_or_default();
    if done > MIGRATIONS.len() {
        return Err(RecordError::NewerVersion);
    }
    for (index, step) in MIGRATIONS.iter().enumerate().skip(done) {
        let transaction = connection.transaction_with_behavior(TransactionBehavior::Immediate)?;
        transaction.execute_batch(step)?;
        transaction.pragma_update(None, "user_version", index as i64 + 1)?;
        transaction.commit()?;
    }
    Ok(())
}
