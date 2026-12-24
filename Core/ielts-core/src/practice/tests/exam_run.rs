use uuid::Uuid;

use super::*;
use crate::localization::{Language, tests::with_language};
use crate::storage::Attempt;
use crate::text::TextSpan;

#[tokio::test]
async fn practice_without_answers_leaves_no_record() {
    let fixture = Fixture::new().await;
    let run = fixture.practice("r1").await;
    run.start();
    fixture.advance(30.0);
    run.session().go_to(2);
    run.close();
    assert!(fixture.store.attempts().is_empty());
}

#[tokio::test]
async fn every_answer_is_saved_at_once_and_continued() {
    let fixture = Fixture::new().await;
    let saved = || fixture.store.unfinished_practice("r1".into()).unwrap();
    let run = fixture.practice("r1").await;
    run.start();
    fixture.advance(7.0);
    run.session().respond(1, Some("tea".into()));
    // Even if the app crashed now, the answer is there.
    assert_eq!(saved().responses, [(1, "tea".into())].into());
    assert_eq!((saved().elapsed, saved().total), (7.0, 2));
    run.session().toggle_flag(2);
    assert_eq!(saved().flagged, [2]);
    fixture.advance(12.0);
    assert_eq!(saved().elapsed, 17.0, "the time is saved every ten seconds");
    run.close();
    assert_eq!(saved().elapsed, 19.0);

    let continued = fixture.practice("r1").await;
    let state = continued.session().state();
    assert_eq!(state.responses, [(1, "tea".into())].into());
    assert_eq!((state.elapsed, state.flagged), (19.0, vec![2]));
    continued.session().respond(1, None);
    assert!(
        saved().responses.is_empty(),
        "clearing the last answer is saved too"
    );
    assert_eq!(saved().id, run_id(&fixture));
}

fn run_id(fixture: &Fixture) -> Uuid {
    fixture.attempt().id
}

#[tokio::test]
async fn submitted_exercise_opens_as_review_until_it_is_retaken() {
    let fixture = Fixture::new().await;
    let count = || fixture.store.attempts().len();
    // Without a submitted attempt, the exercise starts, and it is continued until it is submitted.
    let run = fixture.exercise("r1").await;
    assert!(!run.session().is_review());
    run.close();
    assert_eq!(count(), 0, "nothing was answered");
    for answer in ["tea", "milk"] {
        let run = fixture.practice("r1").await;
        run.start();
        fixture.advance(5.0);
        run.session().respond(1, Some(answer.into()));
        run.close();
        let run = fixture.exercise("r1").await;
        assert!(!run.session().is_review());
        run.submit();
        run.close();
    }

    // Then it is a review, however often it is opened. Other exercises don't change that.
    for _ in 0..2 {
        let review = fixture.exercise("r1").await;
        assert!(review.session().is_review() && review.state().can_retake);
        let responses = review.session().state().responses;
        assert_eq!(
            responses,
            [(1, "milk".into())].into(),
            "the last attempt counts"
        );
        review.close();
    }
    assert!(!fixture.exercise("r2").await.session().is_review());
    assert_eq!(count(), 2);

    // Retaking starts again. Without an answer it leaves nothing, so the review comes back.
    let retake = fixture.practice("r1").await;
    assert!(!retake.session().is_review() && retake.session().state().responses.is_empty());
    retake.close();
    assert!(fixture.exercise("r1").await.session().is_review());
    // Nor does one whose only answer and flag were removed again.
    let retake = fixture.practice("r1").await;
    retake.session().respond(1, Some("w".into()));
    retake.session().respond(1, None);
    retake.session().toggle_flag(1);
    assert_eq!(count(), 3);
    retake.session().toggle_flag(1);
    retake.save();
    retake.close();
    // The app can close after the screen.
    retake.close();
    assert!(fixture.exercise("r1").await.session().is_review());
    assert_eq!(count(), 2);

    // A retake with an answer is continued.
    let retake = fixture.practice("r1").await;
    retake.session().respond(1, Some("wine".into()));
    retake.close();
    let continued = fixture.exercise("r1").await;
    assert!(!continued.session().is_review() && continued.session().is_answered(1));
}

/// The first version of the Mac app left such records, and so does an app that is killed.
#[tokio::test]
async fn record_without_answers_does_not_hide_the_review() {
    let fixture = Fixture::new().await;
    let run = fixture.practice("r1").await;
    run.session().respond(1, Some("tea".into()));
    run.submit();
    run.close();
    let empty = Attempt {
        id: Uuid::new_v4(),
        submitted_at: None,
        responses: [].into(),
        ..fixture.attempt()
    };
    assert!(fixture.store.save_attempt(&empty));
    assert!(fixture.exercise("r1").await.session().is_review());
    assert_eq!(fixture.store.attempts().len(), 1);
    // One with a flag is worth continuing.
    let flagged = Attempt {
        flagged: vec![2],
        ..empty
    };
    assert!(fixture.store.save_attempt(&flagged));
    assert!(!fixture.exercise("r1").await.session().is_review());
}

