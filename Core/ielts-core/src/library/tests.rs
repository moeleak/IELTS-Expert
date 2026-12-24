//! What the lists show after somebody has practised.

use std::collections::HashSet;
use std::sync::Arc;

use tempfile::TempDir;
use uuid::Uuid;

use super::*;
use crate::Num;
use crate::format::PackReader;
use crate::grading::grade;
use crate::model::Subject;
use crate::navigation::{Activity, SidebarSection};
use crate::practice::{Clock, ManualClock};
use crate::storage::{Attempt, Essay, RecordDatabase, RecordStore};
use crate::testing::{PACK_ID, write_practice_pack};

struct Fixture {
    _directory: TempDir,
    content: Arc<LibraryContent>,
    store: RecordStore,
    clock: Arc<ManualClock>,
}

impl Fixture {
    async fn new() -> Self {
        let directory = tempfile::tempdir().unwrap();
        let file = directory.path().join("a.ieltspack");
        write_practice_pack(&file, PACK_ID, "1");
        let reader = PackReader::open_file(file).await.unwrap();
        let content = LibraryContent::open(reader).await.unwrap();
        let clock = Arc::new(ManualClock::default());
        let database = Arc::new(RecordDatabase::new(":memory:".into()).unwrap());
        Self {
            _directory: directory,
            store: RecordStore::with_clock(database, content.pack_id(), clock.clone()),
            content,
            clock,
        }
    }

    fn rows(&self, section: SidebarSection) -> LibraryRows {
        let downloaded = HashSet::from(["r2".into()]);
        LibraryRows::read(section, &self.content, &self.store, &downloaded)
    }

    fn status(&self, section: SidebarSection) -> String {
        let rows = self.rows(section).rows().into_iter();
        let status = rows.map(|row| format!("{}:{:?}{}", row.id, row.status, row.result));
        status.collect::<Vec<_>>().join(" ")
    }

    /// A new attempt a second after the last one.
    fn attempt(&self, units: &[&str]) -> Attempt {
        self.clock.advance(1.0);
        let unit = self.content.exam_summary(units[0]).unwrap();
        Attempt {
            id: Uuid::new_v4(),
            pack_id: self.content.pack_id(),
            subject: unit.subject,
            is_mock: units.len() > 1,
            title: unit.title.clone(),
            unit_ids: units.iter().copied().map(String::from).collect(),
            started_at: self.clock.now(),
            updated_at: self.clock.now(),
            submitted_at: None,
            elapsed: 60.0,
            responses: [(1, "tea".into())].into(),
            flagged: vec![],
            correct: 0,
            total: 2 * units.len() as Num,
        }
    }

    async fn submit(&self, attempt: Attempt) -> Attempt {
        let unit = self.content.reader().exam(&attempt.unit_ids[0]).await;
        let unit = unit.unwrap();
        let grade = grade(&unit.groups, &attempt.responses);
        let attempt = Attempt {
            submitted_at: Some(self.clock.now()),
            correct: grade.correct(),
            total: grade.total(),
            ..attempt
        };
        assert!(self.store.submit(&attempt, [&unit], &grade));
        attempt
    }

    fn essay(&self, text: &str, is_submitted: bool) -> Essay {
        self.clock.advance(1.0);
        let essay = Essay {
            id: Uuid::new_v4(),
            pack_id: self.content.pack_id(),
            unit_id: "w1".into(),
            text: text.into(),
            started_at: self.clock.now(),
            updated_at: self.clock.now(),
            submitted_at: is_submitted.then(|| self.clock.now()),
            elapsed: 30.0,
            is_mock: false,
        };
        assert!(self.store.save_essays(std::slice::from_ref(&essay)));
        essay
    }

    fn history(&self) -> Vec<HistoryRow> {
        history_rows(&self.content, &self.store)
    }
}

#[tokio::test]
async fn the_status_comes_from_the_records() {
    let fixture = Fixture::new().await;
    let status = |section| fixture.status(section);
    assert_eq!(status(SidebarSection::Reading), "r1:New r2:New");
    assert_eq!(status(SidebarSection::Intensive), "l1:New l2:New");
    let reading = fixture.rows(SidebarSection::Reading);
    let downloaded: Vec<_> = reading.rows().iter().map(|row| row.is_downloaded).collect();
    assert_eq!(downloaded, [false, true]);
    let filter = LibraryFilter {
        album: Some("a1".into()),
        ..LibraryFilter::default()
    };
    assert_eq!(reading.arranged(&filter, LibraryOrder::default()), [1]);
    assert!(reading.choices().albums.is_empty(), "one is no choice");
    assert_eq!(reading.choices().parts[1].title, "Passage 2");

    let attempt = fixture.attempt(&["r1"]);
    fixture.store.save_attempt(&attempt);
    assert_eq!(status(SidebarSection::Reading), "r1:InProgress r2:New");
    fixture.submit(attempt).await;
    // Mock exams don't count, and the latest attempt decides.
    fixture.store.save_attempt(&fixture.attempt(&["r1", "r2"]));
    assert_eq!(status(SidebarSection::Reading), "r1:Done1/2 r2:New");

    fixture.essay("Text", true);
    assert_eq!(status(SidebarSection::Writing), "w1:Done w2:New");
    let draft = fixture.essay("Text", false);
    assert_eq!(status(SidebarSection::Writing), "w1:InProgress w2:New");
    fixture.essay("An older version", true);
    assert_eq!(status(SidebarSection::Writing), "w1:InProgress w2:New");
    fixture.store.delete_essays(&[draft.id]);
    assert_eq!(status(SidebarSection::Writing), "w1:Done w2:New");

    let spell = |word: &str, is_correct| {
        let store = &fixture.store;
        assert!(store.record_spelling("s1".into(), word.into(), is_correct));
        let rows = fixture.rows(SidebarSection::Spelling);
        (
            status(SidebarSection::Spelling),
            rows.has_misspelled_words(),
        )
    };
    assert_eq!(spell("France", false), ("s1:InProgress0/2".into(), true));
    assert_eq!(spell("France", true), ("s1:InProgress1/2".into(), false));
    assert_eq!(spell("director", true), ("s1:Done2/2".into(), false));
    assert_eq!(status(SidebarSection::Recall), "c1:New");
    let recall = &fixture.rows(SidebarSection::Recall).rows()[0];
    assert_eq!((recall.kinds_label.as_str(), recall.count), ("Reading", 3));
}

