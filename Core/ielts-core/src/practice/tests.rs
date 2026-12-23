//! Exercises with a clock that only moves when a test says so, and outputs that make no sound.

mod audio_player;
mod exam_session;

use std::sync::{Arc, Mutex, Weak};

use super::*;
use crate::Num;
use crate::ffi::lock;
use crate::testing::SilentAudio;

/// What an app calls again and again while an exercise is open.
trait Ticking: Send + Sync {
    fn tick(&self);
    fn player(&self) -> Option<Arc<AudioPlayer>>;
}

/// Lets time pass as in an app.
#[derive(Default)]
struct Stage {
    clock: Arc<ManualClock>,
    sounds: Arc<SilentAudio>,
    runs: Mutex<Vec<Weak<dyn Ticking>>>,
    /// Milliseconds since the start.
    time: Mutex<u64>,
}

impl Stage {
    fn new() -> Self {
        let clock = Arc::new(ManualClock::default());
        Self {
            sounds: Arc::new(SilentAudio::new(clock.clone())),
            clock,
            ..Self::default()
        }
    }

    fn watch<T: Ticking + 'static>(&self, run: Arc<T>) -> Arc<T> {
        let weak = Arc::downgrade(&run);
        lock(&self.runs).push(weak);
        run
    }

    fn runs(&self) -> Vec<Arc<dyn Ticking>> {
        lock(&self.runs).iter().filter_map(Weak::upgrade).collect()
    }

    /// Players are asked every 10 milliseconds while they play, and exercises every full second.
    fn advance(&self, seconds: f64) {
        let mut time = lock(&self.time);
        let target = *time + (seconds * 1000.0).round() as u64;
        self.sounds.deliver();
        while *time < target {
            let is_playing = self
                .sounds
                .outputs()
                .iter()
                .any(|output| output.is_playing());
            let step = if is_playing { 10 } else { 1000 };
            let next = ((*time / step + 1) * step).min(target);
            self.clock.advance((next - *time) as f64 / 1000.0);
            *time = next;
            self.sounds.deliver();
            for run in self.runs() {
                if let Some(player) = run.player() {
                    player.tick();
                }
                if next.is_multiple_of(1000) {
                    run.tick();
                }
            }
        }
        self.sounds.deliver();
    }
}

/// Whether something is different since the last call. An app decides with this what to draw again.
struct Changes<F>(F, u64);

impl<F: Fn() -> u64> Changes<F> {
    fn of(revision: F) -> Self {
        let current = revision();
        Self(revision, current)
    }

    /// The number of changes since the last call.
    fn take(&mut self) -> u64 {
        let before = std::mem::replace(&mut self.1, self.0());
        self.1 - before
    }
}
