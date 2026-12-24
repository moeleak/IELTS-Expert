use std::time::{Instant, SystemTime};

/// Tells the time, so that tests can decide how fast it passes.
pub trait Clock: Send + Sync {
    /// Seconds since some moment. They never go back, even when somebody sets the clock of the computer.
    fn elapsed(&self) -> f64;

    fn now(&self) -> SystemTime;
}

#[derive(Debug)]
pub struct SystemClock {
    start: Instant,
}

impl Default for SystemClock {
    fn default() -> Self {
        Self {
            start: Instant::now(),
        }
    }
}

impl Clock for SystemClock {
    fn elapsed(&self) -> f64 {
        self.start.elapsed().as_secs_f64()
    }

    fn now(&self) -> SystemTime {
        SystemTime::now()
    }
}

/// Counts the time that is spent on an exercise. The app has to call it about once per second.
///
/// A computer in standby may still run from time to time, and some clocks go on while it sleeps, so a single step never counts for more than a few seconds.
#[derive(Debug, Default)]
pub(super) struct PracticeClock {
    /// The time of the last step; nothing while the clock is stopped.
    last: Option<f64>,
}

impl PracticeClock {
    const LONGEST_STEP: f64 = 5.0;

    /// Does nothing when it is already running.
    pub fn start(&mut self, now: f64) {
        self.last.get_or_insert(now);
    }

    pub fn stop(&mut self) {
        self.last = None;
    }

    /// The seconds since the last step; none while the clock is stopped.
    pub fn step(&mut self, now: f64) -> f64 {
        let Some(last) = &mut self.last else {
            return 0.0;
        };
        let seconds = (now - *last).max(0.0);
        *last += seconds;
        seconds.min(Self::LONGEST_STEP)
    }
}

#[cfg(test)]
pub(crate) use manual::ManualClock;

#[cfg(test)]
mod manual {
    use std::{
        sync::Mutex,
        time::{Duration, SystemTime},
    };

    use super::Clock;
    use crate::ffi::lock;

    /// A clock that only moves when a test says so.
    #[derive(Debug, Default)]
    pub(crate) struct ManualClock(Mutex<Duration>);

    impl ManualClock {
        pub(crate) fn advance(&self, seconds: f64) {
            *lock(&self.0) += Duration::from_secs_f64(seconds);
        }
    }

    impl Clock for ManualClock {
        fn elapsed(&self) -> f64 {
            lock(&self.0).as_secs_f64()
        }

        /// Starts on 22 December 2026 at 8:00.
        fn now(&self) -> SystemTime {
            SystemTime::UNIX_EPOCH + Duration::from_secs(1_797_926_400) + *lock(&self.0)
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn only_a_running_clock_counts() {
        let mut clock = PracticeClock::default();
        assert_eq!(clock.step(100.0), 0.0);
        clock.start(100.0);
        assert_eq!(clock.step(101.5), 1.5);
        clock.start(102.0);
        assert_eq!(clock.step(102.5), 1.0, "it was already running");
        clock.stop();
        assert_eq!(clock.step(104.0), 0.0);
        clock.start(200.0);
        assert_eq!(clock.step(201.0), 1.0);
    }

    #[test]
    fn a_long_step_is_sleep() {
        let mut clock = PracticeClock::default();
        clock.start(0.0);
        assert_eq!(clock.step(3600.0), 5.0);
        assert_eq!(clock.step(3601.0), 1.0);
        // Two threads may ask at the same moment.
        assert_eq!(clock.step(3600.5), 0.0);
        assert_eq!(clock.step(3602.0), 1.0);
    }
}