#[tokio::test]
async fn time_asleep_does_not_count() {
    let fixture = Fixture::new().await;
    let run = fixture.practice("r1").await;
    run.start();
    fixture.advance(3.0);
    fixture.stage.jump(3600.0);
    assert_eq!(run.session().elapsed(), 8.0);
    fixture.advance(1.0);
    assert_eq!(run.session().elapsed(), 9.0);
}

#[tokio::test]
async fn submitting_saves_score_and_mistakes() {
    let fixture = Fixture::new().await;
    let run = fixture.practice("r1").await;
    run.start();
    run.session().respond(1, Some("tea".into()));
    run.session().respond(2, Some("wine".into()));
    let mut changes = Changes::of(|| run.revision() + run.session().revision());
    run.submit();
    assert_eq!(changes.take(), 2, "the run and its session");
    run.submit();
    assert_eq!(changes.take(), 0);
    let state = run.state();
    assert!(state.shows_score && state.can_retake && state.is_saved);
    fixture.advance(100.0);
    assert_eq!(run.session().elapsed(), 0.0, "the clock has stopped");
    let attempt = fixture.attempt();
    assert_eq!((attempt.correct, attempt.total), (1, 2));
    assert!(attempt.is_submitted());
    let [mistake] = fixture.store.mistakes().try_into().unwrap();
    assert_eq!(mistake.number, 2);

    let review = fixture.resume(&attempt).await;
    assert!(review.session().is_review() && review.state().shows_score);
    assert_eq!(review.session().score(), Some((1, 2)));
    let next = fixture.practice("r1").await;
    assert!(
        next.session().state().responses.is_empty(),
        "a submitted attempt isn't continued"
    );
}

/// Answers are final, so nothing that is done in a review may reach the record.
#[tokio::test]
async fn nothing_changes_after_submitting() {
    let fixture = Fixture::new().await;
    let run = fixture.practice("r1").await;
    run.session().respond(1, Some("tea".into()));
    run.submit();
    let attempt = fixture.attempt();
    let mut changes = Changes::of(|| run.revision() + run.session().revision());
    run.session().respond(1, Some("coffee".into()));
    run.session().type_text("coffee".into(), 1, true);
    run.session().toggle_flag(1);
    run.start();
    run.save();
    fixture.advance(20.0);
    assert_eq!(changes.take(), 0);
    run.session().go_to(2);
    run.close();
    assert_eq!(fixture.attempt(), attempt);
}

#[tokio::test]
async fn discarding_removes_the_record_for_good() {
    let fixture = Fixture::new().await;
    let run = fixture.practice("r1").await;
    run.start();
    run.session().respond(1, Some("tea".into()));
    run.discard();
    run.session().respond(2, Some("milk".into()));
    run.save();
    run.submit();
    fixture.advance(60.0);
    run.close();
    assert!(fixture.store.attempts().is_empty());
}

/// The time of a mock exam may run out while the app still asks whether to save or discard it.
#[tokio::test]
async fn discarding_also_removes_a_submitted_attempt() {
    let fixture = Fixture::new().await;
    let run = fixture.practice("r1").await;
    run.submit();
    assert!(fixture.attempt().is_submitted());
    run.discard();
    run.close();
    assert!(fixture.store.attempts().is_empty());
}

/// Nor does a submitted attempt come back that couldn't be saved.
#[tokio::test]
async fn discarding_forgets_what_waits_for_room() {
    let fixture = Fixture::new().await;
    let run = fixture.practice("r1").await;
    fixture.block_writes();
    run.submit();
    assert!(!run.state().is_saved);
    run.discard();
    assert!(run.state().is_saved, "nothing waits any more");
    fixture.allow_writes();
    fixture.advance(60.0);
    run.close();
    assert!(fixture.store.attempts().is_empty());
}

/// The first time that this record reaches the disk is long after the submission.
#[tokio::test]
async fn discarding_also_removes_an_attempt_that_was_saved_late() {
    let fixture = Fixture::new().await;
    let run = fixture.mock(Subject::Reading).await;
    fixture.block_writes();
    run.start();
    run.submit();
    fixture.allow_writes();
    fixture.advance(10.0);
    assert!(run.state().is_saved && fixture.attempt().is_submitted());
    run.discard();
    run.close();
    assert!(fixture.store.attempts().is_empty());
}

