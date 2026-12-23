use super::*;
use crate::PackError;
use crate::testing::{SilentOutput, sound};

/// An opening of 4 seconds, two parts of 10 and 20 seconds, and an ending of 6 seconds.
struct Exam {
    stage: Stage,
    player: Arc<AudioPlayer>,
}

fn track(seconds: usize, unit_index: Option<Num>) -> AudioTrack {
    AudioTrack {
        data: sound(seconds),
        path: "media/sound.mp3".into(),
        unit_index,
    }
}

/// The player itself is driven like one of an exercise.
struct Driver(Arc<AudioPlayer>);

impl Ticking for Driver {
    fn tick(&self) {}

    fn player(&self) -> Option<Arc<AudioPlayer>> {
        Some(self.0.clone())
    }
}

impl Exam {
    fn new() -> (Self, Arc<Driver>) {
        let stage = Stage::new();
        let tracks = vec![
            track(4, None),
            track(10, Some(0)),
            track(20, Some(1)),
            track(6, None),
        ];
        let player = AudioPlayer::new(tracks, &*stage.sounds).unwrap();
        let driver = stage.watch(Arc::new(Driver(player.clone())));
        (Self { stage, player }, driver)
    }

    fn advance(&self, seconds: f64) {
        self.stage.advance(seconds);
    }

    fn output(&self, index: usize) -> Arc<SilentOutput> {
        self.stage.sounds.output(index)
    }

    fn state(&self) -> String {
        let state = self.player.state();
        let playback = if state.is_playing {
            "playing"
        } else {
            "paused"
        };
        assert!(
            state.is_playing == self.output(state.track_index as usize).is_playing(),
            "the output does the same"
        );
        let outputs = self.stage.sounds.outputs();
        assert!(outputs.iter().filter(|output| output.is_playing()).count() <= 1);
        format!("{} {:.1} {playback}", state.track_index, state.current_time)
    }
}

#[test]
fn tracks_play_in_order() {
    let (exam, _driver) = Exam::new();
    assert_eq!(exam.player.total_duration(), 40.0);
    exam.player.play();
    exam.advance(3.0);
    assert_eq!(exam.state(), "0 3.0 playing");
    assert_eq!(exam.player.current_unit(), None);
    exam.advance(3.0);
    assert_eq!(exam.state(), "1 2.0 playing");
    assert_eq!(exam.player.current_unit(), Some(0));
    exam.advance(35.0);
    assert_eq!(exam.state(), "3 6.0 paused");
    // Playing again starts the last track over.
    exam.player.play();
    exam.advance(1.0);
    assert_eq!(exam.state(), "3 1.0 playing");
}

#[test]
fn pausing_keeps_the_position() {
    let (exam, _driver) = Exam::new();
    exam.player.play();
    exam.advance(1.5);
    exam.player.toggle();
    exam.advance(10.0);
    assert_eq!(exam.state(), "0 1.5 paused");
    exam.player.skip(1.0);
    exam.player.toggle();
    exam.advance(1.0);
    assert_eq!(exam.state(), "0 3.5 playing");
    exam.player.skip(-60.0);
    assert_eq!(exam.state(), "0 0.0 playing");
}

#[test]
fn speed_applies_to_every_track() {
    let (exam, _driver) = Exam::new();
    exam.player.set_rate(2.0);
    exam.player.play();
    exam.advance(1.0);
    assert_eq!(exam.state(), "0 2.0 playing");
    exam.advance(2.0);
    assert_eq!(exam.state(), "1 2.0 playing");
    exam.player.set_rate(0.5);
    exam.advance(2.0);
    assert_eq!(exam.state(), "1 3.0 playing");
    // Nonsense is ignored.
    for rate in [0.0, -1.0, f64::NAN, f64::INFINITY] {
        exam.player.set_rate(rate);
    }
    assert_eq!(exam.player.state().rate, 0.5);
    let outputs = exam.stage.sounds.outputs();
    assert!(outputs.iter().all(|output| output.rate() == 0.5));
}

