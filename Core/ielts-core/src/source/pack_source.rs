use async_trait::async_trait;

use super::RemotePackSource;
use crate::PackError;
use crate::format::PackEntry;

/// Where the bytes of a pack come from: a local file or the bucket.
#[async_trait]
pub(crate) trait PackSource: Send + Sync {
    fn length(&self) -> u64;

    /// Reads the header or the index. They are there as soon as the source is open.
    async fn read(&self, offset: u64, count: usize) -> Result<Vec<u8>, PackError>;

    /// Reads an entry and checks its CRC.
    async fn load(&self, entry: &PackEntry) -> Result<Vec<u8>, PackError>;

    /// Closes the files. Everything that still reads or downloads ends with [`PackError::Cancelled`]. Dropping the source closes them as well.
    fn close(&self);

    /// Nothing for a local file.
    fn remote(&self) -> Option<&RemotePackSource> {
        None
    }
}
