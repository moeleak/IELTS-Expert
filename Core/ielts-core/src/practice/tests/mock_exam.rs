use super::*;

#[tokio::test]
async fn listening_follows_its_recording() {
    let fixture = Fixture::new().await;
    let run = fixture.mock(Subject::Listening).await;
    let (session, audio) = (run.session(), run.audio().unwrap());
    let limit = 4.0 + 10.0 + 20.0 + 6.0 + 120.0;
    assert_eq!(session.state().remaining, Some(limit));
    run.start();
    assert_eq!(
        fixture.store.attempts().len(),
        1,
        "it is saved from the start"
    );
    session.show_unit(1);
    fixture.advance(4.5);
    assert_eq!(
        session.unit_index(),
        0,
        "the questions follow the recording"
    );
    fixture.advance(10.0);
    assert_eq!((session.unit_index(), session.current()), (1, Some(3)));
    session.respond(3, Some("road".into()));
    // During the time to check the answers, every part can be opened.
    fixture.advance(30.0);
    assert!(!audio.is_playing());
    session.show_unit(0);
    assert_eq!(session.unit_index(), 0);
    fixture.advance(120.0);
    assert!(session.is_review(), "time is up");
    let attempt = fixture.attempt();
    assert_eq!((attempt.correct, attempt.total), (1, 4));
    assert!(attempt.is_mock && attempt.is_submitted());
    // Reviewing plays one part at a time.
    assert_eq!(audio.current_unit(), Some(0));
    session.show_unit(1);
    assert_eq!(audio.current_unit(), Some(1));
    audio.play();
    fixture.advance(60.0);
    assert_eq!((audio.current_unit(), audio.is_playing()), (Some(1), false));
}

#[tokio::test]
async fn reading_lasts_an_hour() {
    let fixture = Fixture::new().await;
    let run = fixture.mock(Subject::Reading).await;
    run.start();
    fixture.advance(3599.0);
    assert!(!run.session().is_review());
    fixture.advance(1.0);
    assert!(run.session().is_review());
    assert_eq!(fixture.attempt().unit_ids, ["r1", "r2"]);
}

/// The recording can take longer than it should, for example when the output was busy.
#[tokio::test]
async fn time_that_runs_out_stops_the_recording() {
    let fixture = Fixture::new().await;
    let run = fixture.mock(Subject::Listening).await;
    let audio = run.audio().unwrap();
    run.start();
    audio.set_rate(0.1);
    fixture.advance(159.0);
    assert!(run.state().is_listening && audio.current_unit() == Some(1));
    fixture.advance(1.0);
    assert!(run.session().is_review() && !run.state().is_listening);
    let state = audio.state();
    assert_eq!((state.is_playing, state.current_unit), (false, Some(1)));
    // The end that was on its way starts no other track.
    fixture.sounds().output(state.track_index as usize).end();
    fixture.advance(60.0);
    assert_eq!(audio.state(), state);
}

#[tokio::test]
async fn continues_after_a_sound_error() {
    let fixture = Fixture::new().await;
    let run = fixture.mock(Subject::Listening).await;
    let audio = run.audio().unwrap();
    run.play();
    fixture.advance(10.0);
    let output = fixture.sounds().output(1);
    output.set_defect(Some("no device"));
    let mut changes = Changes::of(|| run.revision());
    output.fail("no device");
    assert!(changes.take() > 0);
    assert!(
        run.is_waiting(ExamAppearance::Computer),
        "the notice with Play appears again"
    );
    fixture.advance(300.0);
    assert_eq!(
        run.session().elapsed(),
        10.0,
        "without sound no time passes"
    );

    run.play();
    fixture.advance(3.0);
    assert_eq!(
        (run.state().has_started, run.session().elapsed()),
        (false, 10.0)
    );
    assert_eq!(audio.error().unwrap(), "no device");
    output.set_defect(None);
    run.play();
    let state = audio.state();
    assert_eq!((state.track_index, state.current_time), (1, 6.0));
    assert!(state.is_playing && state.error.is_none());
    // 30 seconds of the recording are left, and then the full time to check the answers.
    fixture.advance(30.0 + 119.0);
    assert!(!run.session().is_review());
    fixture.advance(1.0);
    assert!(run.session().is_review());
}

#[tokio::test]
async fn missing_sound_device_is_noticed_before_the_start() {
    let fixture = Fixture::new().await;
    let run = fixture.mock(Subject::Listening).await;
    for output in fixture.sounds().outputs() {
        output.set_defect(Some("no device"));
        output.fail("no device");
    }
    run.start();
    fixture.advance(60.0);
    let state = run.state();
    assert!(!state.has_started && !state.is_listening);
    assert_eq!(run.session().elapsed(), 0.0);
}

