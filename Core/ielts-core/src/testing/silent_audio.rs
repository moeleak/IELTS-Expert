use std::sync::{Arc, Mutex};

use crate::ffi::lock;
use crate::practice::{
    AudioError, AudioEvents, AudioFormat, AudioOutput, AudioOutputFactory, Clock, ManualClock,
};

/// Creates outputs that keep time like real ones without making a sound, and remembers them.
#[derive(Default)]
pub struct SilentAudio {
    clock: Arc<ManualClock>,
    outputs: Mutex<Vec<Arc<SilentOutput>>>,
    /// While this is set, no output can be created.
    pub refusal: Mutex<Option<String>>,
}

pub struct SilentOutput {
    clock: Arc<ManualClock>,
    duration: f64,
    events: Arc<AudioEvents>,
    state: Mutex<OutputState>,
}

struct OutputState {
    position: f64,
    rate: f64,
    /// The time when it began to play from the position.
    start: Option<f64>,
    defect: Option<String>,
    is_closed: bool,
}

impl SilentAudio {
    pub fn new(clock: Arc<ManualClock>) -> Self {
        Self {
            clock,
            ..Self::default()
        }
    }

    /// Every sound that was created, the latest last.
    pub fn output(&self, index: usize) -> Arc<SilentOutput> {
        lock(&self.outputs)[index].clone()
    }

    pub fn outputs(&self) -> Vec<Arc<SilentOutput>> {
        lock(&self.outputs).clone()
    }

    /// Reports what happened to the outputs, as an app does after its calls have returned. This may start the next track, which can fail at once.
    pub fn deliver(&self) {
        while self
            .outputs()
            .iter()
            .fold(false, |found, output| output.deliver() | found)
        {}
    }
}

impl AudioOutputFactory for SilentAudio {
    fn create(
        &self,
        data: Vec<u8>,
        format: AudioFormat,
        events: Arc<AudioEvents>,
    ) -> Result<Arc<dyn AudioOutput>, AudioError> {
        if let Some(reason) = lock(&self.refusal).clone() {
            return Err(AudioError::Failed { reason });
        }
        assert_eq!(AudioFormat::read(&data).as_ref(), Some(&format));
        let output = Arc::new(SilentOutput {
            clock: self.clock.clone(),
            duration: format.duration,
            events,
            state: Mutex::new(OutputState {
                position: 0.0,
                rate: 1.0,
                start: None,
                defect: None,
                is_closed: false,
            }),
        });
        lock(&self.outputs).push(output.clone());
        Ok(output)
    }
}

impl SilentOutput {
    pub fn is_playing(&self) -> bool {
        lock(&self.state).start.is_some()
    }

    pub fn is_closed(&self) -> bool {
        lock(&self.state).is_closed
    }

    pub fn rate(&self) -> f64 {
        lock(&self.state).rate
    }

    /// While this is set, every attempt to play fails for this reason, like without a sound device.
    pub fn set_defect(&self, reason: Option<&str>) {
        lock(&self.state).defect = reason.map(String::from);
    }

    pub fn fail(&self, reason: &str) {
        if !self.is_closed() {
            self.pause();
        }
        self.events.failed(reason.into());
    }

    /// Reports the end without having played to it, like one that was already on its way.
    pub fn end(&self) {
        self.events.ended();
    }

    fn deliver(&self) -> bool {
        let position = self.position();
        let defect = {
            let mut state = lock(&self.state);
            if state.start.is_none() || state.defect.is_none() && position < self.duration {
                return false;
            }
            (state.position, state.start) = (position, None);
            state.defect.clone()
        };
        match defect {
            Some(reason) => self.events.failed(reason),
            None => self.events.ended(),
        }
        true
    }

    fn change(&self, action: impl FnOnce(&mut OutputState)) {
        let position = self.position();
        let mut state = lock(&self.state);
        assert!(!state.is_closed, "nothing is called after closing");
        state.position = position;
        state.start = state.start.map(|_| self.clock.elapsed());
        action(&mut state);
    }
}

impl AudioOutput for SilentOutput {
    fn duration(&self) -> f64 {
        self.duration
    }

    fn position(&self) -> f64 {
        let state = lock(&self.state);
        let elapsed = state
            .start
            .map_or(0.0, |start| self.clock.elapsed() - start);
        (state.position + elapsed * state.rate).min(self.duration)
    }

    fn set_position(&self, seconds: f64) {
        assert!((0.0..=self.duration).contains(&seconds), "{seconds}");
        self.change(|state| state.position = seconds);
    }

    fn set_rate(&self, rate: f64) {
        self.change(|state| state.rate = rate);
    }

    fn play(&self) {
        self.change(|state| state.start = Some(self.clock.elapsed()));
    }

    fn pause(&self) {
        self.change(|state| state.start = None);
    }

    fn close(&self) {
        self.change(|state| {
            state.start = None;
            state.is_closed = true;
        });
    }
}
