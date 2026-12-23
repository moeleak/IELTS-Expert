use std::ops::Range;
use std::sync::Arc;
use std::sync::atomic::{AtomicUsize, Ordering};

use async_trait::async_trait;
use tokio::sync::watch;

use crate::PackError;
use crate::source::HttpFetching;

/// A slow connection: requests wait until the test lets them through.
pub struct SlowFetcher {
    fetcher: Arc<dyn HttpFetching>,
    gate: watch::Sender<Gate>,
    waiting: AtomicUsize,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
enum Gate {
    Open,
    Closed,
    Broken,
}

impl SlowFetcher {
    pub fn new(fetcher: Arc<dyn HttpFetching>) -> Self {
        Self {
            fetcher,
            gate: watch::Sender::new(Gate::Open),
            waiting: AtomicUsize::new(0),
        }
    }

    pub fn hold(&self) {
        self.gate.send_replace(Gate::Closed);
        self.waiting.store(0, Ordering::SeqCst);
    }

    pub fn release(&self) {
        self.gate.send_replace(Gate::Open);
    }

    pub fn break_down(&self) {
        self.gate.send_replace(Gate::Broken);
    }

    /// How many requests have arrived since the connection was held.
    pub fn arrived(&self) -> usize {
        self.waiting.load(Ordering::SeqCst)
    }

    async fn pass(&self) -> Result<(), PackError> {
        self.waiting.fetch_add(1, Ordering::SeqCst);
        let mut gate = self.gate.subscribe();
        match gate.wait_for(|gate| *gate != Gate::Closed).await.as_deref() {
            Ok(Gate::Open) => Ok(()),
            _ => Err(PackError::Network("timed out".into())),
        }
    }
}

#[async_trait]
impl HttpFetching for SlowFetcher {
    async fn fetch_range(
        &self,
        address: &str,
        range: Range<u64>,
        total: Option<u64>,
        progress: &(dyn Fn(u64) + Send + Sync),
    ) -> Result<Vec<u8>, PackError> {
        self.pass().await?;
        let fetcher = &self.fetcher;
        fetcher.fetch_range(address, range, total, progress).await
    }

    async fn fetch(&self, address: &str, limit: u64) -> Result<Vec<u8>, PackError> {
        self.pass().await?;
        self.fetcher.fetch(address, limit).await
    }
}
