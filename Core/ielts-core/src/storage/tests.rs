use std::{
    fs,
    sync::Arc,
    time::{Duration, Instant, SystemTime},
};

use rusqlite::{Connection, TransactionBehavior};
use uuid::{Uuid, uuid};

use super::*;
use crate::Num;
use crate::grading::grade;
use crate::localization::{Language, tests::with_language};
use crate::model::{QuestionBody, Subject};
use crate::practice::{Clock, ManualClock};
use crate::testing::{completion, group, media, question, unit};
use crate::text::TextSpan;

/// The records of a question pack in the memory, and the time.
struct Fixture {
    database: Arc<RecordDatabase>,
    store: RecordStore,
    clock: Arc<ManualClock>,
}

impl Default for Fixture {
    fn default() -> Self {
        Self::new(":memory:")
    }
}

impl Fixture {
    fn new(path: &str) -> Self {
        let database = Arc::new(RecordDatabase::new(path.into()).unwrap());
        let clock = Arc::new(ManualClock::default());
        let store = RecordStore::with_clock(database.clone(), "pack".into(), clock.clone());
        Self {
            database,
            store,
            clock,
        }
    }

    fn now(&self) -> SystemTime {
        self.clock.now()
    }

    fn attempt(&self) -> Attempt {
        Attempt {
            id: Uuid::new_v4(),
            pack_id: self.store.pack_id(),
            subject: Subject::Reading,
            is_mock: false,
            title: "Tïtle “1”".into(),
            unit_ids: vec!["u".into()],
            started_at: self.now(),
            updated_at: self.now(),
            submitted_at: None,
            elapsed: 61.5,
            responses: [(3, "it’s".into()), (1, "\"茶\"".into())].into(),
            flagged: vec![2, 7],
            correct: 0,
            total: 40,
        }
    }

    fn save(&self, attempt: Attempt) -> Uuid {
        assert!(self.store.save_attempt(&attempt));
        attempt.id
    }

    fn essay(&self) -> Essay {
        Essay {
            id: Uuid::new_v4(),
            pack_id: self.store.pack_id(),
            unit_id: "w".into(),
            text: "One\ntwo".into(),
            started_at: self.now(),
            updated_at: self.now(),
            submitted_at: None,
            elapsed: 0.0,
            is_mock: false,
        }
    }

    fn annotate(&self, anchor: &str, start: Num, length: Num, note: Option<&str>) -> i64 {
        let range = TextSpan { start, length };
        let id = self.store.annotate(
            "unit".into(),
            anchor.into(),
            range,
            "The road was built by the council.".into(),
            note.map(Into::into),
        );
        id.unwrap()
    }

    fn annotations(&self) -> Vec<Annotation> {
        self.store.annotations("unit".into())
    }

    fn record_spelling(&self, unit: &str, item: &str, is_correct: bool) {
        assert!(
            self.store
                .record_spelling(unit.into(), item.into(), is_correct)
        );
    }
}

fn path_in(folder: &tempfile::TempDir, name: &str) -> String {
    folder.path().join(name).to_str().unwrap().into()
}

#[test]
fn attempts_are_read_back_unchanged() {
    let fixture = Fixture::default();
    let attempt = fixture.attempt();
    fixture.save(attempt.clone());
    assert_eq!([attempt.clone()].as_slice(), fixture.store.attempts());
    assert_eq!((false, None), (attempt.is_submitted(), attempt.band()));

    fixture.clock.advance(5.0);
    let submitted = Attempt {
        updated_at: fixture.now(),
        submitted_at: Some(fixture.now()),
        correct: 40,
        ..attempt
    };
    fixture.save(submitted.clone());
    assert_eq!([submitted.clone()].as_slice(), fixture.store.attempts());
    assert_eq!(Some(9.0), submitted.band());
    assert_eq!(
        Some(&submitted),
        fixture.store.attempt(submitted.id).as_ref()
    );
    assert!(fixture.store.delete_attempt(submitted.id));
    assert_eq!(None, fixture.store.attempt(submitted.id));
}

