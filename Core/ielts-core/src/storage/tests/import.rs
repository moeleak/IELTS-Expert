use super::*;

/// When the old file was changed for the last time. The tests that read it once don't look at it.
const CHANGED: SystemTime = SystemTime::UNIX_EPOCH;

fn mistake(
    unit_id: &str,
    number: Num,
    wrong_count: Num,
    last_wrong_at: SystemTime,
) -> ImportedMistake {
    ImportedMistake {
        pack_id: "pack".into(),
        unit_id: unit_id.into(),
        number,
        subject: Subject::Listening,
        wrong_count,
        last_wrong_at,
        mastered_at: None,
        last_response: "old".into(),
    }
}

fn spelling(
    item_id: &str,
    attempts: Num,
    mistakes: Num,
    is_mastered: bool,
    updated_at: SystemTime,
) -> ImportedSpelling {
    ImportedSpelling {
        pack_id: "pack".into(),
        unit_id: "s".into(),
        item_id: item_id.into(),
        attempts,
        mistakes,
        is_mastered,
        updated_at,
    }
}

fn highlight(start: Num, note: Option<&str>, created_at: SystemTime) -> ImportedAnnotation {
    ImportedAnnotation {
        pack_id: "pack".into(),
        unit_id: "unit".into(),
        anchor: Some("a".into()),
        paragraph: -1,
        range: TextSpan { start, length: 4 },
        note: note.map(Into::into),
        quote: Some("road".into()),
        created_at,
    }
}

/// Everything in the file, to compare it.
fn dump(database: &RecordDatabase) -> Vec<String> {
    let tables = [
        "attempts",
        "mistakes",
        "annotations",
        "essays",
        "spelling",
        "sqlite_schema",
    ];
    let rows = tables.into_iter().flat_map(|table| {
        database.read(&format!("SELECT * FROM {table}"), [], |row| {
            let columns = row.as_ref().column_count();
            let values: Vec<_> = (0..columns)
                .map(|column| format!("{:?}", row.get_ref(column)))
                .collect();
            Ok(format!("{table}: {}", values.join(", ")))
        })
    });
    rows.collect()
}

#[test]
fn old_records_are_taken_over_once() {
    let fixture = Fixture::default();
    let store = &fixture.store;
    let time = fixture.now() - Duration::from_secs(1000);
    let attempt = Attempt {
        submitted_at: Some(time),
        correct: 12,
        ..fixture.attempt()
    };
    let other = Attempt {
        pack_id: "other".into(),
        ..fixture.attempt()
    };
    let essay = fixture.essay();
    let records = ImportedRecords {
        attempts: vec![attempt.clone(), other.clone()],
        mistakes: vec![mistake("u", 3, 2, time)],
        annotations: vec![highlight(4, Some("note"), time)],
        essays: vec![essay.clone()],
        spelling: vec![spelling("France", 5, 3, false, time)],
    };
    assert!(!fixture.database.has_imported(CHANGED));
    assert!(fixture.database.import_records(&records, CHANGED));
    assert!(fixture.database.has_imported(CHANGED));

    assert_eq!([attempt].as_slice(), store.attempts());
    let other_store = RecordStore::new(fixture.database.clone(), "other".into());
    assert_eq!([other].as_slice(), other_store.attempts());
    assert_eq!([essay].as_slice(), store.essays());
    let mistakes = store.mistakes();
    assert_eq!(1, mistakes.len());
    assert_eq!(
        (3, 2, "old"),
        (
            mistakes[0].number,
            mistakes[0].wrong_count,
            mistakes[0].last_response.as_str()
        )
    );
    assert_eq!(
        (time, Subject::Listening, false),
        (
            mistakes[0].last_wrong_at,
            mistakes[0].subject,
            mistakes[0].is_mastered()
        )
    );
    let annotations = fixture.annotations();
    assert_eq!(1, annotations.len());
    assert_eq!(
        ("a", "road", Some("note"), time),
        (
            annotations[0].anchor.as_str(),
            annotations[0].quote.as_str(),
            annotations[0].note.as_deref(),
            annotations[0].created_at
        )
    );
    let words = store.spelling();
    assert_eq!(
        (5, 3, false),
        (words[0].attempts, words[0].mistakes, words[0].is_mastered)
    );
    let revisions = RecordRevisions {
        attempts: 1,
        mistakes: 1,
        annotations: 1,
        essays: 1,
        spelling: 1,
        failures: 0,
    };
    assert_eq!(revisions, store.revisions());

    // The user goes on, and the app tries it again.
    store.delete_annotation(annotations[0].id);
    fixture.record_spelling("s", "France", true);
    let before = dump(&fixture.database);
    assert!(fixture.database.import_records(&records, CHANGED));
    assert_eq!(before, dump(&fixture.database));
    assert_eq!(
        (2, 2),
        (store.revisions().annotations, store.revisions().spelling)
    );
}

