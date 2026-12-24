//! The apps call from the thread of the interface, but nothing stops them from doing it from several. A deadlock would only show up on somebody's computer.

use std::panic::resume_unwind;
use std::sync::Barrier;
use std::sync::atomic::{AtomicBool, Ordering};
use std::thread;
use std::time::{Duration, Instant};

use super::*;
use crate::text::TextSpan;

type Action = Box<dyn Fn(usize) + Send>;

fn action(action: impl Fn(usize) + Send + 'static) -> Action {
    Box::new(action)
}

/// Runs every action in a thread of its own, again and again. Fails when they don't finish.
fn run_together(rounds: usize, actions: Vec<Action>) {
    let barrier = Arc::new(Barrier::new(actions.len()));
    let threads: Vec<_> = actions
        .into_iter()
        .map(|action| {
            let barrier = barrier.clone();
            thread::spawn(move || {
                barrier.wait();
                (0..rounds).for_each(action);
            })
        })
        .collect();
    let deadline = Instant::now() + Duration::from_secs(60);
    while !threads.iter().all(|thread| thread.is_finished()) {
        assert!(Instant::now() < deadline, "the threads wait for each other");
        thread::sleep(Duration::from_millis(5));
    }
    for thread in threads {
        if let Err(panic) = thread.join() {
            resume_unwind(panic);
        }
    }
}

/// Lets the time pass and reports what happened to the sound, like the timers of an app.
fn time(fixture: &Fixture, tick: impl Fn() + Send + 'static) -> Action {
    let (clock, sounds) = (fixture.stage.clock.clone(), fixture.sounds());
    action(move |round| {
        clock.advance(0.1);
        sounds.deliver();
        if round % 5 == 0 {
            tick();
        }
    })
}

#[tokio::test(flavor = "multi_thread")]
async fn exam_run() {
    let fixture = Fixture::new().await;
    let run = fixture.mock(Subject::Listening).await;
    let (session, audio) = (run.session(), run.audio().unwrap());
    let ids = [1, 2, 3, 4];
    run_together(
        400,
        vec![
            time(&fixture, {
                let run = run.clone();
                move || run.tick()
            }),
            action({
                let session = session.clone();
                move |round| {
                    let number = ids[round % 4];
                    session.respond(number, (round % 3 > 0).then(|| format!("{round}")));
                    session.toggle_flag(number);
                }
            }),
            action({
                let session = session.clone();
                move |round| match round % 3 {
                    0 => session.show_unit((round % 2) as Num),
                    1 => session.go_to(ids[round % 4]),
                    _ => session.step(if round % 2 == 0 { 1 } else { -1 }),
                }
            }),
            action({
                let run = run.clone();
                move |round| match round % 4 {
                    0 => run.play(),
                    1 => run.save(),
                    2 => run.start(),
                    _ => run.locate(ids[round % 4]),
                }
            }),
            action({
                let (audio, sounds) = (audio.clone(), fixture.sounds());
                move |round| {
                    audio.tick();
                    audio.toggle();
                    audio.skip(1.0);
                    audio.select((round % 2) as Num);
                    if round % 50 == 0 {
                        sounds.output(round / 50 % 4).fail("no device");
                    }
                }
            }),
            action({
                let (run, store) = (run.clone(), fixture.store.clone());
                let last = Mutex::new(0);
                move |_| {
                    if run.session().is_review() {
                        let attempts = store.attempts();
                        assert!(
                            attempts[0].is_submitted(),
                            "the review comes after the record"
                        );
                    }
                    let revision = run.revision();
                    let before = std::mem::replace(&mut *lock(&last), revision);
                    assert!(before <= revision, "it only grows");
                    let state = run.state();
                    assert!(!(state.is_live_mock && state.shows_score));
                    run.session().state();
                    run.audio().unwrap().state();
                    run.notes().state();
                    run.can_control_audio(ExamAppearance::Computer);
                    run.current_sentence();
                }
            }),
            action({
                let run = run.clone();
                move |round| {
                    if round == 300 {
                        run.submit();
                    }
                }
            }),
        ],
    );
    assert!(session.is_review());
    let answers = session.state();
    let attempt = fixture.attempt();
    assert!(attempt.is_submitted());
    assert_eq!(
        (attempt.responses, attempt.flagged),
        (answers.responses, answers.flagged)
    );
    assert_eq!(attempt.elapsed, answers.elapsed);
}

