use super::*;

#[tokio::test]
async fn draft_is_saved_after_typing_and_continued() {
    let fixture = Fixture::new().await;
    let draft = || fixture.store.draft("w1".into()).unwrap();
    let run = fixture.writing(false, &["w1"]).await;
    assert_eq!(run.limit(), 1200.0);
    fixture.advance(5.0);
    assert!(fixture.store.essays().is_empty());
    run.write("One".into(), 0);
    fixture.advance(0.8);
    run.write("One two".into(), 0);
    // Ticks come every second, so this one is too early.
    fixture.advance(0.2);
    assert!(fixture.store.essays().is_empty(), "still typing");
    fixture.advance(1.0);
    assert_eq!(draft().text, "One two");
    let state = run.state();
    assert_eq!((state.word_counts, state.progress), (vec![2], 2.0 / 150.0));
    run.write("One two three".into(), 0);
    run.close();
    assert_eq!(draft().text, "One two three", "closing saves at once");

    let continued = fixture.writing(false, &["w1"]).await.state();
    assert_eq!(
        (continued.texts, continued.elapsed),
        (vec!["One two three".into()], 7.0)
    );
    assert_eq!(continued.word_counts, [3]);
}

#[tokio::test]
async fn practice_may_go_over_time_but_the_mock_exam_ends() {
    let fixture = Fixture::new().await;
    let practice = fixture.writing(false, &["w2"]).await;
    practice.write("Text".into(), 0);
    fixture.advance(2500.0);
    let state = practice.state();
    assert_eq!((state.remaining, state.is_submitted), (-100.0, false));
    practice.submit();

    let mock = fixture.writing(true, &["w1", "w2"]).await;
    assert_eq!(mock.limit(), 3600.0);
    assert_eq!(
        mock.state().texts,
        ["", ""],
        "a mock exam doesn't continue the draft of a practice"
    );
    mock.write("Chart".into(), 0);
    fixture.advance(3600.0);
    assert!(mock.state().is_submitted);
    let mut essays = fixture.store.essays();
    essays.retain(|essay| essay.is_mock);
    // A task without text leaves no record.
    let [essay] = essays.try_into().unwrap();
    assert_eq!(
        (essay.unit_id.as_str(), essay.text.as_str()),
        ("w1", "Chart")
    );
    assert_eq!((essay.is_submitted(), essay.elapsed), (true, 3600.0));
    mock.write("late".into(), 0);
    assert_eq!(mock.state().texts[0], "Chart");
}

/// Nobody has to press another key for that.
#[tokio::test]
async fn draft_is_saved_once_there_is_room() {
    let fixture = Fixture::new().await;
    let draft = || fixture.store.draft("w1".into()).unwrap();
    let run = fixture.writing(false, &["w1"]).await;
    run.write("One".into(), 0);
    fixture.block_writes();
    fixture.advance(30.0);
    assert!(fixture.store.essays().is_empty());
    fixture.allow_writes();
    fixture.advance(10.0);
    assert_eq!(draft().text, "One");

    // Not even the clock has moved on.
    run.write("One two".into(), 0);
    fixture.block_writes();
    run.save();
    fixture.allow_writes();
    run.close();
    assert_eq!(draft().text, "One two");
}

#[tokio::test]
async fn finished_version_is_saved_once_there_is_room() {
    let fixture = Fixture::new().await;
    let run = fixture.writing(false, &["w1"]).await;
    assert!(!run.state().can_submit);
    let mut changes = Changes::of(|| run.revision());
    run.write("First".into(), 0);
    run.write("First".into(), 0);
    assert_eq!(changes.take(), 1);
    assert!(run.state().can_submit);
    fixture.block_writes();
    run.submit();
    assert!(run.state().is_submitted && !run.state().is_saved);
    // The next draft doesn't replace the version that still waits.
    run.start_new_draft(false);
    fixture.allow_writes();
    fixture.advance(10.0);
    assert!(run.state().is_saved);
    let [essay] = fixture.store.essays().try_into().unwrap();
    assert_eq!((essay.text.as_str(), essay.is_submitted()), ("First", true));
}