#[test]
fn only_an_unsubmitted_practice_of_the_unit_is_continued() {
    let fixture = Fixture::default();
    let attempt = || fixture.attempt();
    fixture.save(Attempt {
        is_mock: true,
        ..attempt()
    });
    fixture.save(Attempt {
        unit_ids: vec!["other".into()],
        ..attempt()
    });
    fixture.save(Attempt {
        submitted_at: Some(fixture.now()),
        ..attempt()
    });
    fixture.save(Attempt {
        unit_ids: vec!["u".into(), "v".into()],
        ..attempt()
    });
    let unfinished = || fixture.store.unfinished_practice("u".into());
    assert_eq!(None, unfinished());
    fixture.save(attempt());
    fixture.clock.advance(1.0);
    let second = fixture.save(attempt());
    assert_eq!(second, unfinished().unwrap().id);
}

#[test]
fn only_a_submitted_practice_of_the_unit_is_reviewed() {
    let fixture = Fixture::default();
    let start = fixture.now();
    let submitted = |seconds| Attempt {
        submitted_at: Some(start + Duration::from_secs(seconds)),
        ..fixture.attempt()
    };
    let reviewed = || fixture.store.submitted_practice("u".into());
    fixture.save(Attempt {
        is_mock: true,
        ..submitted(0)
    });
    fixture.save(Attempt {
        unit_ids: vec!["other".into()],
        ..submitted(0)
    });
    fixture.save(Attempt {
        unit_ids: vec!["u".into(), "v".into()],
        ..submitted(0)
    });
    fixture.save(fixture.attempt());
    assert_eq!(None, reviewed());
    fixture.save(submitted(0));
    let last = fixture.save(submitted(60));
    fixture.save(submitted(1));
    assert_eq!(last, reviewed().unwrap().id);
}

#[test]
fn mistakes_are_counted_and_mastered() {
    let fixture = Fixture::default();
    let store = &fixture.store;
    let group = group(
        "g",
        completion(),
        vec![question(1, &["tea"]), question(2, &["milk"])],
    );
    let unit = unit("u", vec![group]);
    let submit = |first: &str, second: &str| {
        fixture.clock.advance(60.0);
        let attempt = Attempt {
            responses: [(1, first.into()), (2, second.into())].into(),
            submitted_at: Some(fixture.now()),
            ..fixture.attempt()
        };
        let grade = grade(&unit.groups, &attempt.responses);
        assert!(store.submit(&attempt, [&unit], &grade));
    };

    submit("tea", "water");
    let mistake = store.mistakes().remove(0);
    assert_eq!(1, store.mistakes().len());
    assert_eq!(
        (2, 1, "water", false),
        (
            mistake.number,
            mistake.wrong_count,
            mistake.last_response.as_str(),
            mistake.is_mastered()
        )
    );
    assert_eq!(
        (fixture.now(), "u", Subject::Reading),
        (
            mistake.last_wrong_at,
            mistake.unit_id.as_str(),
            mistake.subject
        )
    );
    assert_eq!(1, store.open_mistake_count());

    submit("tea", "milk");
    assert_eq!(
        [true].as_slice(),
        store
            .mistakes()
            .iter()
            .map(Mistake::is_mastered)
            .collect::<Vec<_>>()
    );
    assert_eq!(0, store.open_mistake_count());

    submit("", "wine");
    assert_eq!(2, store.open_mistake_count());
    let mistakes = store.mistakes();
    let mistake = mistakes.iter().find(|mistake| mistake.number == 2).unwrap();
    assert_eq!(
        (2, "wine", false),
        (
            mistake.wrong_count,
            mistake.last_response.as_str(),
            mistake.is_mastered()
        )
    );

    assert!(store.set_mastered(mistake.id, true));
    assert_eq!(1, store.open_mistake_count());
    assert!(store.set_mastered(mistake.id, false));
    assert_eq!(2, store.open_mistake_count());
    assert_eq!(3, store.attempts().len());
}

#[test]
fn highlights_merge_only_within_the_same_text() {
    let fixture = Fixture::default();
    fixture.annotate("q1/prompt", 4, 8, None);
    fixture.annotate("q2/prompt", 4, 8, None);
    let merged = fixture.annotate("q1/prompt", 9, 9, None);
    let annotations = fixture.annotations();
    assert_eq!(2, annotations.len());
    let merged = annotations
        .iter()
        .find(|annotation| annotation.id == merged)
        .unwrap();
    assert_eq!("road was built", merged.quote);
    // Next to each other, but without a common character.
    fixture.annotate("q1/prompt", 18, 3, None);
    assert_eq!(3, fixture.annotations().len());
    assert!(fixture.store.annotations("other".into()).is_empty());
}

