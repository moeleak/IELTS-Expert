use std::fmt;
use std::sync::OnceLock;

type Tell<T> = Box<dyn Fn(T) + Send + Sync>;

/// The exercise that owns a player or a session and has to know about its changes.
///
/// It locks itself when it hears of one, so it must only be told when no lock is held any more. Several threads may tell it at once and in any order, so it has to look at the owner instead of relying on what was true at the time of the change.
pub(super) struct Listener<T>(OnceLock<Tell<T>>);

impl<T> Listener<T> {
    /// Only the first one counts.
    pub fn set(&self, tell: impl Fn(T) + Send + Sync + 'static) {
        let _ = self.0.set(Box::new(tell));
    }

    pub fn tell(&self, changes: T) {
        if let Some(tell) = self.0.get() {
            tell(changes);
        }
    }
}

impl<T> Default for Listener<T> {
    fn default() -> Self {
        Self(OnceLock::new())
    }
}

impl<T> fmt::Debug for Listener<T> {
    fn fmt(&self, formatter: &mut fmt::Formatter<'_>) -> fmt::Result {
        formatter.write_str("Listener")
    }
}
