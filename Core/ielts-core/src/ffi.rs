//! Types that exist only because Swift and C# use this library.

use std::io;
use std::sync::{Arc, Mutex, MutexGuard, OnceLock, PoisonError};

use tokio::runtime::{Builder, Runtime};
use tokio::task::JoinError;
use tokio_util::sync::CancellationToken;
use tokio_util::task::AbortOnDropHandle;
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
        let result = unless_cancelled(&self.0, work).await;
        result.unwrap_or(Err(PackError::Cancelled))
    }
}

/// Drops the work as soon as somebody cancels. Unlike [`CancellationToken::run_until_cancelled`] it looks at the token first: work whose steps are all ready goes on for long without a pause.
pub(crate) async fn unless_cancelled<T>(
    token: &CancellationToken,
    work: impl Future<Output = T>,
) -> Option<T> {
    tokio::select! {
        biased;
        () = token.cancelled() => None,
        result = work => Some(result),
    }
}

/// The threads for all asynchronous work of the library. The process has no other runtime.
pub(crate) fn runtime() -> Result<&'static Runtime, PackError> {
    static RUNTIME: OnceLock<io::Result<Runtime>> = OnceLock::new();
    let runtime = RUNTIME.get_or_init(|| {
        Builder::new_multi_thread()
            // They mostly wait for the network. Files are read on other threads.
            .worker_threads(2)
            .thread_name("ielts-core")
            .enable_all()
            .build()
    });
    // The system can only refuse to start another thread.
    runtime
        .as_ref()
        .map_err(|error| PackError::Io(error.to_string()))
}

/// The body of every asynchronous function that the apps call. Swift and C# may poll such a function on the thread of the interface, so the work itself happens on the threads of the library.
///
/// The work stops when somebody cancels it, and when the returned future is dropped.
pub(crate) async fn call<T: Send + 'static>(
    cancellation: Option<Arc<Cancellation>>,
    work: impl Future<Output = Result<T, PackError>> + Send + 'static,
) -> Result<T, PackError> {
    let task = runtime()?.spawn(async move {
        match cancellation {
            Some(cancellation) => cancellation.run(work).await,
            None => work.await,
        }
    });
    AbortOnDropHandle::new(task)
        .await
        .unwrap_or_else(|error| Err(failure(&error)))
}

/// Does slow work, such as reading a file or checking a long text, without holding up other asynchronous calls. It runs to its end even if nobody waits for it any more.
pub(crate) async fn blocking<T: Send + 'static>(
    work: impl FnOnce() -> Result<T, PackError> + Send + 'static,
) -> Result<T, PackError> {
    let task = tokio::task::spawn_blocking(work);
    task.await.unwrap_or_else(|error| Err(failure(&error)))
}

/// A panic must not reach the apps.
fn failure(error: &JoinError) -> PackError {
    if error.is_cancelled() {
        PackError::Cancelled
    } else {
        PackError::Io(error.to_string())
    }
}

/// Locks a mutex even if another thread panicked while it held it. The state of an exercise is still better than none.
pub(crate) fn lock<T: ?Sized>(mutex: &Mutex<T>) -> MutexGuard<'_, T> {
    mutex.lock().unwrap_or_else(PoisonError::into_inner)
}

#[cfg(test)]
mod tests {
    use std::pin::pin;
    use std::sync::mpsc;
    use std::task::{Context, Poll, Wake, Waker};
    use std::thread;
    use std::time::Duration;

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
    fn calls_run_on_the_threads_of_the_library() {
        // Without a runtime, as when Swift or C# waits for the call.
        let result = wait(call(None, async {
            tokio::time::sleep(Duration::from_millis(1)).await;
            Ok(thread::current().name().map(String::from))
        }));
        assert_eq!(result, Ok(Some("ielts-core".into())));
        let result: Result<(), _> = wait(call(None, async { panic!("a mistake") }));
        assert!(matches!(result, Err(PackError::Io(_))));
    }

    #[test]
    fn calls_end_when_they_are_cancelled_or_dropped() {
        let cancellation = Arc::new(Cancellation::new());
        let (guard, dropped) = mpsc::channel::<()>();
        let work = |guard: mpsc::Sender<()>| async move {
            let _guard = guard;
            std::future::pending::<Result<(), _>>().await
        };
        let waiting = thread::spawn({
            let (cancellation, guard) = (cancellation.clone(), guard.clone());
            move || wait(call(Some(cancellation), work(guard)))
        });
        cancellation.cancel();
        assert_eq!(waiting.join().unwrap(), Err(PackError::Cancelled));

        let mut call = Box::pin(call(None, work(guard)));
        let mut context = Context::from_waker(Waker::noop());
        assert!(call.as_mut().poll(&mut context).is_pending());
        drop(call);
        // Both pieces of work are gone, so nobody can send any more.
        let error = dropped.recv_timeout(Duration::from_secs(10));
        assert_eq!(error, Err(mpsc::RecvTimeoutError::Disconnected));
    }

    /// Waits for a future without a runtime.
    fn wait<T>(future: impl Future<Output = T>) -> T {
        struct Unpark(thread::Thread);
        impl Wake for Unpark {
            fn wake(self: Arc<Self>) {
                self.0.unpark();
            }
        }
        let waker = Arc::new(Unpark(thread::current())).into();
        let mut future = pin!(future);
        loop {
            match future.as_mut().poll(&mut Context::from_waker(&waker)) {
                Poll::Ready(result) => return result,
                Poll::Pending => thread::park(),
            }
        }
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
