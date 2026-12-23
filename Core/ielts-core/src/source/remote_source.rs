use std::collections::{HashMap, HashSet};
use std::hash::Hash;
use std::path::{Path, PathBuf};
use std::sync::{Arc, Mutex};
use std::time::Duration;

use async_trait::async_trait;
use futures_util::{StreamExt, TryStreamExt, stream};
use tokio_util::sync::CancellationToken;

use super::local_cache::{LocalCache, is_ledger_complete, ledger_path, partial_path};
use super::{HttpFetching, PackFile, PackSource, files};
use crate::PackError;
use crate::ffi::{blocking, lock};
use crate::format::{PackEntry, PackHeader, PackIndex};

const CHUNK_SIZE: u64 = 8 << 20;
const PARALLEL_DOWNLOADS: usize = 3;

#[derive(Debug, Clone, Copy, PartialEq, Eq, uniffi::Record)]
pub struct DownloadProgress {
    pub received: u64,
    pub total: u64,
}

#[uniffi::export]
impl DownloadProgress {
    pub fn fraction(&self) -> f64 {
        if self.total == 0 {
            1.0
        } else {
            (self.received as f64 / self.total as f64).min(1.0)
        }
    }
}

/// Reads from the bucket on demand. Downloaded entries go into a sparse file as large as the pack, which becomes a complete pack once everything is there.
pub struct RemotePackSource {
    address: String,
    fetcher: Arc<dyn HttpFetching>,
    retry_delay: Duration,
    cache: Arc<Cache>,
    closed: CancellationToken,
}

impl RemotePackSource {
    pub const RETRY_DELAY: Duration = Duration::from_millis(500);

    /// Opens without the network when there is a cache; otherwise downloads the header and tail. The last part of the address is the name of the cache.
    pub async fn open(
        address: String,
        directory: &Path,
        fetcher: Arc<dyn HttpFetching>,
        retry_delay: Duration,
    ) -> Result<Self, PackError> {
        let name = address.rsplit('/').next().unwrap_or_default().to_owned();
        let path = directory.join(&name);
        let directory = directory.to_owned();
        let cache = match blocking(move || LocalCache::open(&directory, &name)).await? {
            Some(cache) => cache,
            None => download_tail(&address, path.clone(), &*fetcher, retry_delay).await?,
        };
        Ok(Self {
            address,
            fetcher,
            retry_delay,
            cache: Arc::new(Cache::new(path, cache)),
            closed: CancellationToken::new(),
        })
    }

    pub fn address(&self) -> &str {
        &self.address
    }

    pub fn downloaded_bytes(&self) -> u64 {
        self.cache.sum(true)
    }

    pub fn missing_bytes(&self) -> u64 {
        self.cache.sum(false)
    }

    pub fn is_available(&self, paths: &[impl AsRef<str>]) -> bool {
        self.cache.has(&lock(&self.cache.present), paths)
    }

    /// Checks several groups of paths at once and returns the names of those fully downloaded, for the library list.
    pub fn available<Name: Eq + Hash>(
        &self,
        groups: impl IntoIterator<Item = (Name, Vec<String>)>,
    ) -> HashSet<Name> {
        let present = lock(&self.cache.present);
        let groups = groups.into_iter();
        let available = groups.filter(|(_, paths)| self.cache.has(&present, paths));
        available.map(|(name, _)| name).collect()
    }

    /// Downloads the given entries in advance, such as the JSON and audio of a unit.
    pub async fn prepare(
        &self,
        paths: &[impl AsRef<str>],
        report: &(dyn Fn(DownloadProgress) + Send + Sync),
    ) -> Result<(), PackError> {
        let positions: Result<_, _> = paths
            .iter()
            .map(|path| self.cache.position(path.as_ref()))
            .collect();
        self.download(positions?, report).await
    }

    /// Downloads everything else. Dropping the future pauses it; calling again resumes.
    pub async fn download_all(
        &self,
        report: &(dyn Fn(DownloadProgress) + Send + Sync),
    ) -> Result<(), PackError> {
        let positions = (0..self.cache.index.entries().len()).collect();
        self.download(positions, report).await
    }

