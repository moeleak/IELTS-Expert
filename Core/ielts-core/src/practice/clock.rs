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