#[test]
fn annotations_from_first_version_are_kept() {
    let fixture = Fixture::default();
    let old = ImportedAnnotation {
        anchor: None,
        paragraph: 2,
        quote: None,
        range: TextSpan {
            start: 4,
            length: 6,
        },
        ..highlight(0, Some("Old note"), fixture.now())
    };
    assert!(fixture.database.import_records(
        &ImportedRecords {
            annotations: vec![old],
            ..Default::default()
        },
        CHANGED
    ));
    let annotations = fixture.annotations();
    assert_eq!(1, annotations.len());
    let annotation = &annotations[0];
    assert_eq!(
        (Some("Old note"), "paragraph/2", ""),
        (
            annotation.note.as_deref(),
            annotation.anchor.as_str(),
            annotation.quote.as_str()
        )
    );
    assert_eq!(
        TextSpan {
            start: 4,
            length: 6
        },
        annotation.range
    );
}

/// The old file may have been unreadable at first, so that the user has already made new records.
#[test]
fn new_records_are_kept_beside_old_ones() {
    let fixture = Fixture::default();
    let store = &fixture.store;
    let old = fixture.now();
    let old_attempt = fixture.attempt();
    let old_draft = fixture.essay();
    fixture.clock.advance(100.0);
    let new = fixture.now();
    let known = Attempt {
        elapsed: 5.0,
        ..fixture.attempt()
    };
    fixture.save(known.clone());
    let new_draft = fixture.essay();
    assert!(store.save_essays(std::slice::from_ref(&new_draft)));
    fixture.annotate("a", 4, 4, None);
    fixture.annotate("a", 20, 4, Some("new"));
    fixture.record_spelling("s", "France", true);
    fixture.record_spelling("s", "tea", false);
    let group = group(
        "g",
        QuestionBody::MultiChoice {
            stem: vec![],
            options: vec![],
        },
        vec![question(1, &[]), question(2, &[])],
    );
    let unit = unit("u", vec![group]);
    assert!(store.submit(
        &known,
        [&unit],
        &crate::grading::UnitGrade {
            results: Default::default()
        }
    ));

    fixture.clock.advance(100.0);
    let later = fixture.now();
    let records = ImportedRecords {
        attempts: vec![
            old_attempt.clone(),
            Attempt {
                elapsed: 1.0,
                ..known.clone()
            },
        ],
        mistakes: vec![
            ImportedMistake {
                mastered_at: Some(old),
                ..mistake("u", 1, 2, old)
            },
            ImportedMistake {
                mastered_at: Some(later),
                ..mistake("u", 2, 3, later)
            },
            mistake("v", 1, 1, old),
        ],
        annotations: vec![
            highlight(4, None, old),
            highlight(4, Some("old"), old),
            highlight(20, None, old),
            highlight(20, Some("new"), old),
        ],
        essays: vec![
            old_draft.clone(),
            Essay {
                text: "Old".into(),
                ..new_draft.clone()
            },
        ],
        spelling: vec![
            spelling("France", 5, 3, false, old),
            spelling("tea", 1, 0, true, later),
            spelling("milk", 1, 1, false, old),
        ],
    };
    assert!(fixture.database.import_records(&records, CHANGED));

    assert_eq!([known, old_attempt].as_slice(), store.attempts());
    assert_eq!([new_draft.clone(), old_draft].as_slice(), store.essays());
    assert_eq!(
        Some(new_draft),
        store.draft("w".into()),
        "the user goes on with the draft that was changed last"
    );

    let mut mistakes = store.mistakes();
    mistakes.sort_by_key(|mistake| (mistake.unit_id.clone(), mistake.number));
    let results: Vec<_> = mistakes
        .iter()
        .map(|mistake| {
            (
                mistake.unit_id.as_str(),
                mistake.number,
                mistake.wrong_count,
                mistake.last_wrong_at,
                mistake.mastered_at,
                mistake.last_response.as_str(),
            )
        })
        .collect();
    let expected = [
        ("u", 1, 3, new, None, "\"茶\""),
        ("u", 2, 4, later, Some(later), "old"),
        ("v", 1, 1, old, None, "old"),
    ];
    assert_eq!(expected.as_slice(), results);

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
    let expected = [
        ("France".into(), 6, 3, true),
        ("milk".into(), 1, 1, false),
        ("tea".into(), 2, 1, true),
    ];
    assert_eq!(expected.as_slice(), words);

    let mut annotations: Vec<_> = fixture
        .annotations()
        .iter()
        .map(|annotation| (annotation.range.start, annotation.note.clone()))
        .collect();
    annotations.sort();
    let note = |text: &str| Some(text.to_string());
    assert_eq!(
        [(4, None), (4, note("old")), (20, None), (20, note("new"))].as_slice(),
        annotations
    );
}

