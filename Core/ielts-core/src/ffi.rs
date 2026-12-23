//! Types that exist only because Swift and C# use this library.

use std::sync::{Mutex, MutexGuard, PoisonError};

use tokio_util::sync::CancellationToken;
use uuid::Uuid;

use crate::PackError;

/// A whole number that becomes an `Int` in Swift and an `int` in C#: question numbers, counts, indexes and positions in a text.
pub type Num = isize;

uniffi::custom_type!(Num, i64, {
    remote,
    try_lift: |value| Ok(isize::try_from(value)?),
    lower: |value| value as i64,
});

uniffi::custom_type!(Uuid, String, {
    remote,
    try_lift: |value| Ok(Uuid::parse_str(&value)?),
    lower: |value| value.to_string(),
});

/// Stops an asynchronous call. UniFFI doesn't tell a call that its caller gave up, so every long call takes one of these.
#[derive(Debug, Default, uniffi::Object)]
pub struct Cancellation(CancellationToken);

#[uniffi::export]
impl Cancellation {
    #[uniffi::constructor]
    pub fn new() -> Self {
        Self::default()
    }

    pub fn cancel(&self) {
        self.0.cancel();
    }

    pub fn is_cancelled(&self) -> bool {
        self.0.is_cancelled()
    }
}

impl Cancellation {
    pub fn token(&self) -> &CancellationToken {
        &self.0
    }

    /// Ends with [`PackError::Cancelled`] as soon as somebody cancels, and otherwise with the result of the work.
    pub async fn run<T>(
        &self,
        work: impl Future<Output = Result<T, PackError>>,
    ) -> Result<T, PackError> {
        tokio::select! {
            biased;
            () = self.0.cancelled() => Err(PackError::Cancelled),
            result = work => result,
        }
    }
}

/// Does slow work, such as reading a file or checking a long text, without holding up other asynchronous calls.
pub(crate) async fn blocking<T: Send + 'static>(
    work: impl FnOnce() -> Result<T, PackError> + Send + 'static,
) -> Result<T, PackError> {
    match tokio::task::spawn_blocking(work).await {
        Ok(result) => result,
        Err(error) if error.is_cancelled() => Err(PackError::Cancelled),
        // A panic must not reach the apps.
        Err(error) => Err(PackError::Io(error.to_string())),
    }
}

/// Locks a mutex even if another thread panicked while it held it. The state of an exercise is still better than none.
pub(crate) fn lock<T: ?Sized>(mutex: &Mutex<T>) -> MutexGuard<'_, T> {
    mutex.lock().unwrap_or_else(PoisonError::into_inner)
}

#[cfg(test)]
mod tests {
    use std::sync::Arc;

    use super::*;

    #[tokio::test]
    async fn cancelled_work_ends_at_once() {
        let cancellation = Arc::new(Cancellation::new());
        assert_eq!(cancellation.run(async { Ok(1) }).await, Ok(1));
        let waiting = tokio::spawn({
            let cancellation = cancellation.clone();
            async move {
                cancellation
                    .run(std::future::pending::<Result<(), _>>())
                    .await
            }
        });
        cancellation.cancel();
        assert_eq!(waiting.await.unwrap(), Err(PackError::Cancelled));
        assert_eq!(
            cancellation.run(async { Ok(1) }).await,
            Err(PackError::Cancelled)
        );
    }

    #[tokio::test]
    async fn slow_work_that_panics_is_an_error() {
        assert_eq!(blocking(|| Ok(1)).await, Ok(1));
        let result: Result<(), _> = blocking(|| panic!("a mistake")).await;
        assert!(matches!(result, Err(PackError::Io(_))));
    }

    #[test]
    fn locks_work_after_a_panic() {
        let mutex = Mutex::new(1);
        let panics = || {
            let _guard = lock(&mutex);
            panic!("a mistake");
        };
        assert!(std::panic::catch_unwind(std::panic::AssertUnwindSafe(panics)).is_err());
        *lock(&mutex) += 1;
        assert_eq!(*lock(&mutex), 2);
    }
}