#[test]
fn notes_replace_highlights_but_not_other_notes() {
    let fixture = Fixture::default();
    fixture.annotate("a", 0, 12, None);
    let first = fixture.annotate("a", 4, 4, Some("one"));
    let annotations = fixture.annotations();
    assert_eq!(1, annotations.len());
    assert_eq!(
        ("road", Some("one")),
        (
            annotations[0].quote.as_str(),
            annotations[0].note.as_deref()
        )
    );
    fixture.annotate("a", 4, 14, Some("two"));
    fixture.annotate("a", 0, 34, None);
    assert_eq!(3, fixture.annotations().len());

    assert!(fixture.store.update_note(first, Some("changed".into())));
    assert_eq!(Some("changed"), fixture.annotations()[0].note.as_deref());
    assert!(fixture.store.update_note(first, None));
    assert_eq!(None, fixture.annotations()[0].note);
    assert!(fixture.store.delete_annotation(first));
    assert_eq!(2, fixture.annotations().len());
}

#[test]
fn drafts_are_separate_from_mock_exams_and_old_versions() {
    let fixture = Fixture::default();
    let store = &fixture.store;
    let draft = || store.draft("w".into());
    let mock = Essay {
        is_mock: true,
        ..fixture.essay()
    };
    let old = Essay {
        submitted_at: Some(fixture.now()),
        ..fixture.essay()
    };
    assert!(store.save_essays(&[mock, old.clone()]));
    assert_eq!(None, draft());
    let first = fixture.essay();
    assert!(store.save_essays(std::slice::from_ref(&first)));
    let changed = Essay {
        text: "Three".into(),
        elapsed: 5.0,
        ..first
    };
    assert!(store.save_essays(std::slice::from_ref(&changed)));
    assert_eq!(Some(&changed), draft().as_ref());
    assert_eq!(Some(&changed), store.essay(changed.id).as_ref());
    assert!(store.delete_essays(&[changed.id]));
    assert_eq!(None, draft());
    assert_eq!(2, store.essays().len());
    assert!(store.essays().contains(&old) && old.is_submitted());
}

/// Nothing to do always works, even when the file is locked.
#[test]
fn nothing_is_written_without_essays() {
    let fixture = Fixture::default();
    fixture.database.close();
    assert!(fixture.store.save_essays(&[]) && fixture.store.delete_essays(&[]));
    assert!(!fixture.store.save_essays(&[fixture.essay()]));
}

#[test]
fn spelling_remembers_what_is_not_mastered() {
    let fixture = Fixture::default();
    fixture.record_spelling("s", "France", false);
    fixture.record_spelling("s", "France", false);
    fixture.record_spelling("s", "tea", true);
    fixture.record_spelling("t", "milk", false);
    let mistakes = fixture.store.spelling_mistakes();
    assert_eq!(
        ["France"].as_slice(),
        mistakes["s"].iter().collect::<Vec<_>>()
    );
    fixture.record_spelling("s", "France", true);
    assert_eq!(
        ["t"].as_slice(),
        fixture.store.spelling_mistakes().keys().collect::<Vec<_>>()
    );
    let expected = SpellingRecord {
        unit_id: "s".into(),
        item_id: "France".into(),
        attempts: 3,
        mistakes: 2,
        is_mastered: true,
    };
    assert!(fixture.store.spelling().contains(&expected));
}

#[test]
fn packs_do_not_see_each_other() {
    let fixture = Fixture::default();
    let other = RecordStore::new(fixture.database.clone(), "other".into());
    let id = fixture.save(fixture.attempt());
    assert!(fixture.store.save_essays(&[fixture.essay()]));
    fixture.record_spelling("s", "France", false);
    fixture.annotate("a", 0, 3, Some("note"));
    assert!(other.attempts().is_empty() && other.attempt(id).is_none());
    assert!(other.essays().is_empty() && other.draft("w".into()).is_none());
    assert_eq!(other.essay(fixture.store.essays()[0].id), None);
    assert!(other.spelling_mistakes().is_empty());
    assert!(other.annotations("unit".into()).is_empty());
}