#[tokio::test]
async fn mistake_opens_as_review_without_record() {
    let fixture = Fixture::new().await;
    let run = fixture.mistake("r2", 4, "city").await;
    let session = run.session().state();
    assert!(session.is_review && !run.state().shows_score && !run.state().can_retake);
    assert_eq!(session.current, Some(4));
    assert_eq!(session.responses, [(4, "city".into())].into());
    run.start();
    run.save();
    run.close();
    assert!(fixture.store.attempts().is_empty());
    let run = fixture.mistake("r2", 4, "").await;
    assert!(!run.session().is_answered(4));
}

#[tokio::test]
async fn computer_style_waits_for_play() {
    let fixture = Fixture::new().await;
    let run = fixture.practice("l1").await;
    assert!(run.is_waiting(ExamAppearance::Computer) && !run.is_waiting(ExamAppearance::Native));
    fixture.advance(10.0);
    assert_eq!(run.session().elapsed(), 0.0);
    run.play();
    assert!(!run.is_waiting(ExamAppearance::Computer));
    fixture.advance(2.0);
    assert!(run.audio().unwrap().is_playing());
    assert_eq!(run.session().elapsed(), 2.0);
    let reading = fixture.practice("r1").await;
    assert!(!reading.is_waiting(ExamAppearance::Computer));
    assert!(reading.audio().is_none());
}

#[tokio::test]
async fn submission_is_saved_once_there_is_room() {
    let fixture = Fixture::new().await;
    let run = fixture.practice("r1").await;
    run.start();
    run.session().respond(1, Some("tea".into()));
    fixture.block_writes();
    run.submit();
    assert!(run.state().shows_score && !run.state().is_saved);
    fixture.advance(30.0);
    assert!(!fixture.attempt().is_submitted());
    fixture.allow_writes();
    let mut changes = Changes::of(|| run.revision());
    fixture.advance(10.0);
    assert_eq!(changes.take(), 1);
    assert!(run.state().is_saved && fixture.attempt().is_submitted());
    fixture.advance(60.0);
    let [mistake] = fixture.store.mistakes().try_into().unwrap();
    assert_eq!((mistake.number, mistake.wrong_count), (2, 1));
    run.close();

    // Leaving tries once more.
    let run = fixture.practice("r2").await;
    fixture.block_writes();
    run.submit();
    fixture.allow_writes();
    run.close();
    let attempts = fixture.store.attempts();
    assert!(attempts.len() == 2 && attempts.iter().all(Attempt::is_submitted));
}

#[tokio::test]
async fn locating_plays_the_sentence() {
    let fixture = Fixture::new().await;
    let run = fixture.mock(Subject::Listening).await;
    run.start();
    run.play_sentence(5);
    assert_eq!(
        run.audio().unwrap().current_time(),
        0.0,
        "not during the exam"
    );
    run.submit();
    run.session().show_unit(1);
    run.locate(3);
    let evidence = run.session().state().evidence.unwrap();
    assert_eq!((evidence.first, evidence.last), (5, 5));
    let audio = run.audio().unwrap().state();
    assert_eq!((audio.current_time, audio.is_playing), (12.0, true));
    assert_eq!(
        (audio.current_unit, run.current_sentence()),
        (Some(1), Some(5))
    );
    // A question without a known sentence changes nothing.
    run.locate(4);
    assert_eq!(run.session().state().evidence.unwrap().serial, 1);
    // Another unit has another transcript and another recording.
    run.session().show_unit(0);
    assert_eq!(run.current_sentence(), None);
    run.play_sentence(1);
    assert_eq!(run.current_sentence(), Some(1));
}

#[tokio::test]
async fn summary_shows_progress_then_the_result() {
    let fixture = Fixture::new().await;
    let run = fixture.practice("r2").await;
    let mut changes = Changes::of(|| run.revision());
    run.session().respond(3, Some("road".into()));
    assert!(changes.take() > 0);
    assert_eq!(run.state().summary, "Passage 2, 1 / 2 answered");
    run.submit();
    assert_eq!(run.state().summary, "1 / 2 correct");
    with_language(Language::Chinese, || {
        assert_ne!(run.state().summary, "1 / 2 correct")
    });
    let mistake = fixture.mistake("r1", 2, "juice").await;
    assert_eq!(mistake.state().summary, "Explanations");
}

