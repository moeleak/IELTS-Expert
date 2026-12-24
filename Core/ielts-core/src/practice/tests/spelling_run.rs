use super::*;
use crate::PackError;

const SOUND: &str = "media/word.mp3";

#[tokio::test]
async fn return_checks_and_moves_on() {
    let fixture = Fixture::new().await;
    let run = fixture.spelling().await;
    assert_eq!(run.audio_paths(), [SOUND]);
    run.set_input("  ".into());
    run.confirm();
    assert_eq!(run.state().feedback, None, "nothing was typed");
    run.reveal();
    assert_eq!(run.state().feedback, Some(false));
    let mut changes = Changes::of(|| run.revision());
    run.reveal();
    assert_eq!(changes.take(), 0);
    run.confirm();
    let state = run.state();
    assert_eq!(
        (state.current.unwrap().id.as_str(), state.input.as_str()),
        ("director", "")
    );
    run.set_input("director".into());
    run.confirm();
    let state = run.state();
    assert_eq!((state.feedback, state.total), (Some(true), 2));
    assert_eq!((state.finished_count, state.first_try_count), (1, 1));
    let mut records = fixture.store.spelling();
    records.sort_by(|a, b| a.item_id.cmp(&b.item_id));
    let mistakes: Vec<_> = records
        .iter()
        .map(|word| (&*word.item_id, word.mistakes))
        .collect();
    assert_eq!(mistakes, [("France", 1), ("director", 0)]);

    let context = fixture.context.clone();
    let mistakes = context
        .spelling_mistakes(fixture.sounds(), None)
        .await
        .unwrap();
    assert_eq!(mistakes.title(), "Practise Misspelled Words");
    let state = mistakes.state();
    assert_eq!(
        (state.current.unwrap().id.as_str(), state.total),
        ("France", 1)
    );
}

/// A set may be missing from a newer version of the pack.
#[tokio::test]
async fn mistakes_of_a_missing_set_are_left_out() {
    let fixture = Fixture::new().await;
    for (unit, item) in [("gone", "x"), ("s1", "director")] {
        assert!(
            fixture
                .store
                .record_spelling(unit.into(), item.into(), false)
        );
    }
    let context = fixture.context.clone();
    let run = context
        .spelling_mistakes(fixture.sounds(), None)
        .await
        .unwrap();
    assert_eq!(
        (run.state().total, run.state().current.unwrap().id.as_str()),
        (1, "director")
    );
}

#[tokio::test]
async fn sounds_replace_each_other() {
    let fixture = Fixture::new().await;
    let sounds = fixture.sounds();
    let run = fixture.spelling().await;
    let play = |path: &str| run.clone().play(path.into());
    play(SOUND).await;
    play(SOUND).await;
    let playing: Vec<_> = sounds
        .outputs()
        .iter()
        .map(|output| output.is_playing())
        .collect();
    assert_eq!(playing, [false, true]);
    run.stop();
    assert!(sounds.output(0).is_closed() && sounds.output(1).is_closed());
    play("media/missing.mp3").await;
    assert!(
        run.state()
            .audio_error
            .unwrap()
            .contains("media/missing.mp3")
    );
    play(SOUND).await;
    assert_eq!(run.state().audio_error, None);
    let mut changes = Changes::of(|| run.revision());
    sounds.output(2).fail("no device");
    assert_eq!(
        run.state().audio_error.unwrap(),
        "Can’t play the audio: no device"
    );
    assert_eq!(changes.take(), 1);
    // A sound that was replaced doesn't matter any more.
    play(SOUND).await;
    sounds.output(2).fail("late");
    assert_eq!(run.state().audio_error, None);
    run.close();
    play(SOUND).await;
    run.set_input("director".into());
    run.confirm();
    run.reveal();
    assert_eq!(sounds.outputs().len(), 4);
    assert!(fixture.store.spelling().is_empty());
}

/// Clicking twice, or closing the window, while a sound is still loading.
#[tokio::test]
async fn only_the_last_sound_plays() {
    let fixture = Fixture::new().await;
    let run = fixture.spelling().await;
    let play = || run.clone().play(SOUND.into());
    tokio::join!(play(), play(), play());
    let count = || {
        let outputs = fixture.sounds().outputs();
        outputs.iter().filter(|output| output.is_playing()).count()
    };
    assert_eq!((count(), run.state().audio_error), (1, None));
    tokio::join!(play(), async { run.close() });
    assert_eq!((count(), run.state().audio_error), (0, None));
}

/// Some editions of Windows come without a media player.
#[tokio::test]
async fn missing_media_player_is_reported() {
    let fixture = Fixture::new().await;
    *lock(&fixture.sounds().refusal) = Some("Class not registered".into());
    let run = fixture.spelling().await;
    run.clone().play(SOUND.into()).await;
    let expected = "Can’t play the audio: Class not registered";
    assert_eq!(run.state().audio_error.as_deref(), Some(expected));
    let context = fixture.context.clone();
    let error = context.intensive("l1".into(), fixture.sounds(), None).await;
    let error = error.err().unwrap();
    assert_eq!(error, PackError::Audio("Class not registered".into()));
    assert_eq!(error.to_string(), expected);
}