#[test]
fn every_kind_of_record_has_its_own_revision() {
    let fixture = Fixture::default();
    let store = &fixture.store;
    let other = RecordStore::new(fixture.database.clone(), "other".into());
    let mut expected = RecordRevisions::default();
    assert_eq!(expected, store.revisions());
    let attempt = fixture.attempt();
    fixture.save(attempt.clone());
    expected.attempts = 1;
    assert_eq!(expected, store.revisions());
    fixture.record_spelling("s", "France", false);
    expected.spelling = 1;
    let grade = grade([], &attempt.responses);
    assert!(store.submit(&attempt, [], &grade));
    (expected.attempts, expected.mistakes) = (2, 1);
    assert!(other.save_essays(&[fixture.essay()]));
    expected.essays = 1;
    fixture.annotate("a", 0, 3, None);
    expected.annotations = 1;
    assert_eq!(expected, store.revisions());
    store.attempts();
    assert_eq!(expected, other.revisions());
}

#[test]
fn failed_writes_are_reported() {
    let folder = tempfile::tempdir().unwrap();
    let fixture = Fixture::new(&path_in(&folder, "Records.sqlite"));
    fixture.database.execute("DROP TABLE attempts");
    let before = fixture.store.revisions();
    assert_eq!(None, fixture.database.last_failure());
    assert!(!fixture.store.save_attempt(&fixture.attempt()));
    assert_eq!(
        RecordRevisions {
            failures: 1,
            ..before
        },
        fixture.store.revisions(),
        "nothing was saved"
    );
    let message = fixture.database.last_failure().unwrap();
    assert!(
        message.starts_with("Can’t save your records: no such table"),
        "{message}"
    );
    with_language(Language::Chinese, || {
        fixture.store.save_attempt(&fixture.attempt())
    });
    assert_eq!(2, fixture.store.revisions().failures);
    assert!(
        !fixture
            .database
            .last_failure()
            .unwrap()
            .starts_with("Can’t")
    );
}

/// The question pack stays usable when a part of the file is damaged.
#[test]
fn unreadable_records_appear_empty() {
    let folder = tempfile::tempdir().unwrap();
    let path = path_in(&folder, "Records.sqlite");
    {
        let fixture = Fixture::new(&path);
        for _ in 0..500 {
            fixture.save(fixture.attempt());
        }
    }
    let mut data = fs::read(&path).unwrap();
    // The first page has the structure. Everything else is overwritten.
    data[4096..].fill(0xAB);
    fs::write(&path, data).unwrap();
    let damaged = Fixture::new(&path);
    assert!(damaged.store.attempts().is_empty());
    assert_eq!(None, damaged.store.unfinished_practice("u".into()));
    assert_eq!(0, damaged.store.open_mistake_count());
    assert_eq!(1, damaged.store.revisions().failures, "once is enough");
    let message = damaged.database.last_failure().unwrap();
    assert!(
        message.starts_with("Can’t read your records: "),
        "{message}"
    );
}

/// An attempt with an unreadable field still counts, and a file that something else has written must not end the app.
#[test]
fn strange_rows_do_no_harm() {
    let fixture = Fixture::default();
    let id = fixture.save(fixture.attempt());
    let change = |values: &str| {
        fixture
            .database
            .execute(&format!("UPDATE attempts SET {values}"))
    };
    change(
        "responses = '{\"1\":', flagged = '[3000000000]', unit_ids = 'null', subject = 'Speaking', started_at = 9223372036854775807",
    );
    let attempt = fixture.store.attempt(id).unwrap();
    assert!(
        attempt.responses.is_empty() && attempt.flagged.is_empty() && attempt.unit_ids.is_empty()
    );
    assert_eq!(Subject::Reading, attempt.subject);
    assert_eq!(0, fixture.store.revisions().failures);
    change("correct = 3000000000");
    assert!(fixture.store.attempts().is_empty());
    change("correct = 1, id = 'x'");
    assert!(fixture.store.attempts().is_empty());
    assert_eq!(1, fixture.store.revisions().failures);
}

/// The window stands still while it waits, so it must not wait long.
#[test]
fn locked_file_is_reported_soon() {
    let folder = tempfile::tempdir().unwrap();
    let path = path_in(&folder, "Records.sqlite");
    let fixture = Fixture::new(&path);
    let mut other = Connection::open(&path).unwrap();
    let _transaction = other
        .transaction_with_behavior(TransactionBehavior::Immediate)
        .unwrap();
    let start = Instant::now();
    assert!(!fixture.store.save_attempt(&fixture.attempt()));
    assert!(start.elapsed() < Duration::from_secs(5));
    assert_eq!(1, fixture.store.revisions().failures);
}

