use async_trait::async_trait;

use crate::PackError;
use crate::format::PackEntry;

/// Where the bytes of a pack come from: a local file or the bucket.
#[async_trait]
pub trait PackSource: Send + Sync {
    fn length(&self) -> u64;

    async fn read(&self, offset: u64, count: usize) -> Result<Vec<u8>, PackError>;

    /// Reads an entry and checks its CRC.
    async fn load(&self, entry: &PackEntry) -> Result<Vec<u8>, PackError>;
}