/// Either everything is taken over, or it can be tried again.
#[test]
fn a_failed_import_leaves_nothing_behind() {
    let fixture = Fixture::default();
    fixture.save(fixture.attempt());
    let before = dump(&fixture.database);
    let records = ImportedRecords {
        attempts: vec![fixture.attempt()],
        spelling: vec![spelling("France", 5, 3, false, fixture.now())],
        ..Default::default()
    };
    fixture
        .database
        .execute("ALTER TABLE spelling RENAME TO away");
    assert!(!fixture.database.import_records(&records, CHANGED));
    fixture
        .database
        .execute("ALTER TABLE away RENAME TO spelling");
    assert_eq!(1, fixture.store.revisions().failures);
    assert_eq!(1, fixture.store.attempts().len());
    assert!(!fixture.database.has_imported(CHANGED));
    let schema = |dump: &[String]| dump.iter().filter(|row| row.contains("imports")).count();
    assert_eq!((0, 0), (schema(&before), schema(&dump(&fixture.database))));
    assert!(fixture.database.import_records(&records, CHANGED));
    assert_eq!(2, fixture.store.attempts().len());
}

#[test]
fn an_import_is_remembered_after_a_restart() {
    let folder = tempfile::tempdir().unwrap();
    let path = path_in(&folder, "Records.sqlite");
    let first = Fixture::new(&path);
    assert!(
        first
            .database
            .import_records(&ImportedRecords::default(), CHANGED)
    );
    first.database.close();
    assert!(
        !first.database.has_imported(CHANGED)
            && !first
                .database
                .import_records(&ImportedRecords::default(), CHANGED)
    );
    let second = Fixture::new(&path);
    assert!(second.database.has_imported(CHANGED));
    assert!(second.database.import_records(
        &ImportedRecords {
            attempts: vec![second.attempt()],
            ..Default::default()
        },
        CHANGED
    ));
    assert!(second.store.attempts().is_empty());
}

/// The user goes back to the old version for a while, which goes on with its own file.
#[test]
fn what_the_old_version_adds_later_is_taken_over_too() {
    let fixture = Fixture::default();
    let (database, store) = (&fixture.database, &fixture.store);
    let old = fixture.now();
    let [continued, deleted, finished] = [1.0, 2.0, 3.0].map(|elapsed| Attempt {
        elapsed,
        ..fixture.attempt()
    });
    let draft = fixture.essay();
    let mut records = ImportedRecords {
        attempts: vec![continued.clone(), deleted.clone(), finished.clone()],
        mistakes: vec![mistake("u", 1, 2, old), mistake("u", 2, 1, old)],
        annotations: vec![highlight(4, Some("deleted"), old)],
        essays: vec![draft.clone()],
        spelling: vec![
            spelling("France", 5, 3, false, old),
            spelling("tea", 1, 1, false, old),
        ],
    };
    assert!(database.import_records(&records, old));

    // First with the new version, then with the old one.
    fixture.clock.advance(100.0);
    store.delete_attempt(deleted.id);
    store.delete_annotation(fixture.annotations()[0].id);
    fixture.record_spelling("s", "tea", true);
    let finished = Attempt {
        submitted_at: Some(fixture.now()),
        updated_at: fixture.now(),
        ..finished
    };
    fixture.save(finished.clone());
    fixture.clock.advance(100.0);
    let later = fixture.now();
    records.attempts[0].elapsed = 50.0;
    records.attempts[0].updated_at = later;
    let added = fixture.attempt();
    records.attempts.push(added.clone());
    records.mistakes[0].wrong_count = 3;
    records.mistakes[0].last_wrong_at = later;
    records.mistakes[1].mastered_at = Some(later);
    records.annotations.push(highlight(20, None, later));
    records.essays[0].text = "Longer".into();
    records.essays[0].updated_at = later;
    records.spelling[0] = spelling("France", 6, 3, true, later);
    assert!(!database.has_imported(later));
    assert!(database.import_records(&records, later));
    assert!(database.has_imported(later) && database.has_imported(old));

    let mut attempts = store.attempts();
    attempts.sort_by(|a, b| a.elapsed.total_cmp(&b.elapsed));
    let continued = Attempt {
        elapsed: 50.0,
        updated_at: later,
        ..continued
    };
    assert_eq!([finished, continued, added].as_slice(), attempts);
    assert_eq!("Longer", store.draft("w".into()).unwrap().text);
    assert_eq!(1, store.essays().len());
    let mut mistakes = store.mistakes();
    mistakes.sort_by_key(|mistake| mistake.number);
    let mistakes: Vec<_> = mistakes
        .iter()
        .map(|mistake| (mistake.wrong_count, mistake.mastered_at))
        .collect();
    assert_eq!([(3, None), (1, Some(later))].as_slice(), mistakes);
    let notes: Vec<_> = fixture
        .annotations()
        .into_iter()
        .map(|annotation| annotation.note)
        .collect();
    assert_eq!(vec![None], notes);
    let words: Vec<_> = store
        .spelling()
        .into_iter()
        .map(|word| (word.item_id, word.attempts, word.mistakes, word.is_mastered))
        .collect();
    let expected = [("France".into(), 6, 3, true), ("tea".into(), 2, 1, true)];
    assert_eq!(expected.as_slice(), words);

    let before = dump(database);
    fixture.clock.advance(100.0);
    assert!(database.import_records(&records, fixture.now()));
    let changed = dump(database)
        .into_iter()
        .filter(|row| !before.contains(row));
    assert_eq!(0, changed.count(), "it was only opened");
}