#[test]
fn records_survive_a_restart() {
    let folder = tempfile::tempdir().unwrap();
    let path = path_in(&folder, "new folder/Records.sqlite");
    for count in 1..=3 {
        let fixture = Fixture::new(&path);
        fixture.record_spelling("s", "France", true);
        assert_eq!(count, fixture.store.spelling()[0].attempts);
        fixture.database.close();
        assert!(fixture.store.spelling().is_empty());
        assert!(
            !fixture
                .store
                .record_spelling("s".into(), "France".into(), true)
        );
        // Nothing keeps the file open, which would prevent an uninstaller from deleting it.
        assert_eq!(
            ["Records.sqlite"].as_slice(),
            crate::testing::file_names(&folder.path().join("new folder"))
        );
        fs::rename(&path, format!("{path}.moved")).unwrap();
        fs::rename(format!("{path}.moved"), &path).unwrap();
    }
}

#[test]
fn file_of_a_newer_version_is_left_alone() {
    let folder = tempfile::tempdir().unwrap();
    let path = path_in(&folder, "Records.sqlite");
    Fixture::new(&path)
        .database
        .execute("PRAGMA user_version = 99");
    let before = fs::read(&path).unwrap();
    let error = RecordDatabase::new(path.clone()).unwrap_err();
    assert_eq!(RecordError::NewerVersion, error);
    assert!(
        error
            .to_string()
            .starts_with("They were saved by a newer version")
    );
    assert_eq!(before, fs::read(&path).unwrap());
}

#[test]
fn damaged_file_is_left_alone() {
    let folder = tempfile::tempdir().unwrap();
    let path = path_in(&folder, "Records.sqlite");
    let data = media(1, 10_000);
    fs::write(&path, &data).unwrap();
    let error = RecordDatabase::new(path.clone()).unwrap_err();
    assert!(matches!(error, RecordError::Database(_)), "{error:?}");
    assert_eq!(data, fs::read(&path).unwrap());
    // A folder in the place of the file, and a file in the place of the folder.
    let folder_path = folder.path().to_str().unwrap().to_string();
    assert!(RecordDatabase::new(folder_path).is_err());
    let error = RecordDatabase::new(format!("{path}/Records.sqlite")).unwrap_err();
    assert!(matches!(error, RecordError::Io(_)), "{error:?}");
}

/// A file that version 1.0.0 of the Windows app has written.
const FIRST_VERSION: &[u8] = include_bytes!("../../tests/vectors/records-1.0.0.sqlite");