#[tokio::test]
async fn closing_ends_everything() {
    let fixture = Fixture::new().await;
    let run = fixture.practice("l1").await;
    run.play();
    run.session().respond(1, Some("tea".into()));
    fixture.advance(2.0);
    run.close();
    let attempt = fixture.attempt();
    assert_eq!(attempt.elapsed, 2.0);
    let output = fixture.sounds().output(0);
    assert!(output.is_closed());
    // The report was already on its way.
    output.end();
    output.fail("no device");
    run.session().respond(1, Some("milk".into()));
    run.play();
    run.save();
    run.submit();
    run.discard();
    run.locate(1);
    fixture.advance(60.0);
    assert_eq!(fixture.attempt(), attempt);
    assert!(!run.session().is_review() && run.audio().unwrap().error().is_none());
}

// MARK: Notes

#[tokio::test]
async fn notes_panel_opens_for_new_notes_and_closes_after_the_last_one() {
    let fixture = Fixture::new().await;
    let notes = fixture.practice("r1").await.notes();
    let mut changes = Changes::of(|| notes.revision());
    let annotate = |start, length, note: Option<&str>| {
        let range = TextSpan { start, length };
        let text = "Bees above the streets".to_string();
        let note = note.map(String::from);
        fixture
            .store
            .annotate("r1".into(), "title".into(), range, text, note)
    };
    annotate(0, 4, None);
    assert!(notes.state().items.is_empty(), "a highlight is no note");
    assert!(!notes.state().is_presented && changes.take() == 0);

    let id = annotate(11, 3, Some("")).unwrap();
    assert_eq!(changes.take(), 1);
    notes.open(id);
    let state = notes.state();
    assert_eq!((state.is_presented, state.requested), (true, Some(id)));
    assert_eq!(state.items[0].annotation.quote, "the");
    notes.focused();
    assert_eq!((notes.state().requested, changes.take()), (None, 2));
    notes.write(id, "Which ones?".into());
    assert_eq!(
        notes.state().items[0].annotation.note.as_deref(),
        Some("Which ones?")
    );
    notes.write(id, String::new());
    let [note] = notes.state().items.try_into().unwrap();
    assert_eq!(
        note.annotation.note.as_deref(),
        Some(""),
        "an emptied note stays a note"
    );

    notes.delete(id);
    assert!(!notes.state().is_presented);
    // The field reports what was typed last when it loses the cursor.
    let before = fixture.store.revisions();
    notes.write(id, "Too late".into());
    assert_eq!(
        (fixture.store.revisions(), notes.state().items.len()),
        (before, 0)
    );
    notes.set_presented(true);
    annotate(5, 5, None);
    assert!(notes.state().is_presented, "it can be open without notes");
}

/// Nothing that somebody types disappears from the panel because the disk is full.
#[tokio::test]
async fn notes_are_saved_once_there_is_room() {
    let fixture = Fixture::new().await;
    let annotate = |unit: &str, start| {
        let range = TextSpan { start, length: 4 };
        let (text, note) = ("Bees above the streets".to_string(), Some(String::new()));
        let store = &fixture.store;
        store.annotate(unit.into(), "title".into(), range, text, note)
    };
    let saved = |unit: &str| -> Vec<_> {
        let annotations = fixture.store.annotations(unit.into()).into_iter();
        annotations.filter_map(|item| item.note).collect()
    };
    let [first, second] = [0, 5].map(|start| annotate("r1", start).unwrap());
    let run = fixture.practice("r1").await;
    run.start();
    let notes = run.notes();
    let mut changes = Changes::of(|| notes.revision());
    let shown = || -> Vec<_> {
        let items = notes.state().items.into_iter();
        items.filter_map(|item| item.annotation.note).collect()
    };
    fixture.block_writes();
    notes.write(first, "W".into());
    notes.write(first, "Wh".into());
    notes.write(second, "On".into());
    assert_eq!(changes.take(), 3);
    assert_eq!(shown(), ["Wh", "On"]);
    // Others read the notes again when one of them was deleted.
    notes.delete(second);
    assert_eq!(shown(), ["Wh"]);
    assert_eq!(saved("r1"), [""]);
    fixture.advance(30.0);
    assert_eq!(saved("r1"), [""]);
    fixture.allow_writes();
    fixture.advance(10.0);
    assert_eq!(
        (saved("r1"), shown()),
        (vec!["Wh".into()], vec!["Wh".into()])
    );

    // The last chance.
    fixture.block_writes();
    notes.write(first, "Why".into());
    fixture.allow_writes();
    run.close();
    assert_eq!(saved("r1"), ["Why"]);

    let writing = fixture.writing(false, &["w1"]).await;
    let id = annotate("w1", 0).unwrap();
    fixture.block_writes();
    writing.notes().write(id, "Because".into());
    fixture.allow_writes();
    writing.close();
    assert_eq!(saved("w1"), ["Because"]);
}