#[tokio::test]
async fn the_history_has_attempts_and_essays() {
    let fixture = Fixture::new().await;
    assert!(fixture.history().is_empty());
    let submitted = fixture.submit(fixture.attempt(&["r1"])).await;
    let mock = fixture.attempt(&["r1", "r2"]);
    fixture.store.save_attempt(&mock);
    let essay = fixture.essay("Text", true);
    let draft = fixture.essay("Two words", false);

    let history = fixture.history();
    let ids = [draft.id, essay.id, mock.id, submitted.id];
    assert!(history.iter().map(|row| row.id).eq(ids), "the newest first");
    let column = |of: fn(&HistoryRow) -> &str| history.iter().map(of).collect::<Vec<_>>();
    assert_eq!(
        column(|row| &row.result),
        ["Draft", "1 word", "Not submitted", "1 / 2"]
    );
    let task = "Task 1: A chart";
    assert_eq!(
        column(|row| &row.title),
        [task, task, "Unit r1 · Unit r2", "Unit r1"]
    );
    assert_eq!(
        column(|row| &row.kind),
        ["Writing", "Writing", "Reading Mock Exam", "Reading"]
    );
    let activities = [
        Some(Activity::Writing {
            unit_id: "w1".into(),
        }),
        None,
        Some(Activity::Resume {
            attempt_id: mock.id,
        }),
        Some(Activity::Resume {
            attempt_id: submitted.id,
        }),
    ];
    assert!(
        history
            .iter()
            .map(|row| row.activity.clone())
            .eq(activities)
    );
    assert!(
        history
            .iter()
            .map(|row| row.is_essay)
            .eq([true, true, false, false])
    );
    assert_eq!(history[3].date, submitted.submitted_at.unwrap());
    assert_eq!((history[0].elapsed, history[3].elapsed), (30.0, 60.0));
}

#[tokio::test]
async fn the_history_outlives_the_content_of_a_pack() {
    let fixture = Fixture::new().await;
    let attempt = Attempt {
        unit_ids: vec!["r1".into(), "gone".into()],
        ..fixture.attempt(&["r1", "r2"])
    };
    fixture.store.save_attempt(&attempt);
    let essay = Essay {
        id: Uuid::new_v4(),
        unit_id: "gone".into(),
        is_mock: true,
        ..fixture.essay("", false)
    };
    fixture.store.save_essays(std::slice::from_ref(&essay));
    let history = fixture.history();
    let row = |id| history.iter().find(|row| row.id == id).unwrap();
    assert_eq!(row(attempt.id).title, "Unit r1");
    assert_eq!(row(essay.id).title, "Writing");
    // A mock exam can't go on, not even after a crash.
    assert_eq!(row(essay.id).activity, None);
}

#[tokio::test]
async fn a_whole_mock_exam_has_a_band() {
    let fixture = Fixture::new().await;
    let submitted = |is_mock, correct| {
        let attempt = Attempt {
            is_mock,
            submitted_at: Some(fixture.clock.now()),
            correct,
            total: 40,
            ..fixture.attempt(&["r1"])
        };
        fixture.store.save_attempt(&attempt);
        fixture.history()[0].band.clone()
    };
    assert_eq!(submitted(true, 30), "7.0");
    let short = Attempt {
        submitted_at: Some(fixture.clock.now()),
        ..fixture.attempt(&["r1"])
    };
    fixture.store.save_attempt(&short);
    assert_eq!(fixture.history()[0].band, "");
}

#[tokio::test]
async fn mistakes_are_grouped_by_unit() {
    let fixture = Fixture::new().await;
    for unit in ["r2", "l1"] {
        fixture.clock.advance(10.0);
        let attempt = Attempt {
            responses: Default::default(),
            ..fixture.attempt(&[unit])
        };
        fixture.submit(attempt).await;
    }
    let groups = |subject, includes_mastered| {
        let groups = mistake_groups(&fixture.content, &fixture.store, subject, includes_mastered);
        let groups = groups.into_iter().map(|group| {
            let numbers = group.mistakes.iter();
            let numbers: Vec<_> = numbers.map(|mistake| mistake.number.to_string()).collect();
            format!("{}:{}", group.unit.id, numbers.join(","))
        });
        groups.collect::<Vec<_>>().join(" ")
    };
    assert_eq!(groups(None, false), "l1:1,2 r2:3,4");
    assert_eq!(groups(Some(Subject::Reading), false), "r2:3,4");
    let mistakes = fixture.store.mistakes();
    let third = mistakes.iter().find(|mistake| mistake.number == 3).unwrap();
    fixture.store.set_mastered(third.id, true);
    assert_eq!(groups(None, false), "l1:1,2 r2:4");
    assert_eq!(groups(None, true), "l1:1,2 r2:3,4");
}