#[test]
fn records_of_the_first_version_are_read_and_continued() {
    let folder = tempfile::tempdir().unwrap();
    let path = path_in(&folder, "Records.sqlite");
    fs::write(&path, FIRST_VERSION).unwrap();
    let fixture = Fixture::new(&path);
    let store = &fixture.store;
    let start = fixture.now();
    let after = |milliseconds| start + Duration::from_millis(milliseconds);

    let attempts = store.attempts();
    let mock = Attempt {
        id: uuid!("6f1d6f4e-3c1b-4a35-9d2a-0b1f5c1e7a02"),
        pack_id: "pack".into(),
        subject: Subject::Reading,
        is_mock: true,
        title: "Reading Mock Exam".into(),
        unit_ids: vec!["r1".into(), "r2".into(), "r3".into()],
        started_at: start,
        updated_at: after(3_600_000),
        submitted_at: Some(after(3_600_000)),
        elapsed: 3599.75,
        responses: [(1, "TRUE".into()), (2, "".into())].into(),
        flagged: vec![],
        correct: 31,
        total: 40,
    };
    let practice = Attempt {
        id: uuid!("6f1d6f4e-3c1b-4a35-9d2a-0b1f5c1e7a01"),
        subject: Subject::Listening,
        is_mock: false,
        title: "Buying “tea” & coffee".into(),
        unit_ids: vec!["l1".into()],
        updated_at: after(60_123),
        submitted_at: None,
        elapsed: 60.5,
        responses: [
            (3, "it’s".into()),
            (1, "\"茶\" ☕️".into()),
            (2, "a < b".into()),
        ]
        .into(),
        flagged: vec![2, 7],
        correct: 0,
        total: 10,
        ..mock.clone()
    };
    assert_eq!(attempts, [mock, practice.clone()]);
    assert_eq!(
        store.unfinished_practice("l1".into()),
        Some(practice.clone())
    );

    let mistakes: Vec<_> = store
        .mistakes()
        .iter()
        .map(|mistake| (mistake.number, mistake.wrong_count, mistake.mastered_at))
        .collect();
    assert_eq!(mistakes, [(2, 1, None), (3, 1, Some(after(3_700_000)))]);
    let annotations = store.annotations("r1".into());
    let annotations: Vec<_> = annotations
        .iter()
        .map(|annotation| {
            (
                annotation.anchor.as_str(),
                annotation.range,
                annotation.quote.as_str(),
                annotation.note.as_deref(),
            )
        })
        .collect();
    let expected = [
        (
            "paragraph/2",
            TextSpan::new(0, 16),
            "Name: ____ Cost: £____",
            None,
        ),
        ("title", TextSpan::new(24, 3), " 😀", Some("“Why?” 茶")),
    ];
    assert_eq!(annotations, expected);
    let essays: Vec<_> = store
        .essays()
        .iter()
        .map(|essay| (essay.is_mock, essay.is_submitted(), essay.elapsed))
        .collect();
    assert_eq!(
        essays,
        [
            (true, false, 12.25),
            (false, false, 12.25),
            (false, true, 12.25)
        ]
    );
    assert_eq!(
        store.draft("w1".into()).unwrap().text,
        "The chart shows\nhow much tea people drink."
    );
    let words: Vec<_> = store
        .spelling()
        .iter()
        .map(|word| {
            (
                word.item_id.clone(),
                word.attempts,
                word.mistakes,
                word.is_mastered,
            )
        })
        .collect();
    assert_eq!(
        words,
        [("France".into(), 1, 1, false), ("café".into(), 2, 1, true)]
    );

    let changed = Attempt {
        updated_at: after(5_000_000),
        ..practice
    };
    fixture.save(changed.clone());
    fixture.record_spelling("s1", "France", true);
    assert_eq!(store.attempts()[0], changed);
    assert_eq!(store.spelling()[0].attempts, 2);
    assert_eq!(store.revisions().failures, 0);
}

/// Otherwise the Windows app before this one could not open the file any more.
#[test]
fn new_files_look_like_those_of_the_first_version() {
    let folder = tempfile::tempdir().unwrap();
    let path = path_in(&folder, "Records.sqlite");
    fs::write(&path, FIRST_VERSION).unwrap();
    let schema = |fixture: &Fixture| {
        let sql = "SELECT type || name || tbl_name || coalesce(sql, '') FROM sqlite_schema ORDER BY rootpage";
        let mut schema = fixture
            .database
            .read(sql, [], |row| row.get::<_, String>(0));
        let version = fixture
            .database
            .read("PRAGMA user_version", [], |row| row.get::<_, i64>(0));
        schema.push(format!("version {}", version[0]));
        schema
    };
    let (old, new) = (Fixture::new(&path), Fixture::default());
    assert!(schema(&old).len() > 8);
    assert_eq!(schema(&old), schema(&new));
}

#[test]
fn several_threads_can_write() {
    let fixture = Fixture::default();
    std::thread::scope(|scope| {
        for _ in 0..4 {
            scope.spawn(|| {
                for _ in 0..50 {
                    fixture.record_spelling("s", "France", false);
                }
            });
        }
    });
    assert_eq!(fixture.store.spelling()[0].attempts, 200);
    assert_eq!(fixture.store.revisions().spelling, 200);
}

/// Times are rounded down to milliseconds, on both sides of 1970. Windows counts in steps of 100 nanoseconds.
#[test]
fn times_are_stored_in_milliseconds() {
    let store = Fixture::default();
    let epoch = SystemTime::UNIX_EPOCH;
    for (time, expected) in [
        (
            epoch + Duration::from_nanos(1_999_999),
            epoch + Duration::from_millis(1),
        ),
        (
            epoch - Duration::from_micros(1),
            epoch - Duration::from_millis(1),
        ),
        (
            epoch - Duration::from_millis(2),
            epoch - Duration::from_millis(2),
        ),
    ] {
        let id = store.save(Attempt {
            started_at: time,
            ..store.attempt()
        });
        assert_eq!(expected, store.store.attempt(id).unwrap().started_at);
    }
}

mod import;
