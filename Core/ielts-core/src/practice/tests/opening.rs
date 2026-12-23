use std::collections::BTreeSet;

use uuid::Uuid;

use super::*;
use crate::testing::open_files;
use crate::{Cancellation, PackError};

#[tokio::test]
async fn what_is_missing_is_reported() {
    let fixture = Fixture::new().await;
    let context = || fixture.context.clone();
    let sounds = fixture.sounds();
    let missing = context().resume(Uuid::new_v4(), sounds.clone(), None).await;
    let error = missing.err().unwrap();
    assert_eq!(error, PackError::AttemptNotFound);
    assert_eq!(error.to_string(), "This attempt no longer exists.");
    let missing = context().practice("r9".into(), sounds.clone(), None).await;
    assert!(matches!(
        missing.err().unwrap(),
        PackError::EntryNotFound(_)
    ));
    // Reading has no recording.
    let missing = context().intensive("r1".into(), sounds.clone(), None).await;
    assert!(missing.is_err());
    let missing = context().recall("c1".into(), None).await;
    assert!(matches!(
        missing.err().unwrap(),
        PackError::EntryNotFound(_)
    ));
    let nothing = context().mock(Subject::Reading, vec![], sounds, None).await;
    assert!(nothing.is_err());
    assert!(context().writing(vec![], false, None).await.is_err());
}

#[tokio::test]
async fn opening_can_be_cancelled() {
    let fixture = Fixture::new().await;
    let cancellation = Arc::new(Cancellation::new());
    cancellation.cancel();
    let context = fixture.context.clone();
    let run = context
        .practice("l1".into(), fixture.sounds(), Some(cancellation))
        .await;
    assert_eq!(run.err().unwrap(), PackError::Cancelled);
    assert!(fixture.sounds().outputs().is_empty());
}

/// The library may change to another pack while an exercise is open.
#[tokio::test]
async fn exercises_keep_the_pack_open_until_they_are_closed() {
    let fixture = Fixture::new().await;
    let files = || open_files(fixture.directory.path());
    let is_counted = files() > 0;
    let exam = fixture.practice("l1").await;
    let writing = fixture.writing(false, &["w1"]).await;
    let spelling = fixture.spelling().await;
    let intensive = fixture.intensive("l2").await;
    fixture.content.release();
    spelling.clone().play("media/word.mp3".into()).await;
    assert_eq!(spelling.state().audio_error, None, "it can still read");
    exam.close();
    writing.close();
    spelling.close();
    assert_eq!(files() > 0, is_counted);
    intensive.close();
    assert_eq!(files(), 0);
    let context = fixture.context.clone();
    let late = context.practice("r1".into(), fixture.sounds(), None).await;
    assert_eq!(late.err().unwrap(), PackError::Cancelled);
    // What was opened keeps what it has shown.
    assert_eq!(
        (exam.title(), exam.copy_of_transcripts().len()),
        ("Unit l1".into(), 1)
    );
}

#[tokio::test]
async fn papers_prefer_what_was_not_done_yet() {
    let fixture = Fixture::new().await;
    let context = &fixture.context;
    // The pack has only two of the three passages.
    assert_eq!(context.draw_paper(Subject::Reading), None);
    assert_eq!(context.draw_paper(Subject::Writing).unwrap(), ["w1", "w2"]);
    let choices = context.paper_choices(Subject::Listening, 2);
    let ids: BTreeSet<_> = choices.iter().map(|choice| choice.id.as_str()).collect();
    assert_eq!(ids, ["l2"].into());
}