#[tokio::test]
async fn is_saved_after_a_failed_start() {
    let fixture = Fixture::new().await;
    let run = fixture.mock(Subject::Reading).await;
    fixture.block_writes();
    run.start();
    assert!(fixture.store.attempts().is_empty());
    fixture.allow_writes();
    fixture.advance(10.0);
    assert_eq!(fixture.attempt().elapsed, 10.0);
}

#[tokio::test]
async fn continues_where_it_stopped() {
    let fixture = Fixture::new().await;
    let run = fixture.mock(Subject::Listening).await;
    run.start();
    fixture.advance(17.0);
    run.close();
    fixture.advance(500.0);
    let attempt = fixture.attempt();
    assert_eq!(attempt.elapsed, 17.0);
    let paths = fixture.context.attempt_paths(&attempt);
    assert_eq!(
        paths[paths.len() - 2..],
        ["media/intro.mp3", "media/outro.mp3"]
    );
    let continued = fixture.resume(&attempt).await;
    assert!(continued.is_waiting(ExamAppearance::Computer));
    continued.play();
    let state = continued.audio().unwrap().state();
    assert_eq!((state.track_index, state.current_time), (2, 3.0));
    assert!(state.is_playing);
    assert_eq!(continued.session().unit_index(), 1);
}

/// Only the time to check the answers is left. The recording doesn't start again.
#[tokio::test]
async fn continues_after_the_end_of_the_recording() {
    let fixture = Fixture::new().await;
    let run = fixture.mock(Subject::Listening).await;
    run.start();
    fixture.advance(100.0);
    run.close();
    let continued = fixture.resume(&fixture.attempt()).await;
    continued.play();
    assert!(!continued.state().is_listening);
    fixture.advance(59.0);
    assert!(!continued.session().is_review());
    fixture.advance(1.0);
    assert!(continued.session().is_review());
}

#[tokio::test]
async fn only_a_running_exam_asks_before_leaving() {
    let fixture = Fixture::new().await;
    let mock = fixture.mock(Subject::Listening).await;
    assert!(!mock.state().asks_before_leaving, "it still waits for Play");
    assert!(!mock.can_control_audio(ExamAppearance::Computer));
    mock.play();
    assert!(mock.state().asks_before_leaving);
    assert!(
        !mock.can_control_audio(ExamAppearance::Native),
        "it can't be paused"
    );
    mock.submit();
    assert!(!mock.state().asks_before_leaving && !mock.state().can_retake);
    assert!(mock.can_control_audio(ExamAppearance::Computer));

    let practice = fixture.practice("l1").await;
    assert!(
        !practice.can_control_audio(ExamAppearance::Computer),
        "the notice waits for Play"
    );
    assert!(practice.can_control_audio(ExamAppearance::Native));
    practice.play();
    assert!(practice.can_control_audio(ExamAppearance::Computer));
    assert!(!practice.state().asks_before_leaving && !practice.state().can_retake);
    practice.submit();
    assert!(practice.state().can_retake);
}

#[tokio::test]
async fn header_follows_the_recording() {
    let fixture = Fixture::new().await;
    let run = fixture.mock(Subject::Listening).await;
    run.start();
    let shown = || (run.state().is_listening, run.state().recording_status);
    fixture.advance(1.0);
    assert_eq!(shown(), (true, "Playing the instructions".into()));
    fixture.advance(5.0);
    assert_eq!(shown(), (true, "Playing Part 1".into()));
    fixture.advance(40.0);
    let ended = "The recording has ended. Check your answers.";
    assert_eq!(shown(), (false, ended.into()));
}

/// Submitted mock exams are only reviewed from the history.
#[tokio::test]
async fn is_not_reviewed_in_the_library() {
    let fixture = Fixture::new().await;
    let mock = fixture.mock(Subject::Reading).await;
    mock.start();
    // It is kept even without answers.
    mock.close();
    let continued = fixture.resume(&fixture.attempt()).await;
    continued.submit();
    continued.close();
    assert!(fixture.attempt().is_submitted());
    assert_eq!(fixture.store.submitted_practice("r1".into()), None);
    assert!(!fixture.exercise("r1").await.session().is_review());
}

#[tokio::test]
async fn discarding_leaves_nothing() {
    let fixture = Fixture::new().await;
    let run = fixture.mock(Subject::Listening).await;
    run.play();
    fixture.advance(5.0);
    run.discard();
    assert!(!run.audio().unwrap().is_playing());
    fixture.advance(300.0);
    run.close();
    assert!(fixture.store.attempts().is_empty());
}