    /// Copies unchanged entries from the cache of an older version.
    pub(super) async fn reuse(&self, old: LocalCache) -> Result<(), PackError> {
        // This may copy the whole pack, so it has to end when nobody waits for it any more.
        let cancellation = CancellationToken::new();
        let _guard = cancellation.clone().drop_guard();
        self.on_disk(move |cache| cache.reuse(&old, &cancellation))
            .await
    }

    async fn download(
        &self,
        positions: Vec<usize>,
        report: &(dyn Fn(DownloadProgress) + Send + Sync),
    ) -> Result<(), PackError> {
        let chunks = self.cache.missing_chunks(positions);
        let meter = Meter::new(chunks.iter().map(Chunk::length).sum(), report);
        if chunks.is_empty() {
            // The file may have been in use when the last part arrived.
            return self.on_disk(Cache::finish).await;
        }
        let downloads = chunks
            .into_iter()
            .map(|chunk| self.download_chunk(chunk, &meter));
        // The first error ends the others.
        let downloads = stream::iter(downloads.collect::<Vec<_>>())
            .buffer_unordered(PARALLEL_DOWNLOADS)
            .try_collect();
        let result = self.closed.run_until_cancelled(downloads).await;
        result.unwrap_or(Err(PackError::Cancelled))
    }

    async fn download_chunk(&self, chunk: Chunk, meter: &Meter<'_>) -> Result<(), PackError> {
        // Another download may have been faster.
        if self.cache.has_all(&chunk.positions) {
            meter.update(chunk.start, chunk.length());
            return Ok(());
        }
        let progress = |bytes| meter.update(chunk.start, bytes);
        retry(self.retry_delay, || async {
            let range = chunk.start..chunk.end;
            let total = Some(self.cache.header.file_length);
            let data = self
                .fetcher
                .fetch_range(&self.address, range, total, &progress)
                .await?;
            let chunk = chunk.clone();
            self.on_disk(move |cache| cache.store(&chunk, &data)).await
        })
        .await
    }

    async fn on_disk<T: Send + 'static>(
        &self,
        work: impl FnOnce(&Cache) -> Result<T, PackError> + Send + 'static,
    ) -> Result<T, PackError> {
        let cache = self.cache.clone();
        blocking(move || work(&cache)).await
    }
}

#[async_trait]
impl PackSource for RemotePackSource {
    fn length(&self) -> u64 {
        self.cache.header.file_length
    }

    async fn read(&self, offset: u64, count: usize) -> Result<Vec<u8>, PackError> {
        let end = offset.checked_add(count as u64);
        let Some(end) = end.filter(|end| *end <= self.length()) else {
            return Err(PackError::Corrupted("the data is truncated".into()));
        };
        if end > PackHeader::SIZE as u64 && offset < self.cache.header.tail_offset {
            let total = Some(self.length());
            let fetcher = &self.fetcher;
            return fetcher
                .fetch_range(&self.address, offset..end, total, &|_| {})
                .await;
        }
        self.on_disk(move |cache| cache.content()?.read(offset, count))
            .await
    }

    async fn load(&self, entry: &PackEntry) -> Result<Vec<u8>, PackError> {
        let position = self.cache.position(&entry.path)?;
        let load = move |cache: &Cache| cache.load(position);
        if let Some(data) = self.on_disk(load).await? {
            return Ok(data);
        }
        self.download(vec![position], &|_| {}).await?;
        self.on_disk(move |cache| cache.content()?.read_entry(cache.entry(position)))
            .await
    }

    fn close(&self) {
        self.closed.cancel();
        lock(&self.cache.files).take();
    }

    fn remote(&self) -> Option<&RemotePackSource> {
        Some(self)
    }
}

/// Begins the cache of a pack that isn't on this computer yet.
async fn download_tail(
    address: &str,
    path: PathBuf,
    fetcher: &dyn HttpFetching,
    retry_delay: Duration,
) -> Result<LocalCache, PackError> {
    let fetch = |start, end, total| {
        retry(retry_delay, move || {
            fetcher.fetch_range(address, start..end, total, &|_| {})
        })
    };
    let head = fetch(0, PackHeader::SIZE as u64, None).await?;
    let header = PackHeader::parse(&head)?;
    let length = header.file_length;
    let tail = fetch(header.tail_offset, length, Some(length)).await?;
    blocking(move || {
        // The header was checked, so the index is at the end of the tail.
        let start = (header.index_offset - header.tail_offset) as usize;
        let index = PackIndex::parse(&tail[start..], &header)?;
        LocalCache::create(&path, &head, header, index, &tail)
    })
    .await
}