/// Whoever wins, a submitted attempt is complete, and a closed exercise makes no sound.
#[tokio::test(flavor = "multi_thread")]
async fn submitting_while_starting_answering_and_closing() {
    for round in 0..30 {
        let fixture = Fixture::new().await;
        let run = fixture.mock(Subject::Listening).await;
        let session = run.session();
        let is_closing = round % 2 == 0;
        let actions = [0, 1, 2, 3].map(|kind| {
            let (run, session) = (run.clone(), session.clone());
            action(move |_| match kind {
                0 => run.start(),
                1 => run.submit(),
                2 => (1..=4).for_each(|number| session.respond(number, Some("a".into()))),
                _ if is_closing => run.close(),
                _ => run.tick(),
            })
        });
        run_together(1, actions.into());
        let audio = run.audio().unwrap();
        if session.is_review() {
            assert!(
                !run.state().is_listening && !audio.is_playing(),
                "round {round}"
            );
            let attempt = fixture.attempt();
            assert!(attempt.is_submitted());
            assert_eq!(attempt.responses, session.state().responses);
        }
        run.close();
        let outputs = fixture.sounds().outputs();
        assert!(
            outputs
                .iter()
                .all(|output| output.is_closed() && !output.is_playing())
        );
    }
}

/// Only one thread may delete the record, and nobody brings it back.
#[tokio::test(flavor = "multi_thread")]
async fn discarding_while_answering() {
    for _ in 0..30 {
        let fixture = Fixture::new().await;
        let run = fixture.mock(Subject::Listening).await;
        let actions = [0, 1, 2, 3].map(|kind| {
            let run = run.clone();
            action(move |round| match kind {
                0 => run.play(),
                1 => run.discard(),
                2 => run.session().respond(1, Some(format!("{round}"))),
                _ => run.save(),
            })
        });
        run_together(5, actions.into());
        assert!(!run.audio().unwrap().is_playing());
        run.close();
        assert!(fixture.store.attempts().is_empty());
    }
}

#[tokio::test(flavor = "multi_thread")]
async fn writing_run() {
    let fixture = Fixture::new().await;
    let run = fixture.writing(true, &["w1", "w2"]).await;
    // Otherwise all other texts may come while an empty version is finished, and none of them is saved.
    run.write("Text".into(), 0);
    let store = fixture.store.clone();
    let part = |body: fn(&WritingRun, usize)| {
        let run = run.clone();
        action(move |round| body(&run, round))
    };
    run_together(
        200,
        vec![
            time(&fixture, {
                let run = run.clone();
                move || run.tick()
            }),
            part(|run, round| run.write(format!("Text {round}"), (round % 2) as Num)),
            part(|run, round| {
                run.set_index((round % 2) as Num);
                run.state();
                run.notes().state();
            }),
            part(|run, round| match round % 20 {
                0 => run.submit(),
                10 => run.start_new_draft(round % 40 == 10),
                _ => run.save(),
            }),
            action(move |round| {
                let range = TextSpan {
                    start: 0,
                    length: 4,
                };
                let note = Some(format!("{round}"));
                store.annotate("w1".into(), "prompt/0".into(), range, "Text".into(), note);
            }),
        ],
    );
    run.close();
    assert!(!fixture.store.essays().is_empty());
}

#[tokio::test(flavor = "multi_thread")]
async fn intensive_run() {
    let fixture = Fixture::new().await;
    let run = fixture.intensive("l1").await;
    let part = |body: fn(&IntensiveRun, usize)| {
        let run = run.clone();
        action(move |round| body(&run, round))
    };
    run_together(
        400,
        vec![
            time(&fixture, {
                let run = run.clone();
                move || run.audio().tick()
            }),
            part(|run, round| run.set_looping(round % 2 == 0)),
            part(|run, round| run.set_dictating(round % 3 == 0)),
            part(|run, round| run.move_by(if round % 4 < 2 { 1 } else { -1 })),
            part(|run, _| run.toggle()),
            part(|run, round| {
                run.set_input(1, format!("{round}"));
                run.check(1);
                run.retry(1);
                run.state();
            }),
            part(|run, round| {
                if round == 399 {
                    run.close();
                }
            }),
        ],
    );
    assert!(!run.audio().is_playing());
}

/// Sounds load on the threads of the library while others stop them.
#[tokio::test(flavor = "multi_thread")]
async fn spelling_run() {
    let fixture = Fixture::new().await;
    let run = fixture.spelling().await;
    let is_done = Arc::new(AtomicBool::new(false));
    let players: Vec<_> = (0..4)
        .map(|_| {
            let (run, is_done) = (run.clone(), is_done.clone());
            tokio::spawn(async move {
                while !is_done.load(Ordering::Relaxed) {
                    run.clone().play("media/word.mp3".into()).await;
                }
            })
        })
        .collect();
    run_together(
        200,
        vec![
            time(&fixture, || {}),
            action({
                let run = run.clone();
                move |round| {
                    run.set_input(format!("{round}"));
                    run.confirm();
                    run.reveal();
                    thread::sleep(Duration::from_micros(200));
                }
            }),
            action({
                let run = run.clone();
                move |round| {
                    run.state();
                    if round % 10 == 0 {
                        run.stop();
                    }
                }
            }),
        ],
    );
    run.close();
    is_done.store(true, Ordering::Relaxed);
    for player in players {
        player.await.unwrap();
    }
    let outputs = fixture.sounds().outputs();
    assert!(outputs.iter().all(|output| output.is_closed()));
}
