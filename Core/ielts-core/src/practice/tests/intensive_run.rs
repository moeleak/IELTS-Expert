use super::*;
use crate::testing::{sound, unit};

#[tokio::test]
async fn current_sentence_follows_the_recording() {
    let fixture = Fixture::new().await;
    let run = fixture.intensive("l1").await;
    let current = || run.state().current;
    assert_eq!(
        current(),
        Some(0),
        "the silence before the first sentence counts towards it"
    );
    let mut changes = Changes::of(|| run.revision());
    run.audio().play();
    fixture.advance(2.5);
    assert_eq!(changes.take(), 0);
    fixture.advance(1.0);
    assert_eq!((current(), changes.take()), (Some(1), 1));
    run.audio().seek(5.5);
    assert_eq!(current(), Some(2));
    run.move_by(-1);
    assert_eq!((current(), run.audio().current_time()), (Some(1), 3.0));
    run.move_by(-1);
    run.move_by(-1);
    assert_eq!(current(), Some(0));
    run.play(99, None);
    assert_eq!(current(), Some(0));
    run.play(2, Some(5500));
    assert_eq!((current(), run.audio().current_time()), (Some(2), 5.5));
    assert!(fixture.store.attempts().is_empty());
}

/// 2002 ms are 2.002 s, and this times 1000 is a little less than 2002.
#[tokio::test]
async fn sentence_starts_exactly_at_its_time() {
    let sentences = [
        (0, 0, 900),
        (1, 1001, 1900),
        (2, 2002, 3000),
        (3, 3500, 4000),
    ];
    let transcript = crate::testing::transcript(&sentences);
    for (index, start, _) in sentences {
        let sentence = sentence_at(transcript.sentences(), start as f64 / 1000.0);
        assert_eq!(sentence.unwrap().index, index);
    }
    let sentence = sentence_at(transcript.sentences(), 3.2);
    assert_eq!(
        sentence.unwrap().index,
        2,
        "a pause belongs to the sentence before it"
    );
    let words = SentenceWords::new(transcript.sentences().nth(2).unwrap());
    assert_eq!(words.spoken_at(2.502), Some(1));

    let fixture = Fixture::new().await;
    let track = AudioTrack {
        data: sound(5),
        path: "media/sound.mp3".into(),
        unit_index: None,
    };
    let player = AudioPlayer::new(vec![track], &*fixture.sounds()).unwrap();
    let content = fixture.content.lease();
    let run = IntensiveRun::new(unit("l1", vec![]), &transcript, player, content);
    run.play(3, None);
    for (offset, expected) in [(-1, 2), (1, 3), (-1, 2), (-1, 1)] {
        run.move_by(offset);
        assert_eq!(run.state().current, Some(expected));
    }
}

#[tokio::test]
async fn loop_stays_in_the_sentence() {
    let fixture = Fixture::new().await;
    let run = fixture.intensive("l1").await;
    let audio = run.audio();
    run.play(1, None);
    run.set_looping(true);
    assert_eq!(audio.repeated(), Some(3.0..4.15));
    fixture.advance(10.0);
    assert_eq!(run.state().current, Some(1));
    assert!((3.0..=4.2).contains(&audio.current_time()) && audio.is_playing());
    run.move_by(1);
    assert_eq!(
        (run.state().current, audio.repeated()),
        (Some(2), Some(5.0..6.15))
    );
    run.set_looping(false);
    assert_eq!(audio.repeated(), None);
    audio.seek(3.1);
    assert_eq!(run.state().current, Some(1));
}

#[tokio::test]
async fn dictation_plays_one_sentence() {
    let fixture = Fixture::new().await;
    let run = fixture.intensive("l1").await;
    let audio = run.audio();
    run.set_looping(true);
    audio.play();
    run.set_dictating(true);
    assert!(!run.state().is_looping && !audio.is_playing());
    assert_eq!(audio.repeated(), None);
    run.move_by(1);
    fixture.advance(5.0);
    assert!(!audio.is_playing());
    assert!((audio.current_time() - 4.15).abs() < 0.02);
    run.toggle();
    assert_eq!(audio.current_time(), 3.0, "playing repeats the sentence");
    fixture.advance(0.5);
    run.toggle();
    assert!(!audio.is_playing());
    run.repeat();
    assert_eq!((audio.current_time(), audio.is_playing()), (3.0, true));

    run.set_input(1, "sentence one".into());
    run.check(1);
    let states: Vec<_> = run.state().results[&1]
        .iter()
        .map(|word| word.state)
        .collect();
    use DictationState::{Correct, Extra, Missed};
    assert_eq!(states, [Correct, Missed, Extra]);
    run.retry(1);
    assert!(run.state().results.is_empty());
    assert_eq!(
        (run.input(1).as_str(), run.input(2).as_str()),
        ("sentence one", "")
    );
    assert!(audio.stop_time().is_some());
    run.set_dictating(false);
    assert_eq!(audio.stop_time(), None);
    assert!(!audio.is_playing());
}

#[tokio::test]
async fn sound_errors_and_closing_are_harmless() {
    let fixture = Fixture::new().await;
    let run = fixture.intensive("l1").await;
    run.play(1, None);
    let output = fixture.sounds().output(0);
    output.fail("no device");
    assert_eq!(run.audio().error().unwrap(), "no device");
    assert_eq!(run.state().current, Some(1));
    run.repeat();
    assert!(run.audio().is_playing());
    run.close();
    run.close();
    assert!(output.is_closed());
    run.play(2, None);
    run.toggle();
    run.set_looping(true);
    run.set_dictating(true);
    run.retry(1);
    fixture.advance(10.0);
    assert!(!run.audio().is_playing());
}