/// Repeats what failed because of brief network problems and corrupted transfers up to three times.
async fn retry<T, Work: Future<Output = Result<T, PackError>>>(
    delay: Duration,
    operation: impl Fn() -> Work,
) -> Result<T, PackError> {
    for attempt in 0..3 {
        match operation().await {
            Err(
                PackError::Network(_)
                | PackError::ChecksumMismatch(_)
                | PackError::Http(429 | 500..=599),
            ) => tokio::time::sleep(delay * (1 << attempt)).await,
            result => return result,
        }
    }
    operation().await
}

/// What is on the disk. Its functions wait for the disk and therefore run on threads of their own, except those that only look at `present`.
struct Cache {
    /// Where the pack will be when it is complete.
    path: PathBuf,
    header: PackHeader,
    index: PackIndex,
    /// Locked while something is written, so that nothing is written any more once the files are closed. Lock this before `present`.
    files: Mutex<Option<CacheFiles>>,
    present: Mutex<Vec<bool>>,
}

struct CacheFiles {
    content: Arc<PackFile>,
    /// Nothing when the pack is complete.
    ledger: Option<PackFile>,
}

impl Cache {
    fn new(path: PathBuf, cache: LocalCache) -> Self {
        Self {
            path,
            header: cache.header,
            index: cache.index,
            files: Mutex::new(Some(CacheFiles {
                content: cache.file.into(),
                ledger: cache.ledger,
            })),
            present: Mutex::new(cache.present),
        }
    }

    fn position(&self, path: &str) -> Result<usize, PackError> {
        let position = self.index.position(path);
        position.ok_or_else(|| PackError::EntryNotFound(path.into()))
    }

    fn entry(&self, position: usize) -> &PackEntry {
        &self.index.entries()[position]
    }

    fn has(&self, present: &[bool], paths: &[impl AsRef<str>]) -> bool {
        paths.iter().all(|path| {
            let position = self.index.position(path.as_ref());
            position.is_some_and(|position| present[position])
        })
    }

    fn has_all(&self, positions: &[usize]) -> bool {
        let present = lock(&self.present);
        positions.iter().all(|position| present[*position])
    }

    /// The size of all entries that are there, or of all others.
    fn sum(&self, is_present: bool) -> u64 {
        let present = lock(&self.present);
        let entries = self.index.entries().iter().zip(present.iter());
        entries
            .filter(|(_, present)| **present == is_present)
            .map(|(entry, _)| entry.length)
            .sum()
    }

    /// Neighbouring small files are merged into one request.
    fn missing_chunks(&self, mut positions: Vec<usize>) -> Vec<Chunk> {
        let present = lock(&self.present);
        positions.retain(|position| !present[*position]);
        drop(present);
        // An empty entry begins where the next one does.
        positions.sort_unstable_by_key(|position| {
            let entry = self.entry(*position);
            (entry.offset, entry.length, *position)
        });
        positions.dedup();
        let mut chunks: Vec<Chunk> = Vec::new();
        for position in positions {
            let entry = self.entry(position);
            match chunks.last_mut() {
                Some(last)
                    if entry.offset - last.end < 16 && entry.end() - last.start <= CHUNK_SIZE =>
                {
                    last.positions.push(position);
                    last.end = entry.end();
                }
                _ => chunks.push(Chunk {
                    positions: vec![position],
                    start: entry.offset,
                    end: entry.end(),
                }),
            }
        }
        chunks
    }

    fn content(&self) -> Result<Arc<PackFile>, PackError> {
        let files = lock(&self.files);
        let files = files.as_ref().ok_or(PackError::Cancelled)?;
        Ok(files.content.clone())
    }

    /// Returns nothing when the entry has to be downloaded.
    fn load(&self, position: usize) -> Result<Option<Vec<u8>>, PackError> {
        let content = self.content()?;
        if !self.has_all(&[position]) {
            return Ok(None);
        }
        let entry = self.entry(position);
        let data = content.read_entry(entry);
        match data.and_then(|data| entry.verified(data)) {
            Ok(data) => Ok(Some(data)),
            // A power failure may save the ledger before the data; an entry with a wrong CRC counts as not downloaded.
            Err(_) => {
                let mut files = lock(&self.files);
                let files = files.as_mut().ok_or(PackError::Cancelled)?;
                self.mark(files, position, false)?;
                Ok(None)
            }
        }
    }

