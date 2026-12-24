use std::{collections::VecDeque, fmt};

type Write = Box<dyn FnMut() -> bool + Send>;

/// Saves something that must not get lost, such as a submitted exam. When it fails, for example because the disk is full, it is tried again until it works.
#[derive(Default)]
pub struct PersistentWrite {
    pending: VecDeque<Write>,
    /// The time of the next attempt, on the clock of the exercise.
    due: f64,
}

impl PersistentWrite {
    /// Seconds between two attempts.
    const INTERVAL: f64 = 10.0;

    /// True when nothing is waiting.
    pub fn is_done(&self) -> bool {
        self.pending.is_empty()
    }

    /// Writes now, or later if it fails. `write` returns whether it worked; a failure must have changed nothing.
    ///
    /// Returns whether it worked at once.
    pub fn run(&mut self, elapsed: f64, mut write: impl FnMut() -> bool + Send + 'static) -> bool {
        if write() {
            return true;
        }
        if self.is_done() {
            self.due = elapsed + Self::INTERVAL;
        }
        self.pending.push_back(Box::new(write));
        false
    }

    /// The last write that failed isn't needed any more.
    ///
    /// Returns whether [`Self::is_done`] is different now.
    pub fn forget_last(&mut self) -> bool {
        self.pending.pop_back().is_some() && self.is_done()
    }

    /// Tries again when it is time. An exercise calls this about once per second.
    ///
    /// Returns whether [`Self::is_done`] is different now.
    pub fn tick(&mut self, elapsed: f64) -> bool {
        if self.is_done() || elapsed < self.due {
            return false;
        }
        self.due = elapsed + Self::INTERVAL;
        self.retry()
    }

    /// Tries at once, for example for the last time before an exercise is closed.
    ///
    /// Returns whether [`Self::is_done`] is different now.
    pub fn retry(&mut self) -> bool {
        if self.is_done() {
            return false;
        }
        while self.pending.front_mut().is_some_and(|write| write()) {
            self.pending.pop_front();
        }
        self.is_done()
    }
}

impl fmt::Debug for PersistentWrite {
    fn fmt(&self, formatter: &mut fmt::Formatter<'_>) -> fmt::Result {
        formatter
            .debug_struct("PersistentWrite")
            .field("pending", &self.pending.len())
            .field("due", &self.due)
            .finish()
    }
}

#[cfg(test)]
mod tests {
    use std::sync::{Arc, Mutex};

    use super::*;
    use crate::ffi::lock;

    /// A disk that is full until there is room, and what was written to it.
    #[derive(Clone, Default)]
    struct Disk(Arc<Mutex<(bool, Vec<&'static str>)>>);

    impl Disk {
        fn has_room(&self, has_room: bool) {
            lock(&self.0).0 = has_room;
        }

        fn write(&self, text: &'static str) -> impl FnMut() -> bool + Send + 'static {
            let disk = self.clone();
            move || {
                let mut disk = lock(&disk.0);
                if disk.0 {
                    disk.1.push(text);
                }
                disk.0
            }
        }

        fn content(&self) -> String {
            lock(&self.0).1.join(" ")
        }
    }

    #[test]
    fn a_write_that_works_is_done_at_once() {
        let (disk, mut writes) = (Disk::default(), PersistentWrite::default());
        disk.has_room(true);
        assert!(writes.run(0.0, disk.write("a")));
        assert!(writes.is_done());
        assert!(!writes.tick(100.0) && !writes.retry() && !writes.forget_last());
        assert_eq!("a", disk.content());
    }

    #[test]
    fn failed_writes_are_repeated_in_their_order_every_ten_seconds() {
        let (disk, mut writes) = (Disk::default(), PersistentWrite::default());
        assert!(!writes.run(100.0, disk.write("a")));
        assert!(!writes.run(105.0, disk.write("b")));
        assert!(!writes.is_done());
        assert!(!writes.tick(110.0), "the disk is still full");
        disk.has_room(true);
        assert!(!writes.tick(119.0), "the next attempt is after ten seconds");
        assert_eq!("", disk.content());
        assert!(writes.tick(120.0));
        assert!(writes.is_done());
        assert_eq!("a b", disk.content());
        assert!(!writes.tick(130.0));
        assert_eq!("a b", disk.content(), "nothing is written twice");
    }

    #[test]
    fn only_the_last_write_is_forgotten() {
        let (disk, mut writes) = (Disk::default(), PersistentWrite::default());
        for text in ["a", "b", "c"] {
            writes.run(0.0, disk.write(text));
        }
        assert!(!writes.forget_last());
        disk.has_room(true);
        assert!(writes.retry());
        assert_eq!("a b", disk.content());
        disk.has_room(false);
        writes.run(0.0, disk.write("d"));
        assert!(writes.forget_last() && writes.is_done());
    }

    #[test]
    fn the_last_attempt_does_not_wait() {
        let (disk, mut writes) = (Disk::default(), PersistentWrite::default());
        writes.run(0.0, disk.write("a"));
        assert!(!writes.retry());
        disk.has_room(true);
        assert!(writes.retry());
        assert_eq!("a", disk.content());
    }
}