/// Its clock doesn't run any more, but the finished version still has to be saved.
#[tokio::test]
async fn finished_version_is_tried_again_after_submitting_and_when_closing() {
    let fixture = Fixture::new().await;
    for tries_again in [true, false] {
        let run = fixture.writing(false, &["w1"]).await;
        run.write("Text".into(), 0);
        fixture.block_writes();
        run.submit();
        fixture.advance(30.0);
        fixture.allow_writes();
        if tries_again {
            fixture.advance(10.0);
            assert!(run.state().is_saved);
        }
        run.close();
        assert_eq!(run.state().elapsed, 0.0);
    }
    let essays = fixture.store.essays();
    assert!(essays.len() == 2 && essays.iter().all(|essay| essay.is_submitted()));
}

#[tokio::test]
async fn new_draft_keeps_the_old_version() {
    let fixture = Fixture::new().await;
    let texts = || {
        let essays = fixture.store.essays().into_iter();
        let mut texts: Vec<_> = essays.map(|essay| essay.text).collect();
        texts.sort();
        texts
    };
    let run = fixture.writing(false, &["w1"]).await;
    run.start_new_draft(false);
    run.write("First".into(), 0);
    fixture.advance(3.0);
    run.submit();
    assert_eq!(fixture.store.draft("w1".into()), None);
    run.start_new_draft(true);
    let state = run.state();
    assert_eq!((state.elapsed, state.is_submitted), (0.0, false));
    assert_eq!(
        (state.texts, state.word_counts),
        (vec!["First".to_string()], vec![1])
    );
    run.write("Second".into(), 0);
    run.save();
    assert_eq!(texts(), ["First", "Second"]);
    run.discard();
    run.write("Third".into(), 0);
    run.submit();
    fixture.advance(60.0);
    run.close();
    assert_eq!(texts(), ["First"]);
}

/// Only the version on the screen is discarded, whether it is finished or not.
#[tokio::test]
async fn discarding_keeps_older_versions_that_wait_for_room() {
    // The second version is a draft, waits as well, or was saved at once.
    for is_second_waiting in [None, Some(true), Some(false)] {
        let fixture = Fixture::new().await;
        let run = fixture.writing(false, &["w1"]).await;
        run.write("First".into(), 0);
        fixture.block_writes();
        run.submit();
        run.start_new_draft(false);
        run.write("Second".into(), 0);
        if let Some(is_waiting) = is_second_waiting {
            if !is_waiting {
                fixture.allow_writes();
            }
            run.submit();
            if !is_waiting {
                fixture.block_writes();
            }
        }
        run.discard();
        assert!(!run.state().is_saved);
        fixture.allow_writes();
        fixture.advance(10.0);
        assert!(run.state().is_saved);
        run.close();
        let [essay] = fixture.store.essays().try_into().unwrap();
        assert_eq!((essay.text.as_str(), essay.is_submitted()), ("First", true));
    }
}

#[tokio::test]
async fn both_tasks_count_and_only_one_is_shown() {
    let fixture = Fixture::new().await;
    let run = fixture.writing(true, &["w1", "w2"]).await;
    let mut changes = Changes::of(|| run.revision());
    for index in [1, 1, 2, -1] {
        run.set_index(index);
    }
    assert_eq!((run.state().index, changes.take()), (1, 1));
    run.write("word ".repeat(400), 1);
    run.write("nothing".into(), 5);
    assert_eq!(
        run.state().progress,
        0.5,
        "more words than needed don't count for the other task"
    );
    fixture.stage.jump(3600.0);
    assert_eq!(run.state().elapsed, 5.0, "time asleep doesn't count");
}

#[tokio::test]
async fn nothing_happens_after_closing() {
    let fixture = Fixture::new().await;
    let run = fixture.writing(true, &["w1", "w2"]).await;
    run.write("Text".into(), 0);
    run.close();
    let essays = fixture.store.essays();
    run.write("More".into(), 0);
    fixture.advance(4000.0);
    run.save();
    run.submit();
    run.start_new_draft(false);
    run.discard();
    run.close();
    assert_eq!(fixture.store.essays(), essays);
    assert!(!run.state().is_submitted);
}