    fn store(&self, chunk: &Chunk, data: &[u8]) -> Result<(), PackError> {
        let pieces = chunk.positions.iter().map(|position| {
            let entry = self.entry(*position);
            let start = (entry.offset - chunk.start) as usize;
            (
                *position,
                entry,
                &data[start..start + entry.length as usize],
            )
        });
        for (_, entry, piece) in pieces.clone() {
            entry.verify(piece)?;
        }
        for (position, entry, piece) in pieces {
            self.write(position, entry, piece)?;
        }
        self.finish()
    }

    fn write(&self, position: usize, entry: &PackEntry, data: &[u8]) -> Result<(), PackError> {
        let mut files = lock(&self.files);
        let files = files.as_mut().ok_or(PackError::Cancelled)?;
        files.content.write(data, entry.offset)?;
        self.mark(files, position, true)
    }

    fn mark(&self, files: &CacheFiles, position: usize, value: bool) -> Result<(), PackError> {
        if let Some(ledger) = &files.ledger {
            ledger.write(&[value.into()], (PackHeader::SIZE + position) as u64)?;
        }
        lock(&self.present)[position] = value;
        Ok(())
    }

    fn reuse(&self, old: &LocalCache, cancellation: &CancellationToken) -> Result<(), PackError> {
        for (position, entry) in self.index.entries().iter().enumerate() {
            if cancellation.is_cancelled() {
                return Err(PackError::Cancelled);
            }
            let other = old.index.position(&entry.path);
            let Some(other) = other.filter(|other| old.present[*other]) else {
                continue;
            };
            let candidate = &old.index.entries()[other];
            let is_same = candidate.crc == entry.crc && candidate.length == entry.length;
            if !is_same || self.has_all(&[position]) {
                continue;
            }
            let data = old.file.read_entry(candidate);
            if let Ok(data) = data.and_then(|data| entry.verified(data)) {
                self.write(position, entry, &data)?;
            }
        }
        self.finish()
    }

    /// Gives the file its final name once everything is there. It stays open and readable. With concurrent downloads several tasks can get here.
    fn finish(&self) -> Result<(), PackError> {
        let mut files = lock(&self.files);
        let files = files.as_mut().ok_or(PackError::Cancelled)?;
        let partial = partial_path(&self.path);
        let is_complete = lock(&self.present).iter().all(|present| *present);
        // The files at these paths may be new ones: this pack was deleted while it was open, and is downloaded again.
        if is_complete && partial.is_file() && is_ledger_complete(&self.path)? {
            files::replace(&partial, &self.path)?;
            files.ledger = None;
            files::try_delete(&ledger_path(&self.path));
        }
        Ok(())
    }
}

/// Entries that are downloaded with one request.
#[derive(Debug, Clone)]
struct Chunk {
    positions: Vec<usize>,
    start: u64,
    end: u64,
}

impl Chunk {
    fn length(&self) -> u64 {
        self.end - self.start
    }
}

/// Adds up the progress of parallel requests.
struct Meter<'a> {
    total: u64,
    report: &'a (dyn Fn(DownloadProgress) + Send + Sync),
    /// The bytes of each chunk by its start, and their sum.
    received: Mutex<(HashMap<u64, u64>, u64)>,
}

impl<'a> Meter<'a> {
    fn new(total: u64, report: &'a (dyn Fn(DownloadProgress) + Send + Sync)) -> Self {
        report(DownloadProgress { received: 0, total });
        Self {
            total,
            report,
            received: Mutex::default(),
        }
    }

    /// A request that is repeated starts from the beginning.
    fn update(&self, chunk: u64, bytes: u64) {
        let received = {
            let mut received = lock(&self.received);
            let (chunks, sum) = &mut *received;
            let before = chunks.insert(chunk, bytes).unwrap_or(0);
            *sum = *sum + bytes - before;
            *sum
        };
        let total = self.total;
        (self.report)(DownloadProgress { received, total });
    }
}