#[test]
fn position_in_the_whole_exam_finds_the_track() {
    let (exam, _driver) = Exam::new();
    for (offset, expected) in [
        (15.0, "2 1.0 paused"),
        (0.0, "0 0.0 paused"),
        (4.0, "1 0.0 paused"),
        (39.0, "3 5.0 paused"),
        (500.0, "3 6.0 paused"),
        (-1.0, "0 0.0 paused"),
    ] {
        exam.player.seek_overall(offset);
        assert_eq!(exam.state(), expected, "{offset}");
    }
    exam.player.play();
    exam.player.seek_overall(15.0);
    assert_eq!(exam.state(), "2 1.0 paused", "it stops the track before");
}

#[test]
fn review_stops_after_each_part() {
    let (exam, _driver) = Exam::new();
    exam.player.stop_after_each_track();
    exam.player.select(0);
    assert_eq!(exam.state(), "1 0.0 paused");
    exam.player.play();
    exam.advance(15.0);
    assert_eq!(exam.state(), "1 10.0 paused");
    exam.player.seek(3.0);
    exam.player.select(0);
    assert_eq!(exam.state(), "1 3.0 paused");
    exam.player.select(1);
    assert_eq!(exam.state(), "2 0.0 paused");
    exam.player.select(9);
    assert_eq!(exam.state(), "2 0.0 paused");
}

#[test]
fn sentence_stops_at_its_end() {
    let (exam, _driver) = Exam::new();
    exam.player.select(1);
    exam.player.play_from(2.0, None, Some(3.5));
    exam.advance(5.0);
    assert_eq!(exam.state(), "2 3.5 paused");
    assert_eq!(exam.player.stop_time(), None);
    exam.player.play();
    exam.advance(5.0);
    assert_eq!(exam.state(), "2 8.5 playing");
}

#[test]
fn sentence_stops_at_its_end_at_every_speed() {
    let (exam, _driver) = Exam::new();
    exam.player.select(1);
    exam.player.set_rate(2.0);
    exam.player.play_from(2.0, None, Some(4.0));
    exam.advance(0.5);
    exam.player.set_rate(0.5);
    exam.advance(1.5);
    assert_eq!(exam.state(), "2 3.8 playing");
    exam.advance(1.0);
    assert_eq!(exam.state(), "2 4.0 paused");
}

#[test]
fn loop_repeats() {
    let (exam, _driver) = Exam::new();
    exam.player.select(0);
    exam.player.play_from(8.0, Some(8.0..9.5), None);
    exam.advance(4.0);
    assert_eq!(exam.state(), "1 9.0 playing");
    // The end of a loop may be after the end of the track.
    exam.player.repeat(Some(8.0..10.5));
    exam.advance(2.0);
    assert_eq!(exam.state(), "1 9.0 playing");
    // Another unit has other sentences.
    exam.player.select(1);
    assert_eq!(exam.player.repeated(), None);
    assert_eq!(exam.state(), "2 0.0 paused");
}

/// Dictation plays a sentence once, also if somebody has switched on repeating.
#[test]
fn stopping_comes_before_repeating() {
    let (exam, _driver) = Exam::new();
    exam.player.select(0);
    exam.player.play_from(2.0, Some(2.0..3.0), Some(3.0));
    exam.advance(5.0);
    assert_eq!(exam.state(), "1 3.0 paused");
    exam.player.play();
    exam.advance(0.5);
    assert_eq!(exam.state(), "1 2.5 playing", "then it repeats");
}

#[test]
fn missing_sound_device_is_reported() {
    let (exam, _driver) = Exam::new();
    exam.player.play();
    exam.output(1).fail("a track that isn't playing");
    assert_eq!(exam.player.error(), None);
    exam.output(0).fail("no device");
    assert_eq!(exam.player.error().unwrap(), "no device");
    assert_eq!(exam.state(), "0 0.0 paused");
    exam.player.play();
    assert_eq!(exam.player.error(), None);
}

#[test]
fn playing_again_after_a_failure_continues_at_the_position() {
    let (exam, _driver) = Exam::new();
    exam.player.select(1);
    exam.player.seek(7.0);
    exam.output(2).set_defect(Some("no device"));
    for _ in 0..2 {
        exam.player.play();
        exam.advance(1.0);
        assert_eq!(exam.player.error().unwrap(), "no device");
        assert_eq!(exam.state(), "2 7.0 paused");
    }
    exam.output(2).set_defect(None);
    exam.output(2).set_position(0.0);
    exam.player.play();
    exam.advance(1.0);
    assert_eq!(
        (exam.player.error(), exam.state().as_str()),
        (None, "2 8.0 playing")
    );
}

#[test]
fn failure_of_a_later_track_appears_when_its_turn_comes() {
    let (exam, _driver) = Exam::new();
    exam.output(1).set_defect(Some("no device"));
    exam.output(1).fail("no device");
    exam.player.play();
    exam.advance(3.0);
    assert_eq!(
        (exam.player.error(), exam.state().as_str()),
        (None, "0 3.0 playing")
    );
    exam.advance(2.0);
    assert_eq!(exam.player.error().unwrap(), "no device");
    assert_eq!(exam.state(), "1 0.0 paused");
}

/// The end of a track may be reported when the user has already done something else.
#[test]
fn late_ends_are_ignored() {
    let (exam, _driver) = Exam::new();
    exam.player.play();
    exam.advance(2.0);
    exam.player.pause();
    exam.output(0).end();
    assert_eq!(exam.state(), "0 2.0 paused");
    exam.player.select(1);
    exam.player.play();
    exam.output(0).end();
    exam.output(1).end();
    exam.advance(1.0);
    assert_eq!(exam.state(), "2 1.0 playing");
    exam.player.close();
    exam.output(2).end();
    exam.output(2).fail("no device");
    let state = exam.player.state();
    assert_eq!((state.track_index, state.is_playing), (2, false));
    assert_eq!(state.error, None);
}

#[test]
fn one_action_is_one_change() {
    let (exam, _driver) = Exam::new();
    let mut changes = Changes::of(|| exam.player.revision());
    exam.player.select(1);
    assert_eq!(changes.take(), 1);
    let state = exam.player.state();
    assert_eq!((state.duration, state.current_unit), (20.0, Some(1)));
    exam.player.select(1);
    exam.player.pause();
    exam.player.seek(0.0);
    exam.player.set_rate(1.0);
    exam.player.tick();
    exam.player.repeat(Some(0.0..1.0));
    exam.player.stop_at(Some(1.0));
    assert_eq!(changes.take(), 0, "nothing is different");
    exam.player.play_from(5.0, None, None);
    assert_eq!(changes.take(), 1);
    exam.player.tick();
    assert_eq!(changes.take(), 0, "no time has passed");
}

#[test]
fn broken_sound_is_rejected_and_nothing_stays_open() {
    let sounds = SilentAudio::default();
    let bad = AudioTrack {
        data: vec![1, 2, 3],
        path: "media/bad.mp3".into(),
        unit_index: None,
    };
    let error = AudioPlayer::new(vec![track(1, None), bad], &sounds)
        .err()
        .unwrap();
    assert!(matches!(&error, PackError::Corrupted(reason) if reason.contains("media/bad.mp3")));
    assert_eq!(sounds.outputs().len(), 1);
    assert!(sounds.output(0).is_closed());

    *lock(&sounds.refusal) = Some("no player".into());
    let error = AudioPlayer::new(vec![track(1, None)], &sounds)
        .err()
        .unwrap();
    assert_eq!(error, PackError::Audio("no player".into()));
}

#[test]
fn nothing_happens_after_closing() {
    let (exam, _driver) = Exam::new();
    exam.player.play();
    exam.player.close();
    exam.player.close();
    let mut changes = Changes::of(|| exam.player.revision());
    exam.advance(60.0);
    exam.player.play();
    exam.player.toggle();
    exam.player.seek(2.0);
    exam.player.skip(2.0);
    exam.player.pause();
    exam.player.set_rate(2.0);
    exam.player.play_from(1.0, Some(1.0..2.0), Some(2.0));
    exam.player.tick();
    assert_eq!(changes.take(), 0);
    let outputs = exam.stage.sounds.outputs();
    assert!(outputs.iter().all(|output| output.is_closed()));
}

/// Nothing is left that could stop the sound of an exercise that nobody closed.
#[test]
fn a_forgotten_player_stops() {
    let sounds = SilentAudio::default();
    let player = AudioPlayer::new(vec![track(1, None)], &sounds).unwrap();
    player.play();
    drop(player);
    assert!(sounds.output(0).is_closed());
    sounds.output(0).end();
}
