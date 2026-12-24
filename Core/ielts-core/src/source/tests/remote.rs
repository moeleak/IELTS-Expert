use std::fs::{self, File};
use std::io::{Seek, SeekFrom, Write};
use std::path::PathBuf;
use std::sync::{Arc, Mutex};

use tokio::sync::Notify;

use crate::PackError;
use crate::ffi::lock;
use crate::format::{PackReader, path};
use crate::source::local_cache::LocalCache;
use crate::source::{DownloadProgress, FilePackSource, PackSource, RemotePackSource};
use crate::testing::{Bucket, Fault, HeldFile, media, open_files, write_pack};

/// Twelve small sounds.
pub(super) fn sounds() -> Vec<(String, Vec<u8>)> {
    let sounds = (0..12).map(|number: u64| {
        let data = media(number, 1000 + number as usize * 7);
        (format!("media/{number:02}.mp3"), data)
    });
    sounds.collect()
}

/// Every one is larger than half the merge limit, so each needs its own request.
fn large_sounds(count: u64) -> Vec<(String, Vec<u8>)> {
    let sounds =
        (0..count).map(|number| (format!("media/{number}.mp3"), media(number, LARGE as usize)));
    sounds.collect()
}

const LARGE: u64 = 5 << 20;

async fn open(bucket: &Bucket) -> PackReader {
    let source = bucket.open("1").await;
    PackReader::open(Arc::new(source)).await.unwrap()
}

fn remote(reader: &PackReader) -> &RemotePackSource {
    reader.source().remote().unwrap()
}

impl RemotePackSource {
    pub(super) fn is_available(&self, paths: &[impl ToString]) -> bool {
        let paths = paths.iter().map(ToString::to_string).collect();
        !self.available([((), paths)]).is_empty()
    }
}

fn is_same_as_original(bucket: &Bucket) -> bool {
    let name = "pack-1.ieltspack";
    let original = fs::read(bucket.file(name)).unwrap();
    original == fs::read(bucket.downloads().join(name)).unwrap()
}

fn no_report(_: DownloadProgress) {}

#[tokio::test]
async fn opens_with_two_requests_and_caches_entries() {
    let bucket = Bucket::new();
    let sounds = sounds();
    bucket.publish("1", &sounds);
    let reader = open(&bucket).await;
    reader.catalog().await.unwrap();
    // Header and tail
    assert_eq!(bucket.server.requests().len(), 2);
    assert!(remote(&reader).is_available(&[path::CATALOG]));
    assert!(!remote(&reader).is_available(&["media/03.mp3"]));
    for _ in 0..2 {
        assert_eq!(reader.data("media/03.mp3").await.unwrap(), sounds[3].1);
    }
    assert_eq!(bucket.server.requests().len(), 1);
    drop(reader);

    // Reopened offline: cached content works, the rest reports a network error.
    bucket.server.fail(Fault::Status(503));
    let again = open(&bucket).await;
    assert_eq!(again.data("media/03.mp3").await.unwrap(), sounds[3].1);
    assert_eq!(again.data("media/04.mp3").await, Err(PackError::Http(503)));
    // The first attempt and three more
    assert_eq!(bucket.server.requests().len(), 4);
}

#[tokio::test]
async fn preparing_reports_progress_and_merges_neighbours() {
    let bucket = Bucket::new();
    bucket.publish("1", &sounds());
    let source = bucket.open("1").await;
    bucket.server.requests();
    let seen = Mutex::new(Vec::new());
    let paths = ["media/02.mp3", "media/01.mp3", "media/09.mp3"];
    source
        .prepare(&paths, &|progress| lock(&seen).push(progress))
        .await
        .unwrap();
    assert_eq!(bucket.server.requests().len(), 2);
    let seen = seen.into_inner().unwrap();
    let last = seen.last().unwrap();
    assert_eq!(seen[0].received, 0);
    assert_eq!((last.received, last.fraction()), (last.total, 1.0));
    assert!(seen.is_sorted_by_key(|progress| progress.received));
    assert!(source.is_available(&paths));

    let group = |paths: &[&str]| paths.iter().copied().map(String::from).collect();
    let groups = [
        ("x", group(&["media/01.mp3", "media/09.mp3"])),
        ("y", group(&["media/01.mp3", "media/03.mp3"])),
        ("z", group(&["missing"])),
    ];
    assert_eq!(source.available(groups), ["x"].into());
    assert_eq!(
        source.prepare(&["missing"], &no_report).await,
        Err(PackError::EntryNotFound("missing".into()))
    );
}

#[tokio::test]
async fn a_full_download_equals_the_original() {
    let bucket = Bucket::new();
    let sounds = sounds();
    bucket.publish("1", &sounds);
    let reader = open(&bucket).await;
    reader.data("media/05.mp3").await.unwrap();
    remote(&reader).download_all(&no_report).await.unwrap();
    assert_eq!(remote(&reader).missing_bytes(), 0);
    assert_eq!(bucket.downloaded_files(), ["pack-1.ieltspack"]);
    // The file has a new name, and the open reader still works.
    assert_eq!(reader.data("media/05.mp3").await.unwrap(), sounds[5].1);
    assert!(is_same_as_original(&bucket));
}

#[tokio::test]
async fn empty_entries_are_downloaded_with_their_neighbours() {
    let bucket = Bucket::new();
    let sounds = [
        ("media/b.mp3".into(), vec![]),
        ("media/a.mp3".into(), media(1, 100)),
        ("media/c.mp3".into(), vec![]),
    ];
    bucket.publish("1", &sounds);
    let reader = open(&bucket).await;
    let entry = |path| reader.entry(path).unwrap();
    assert_eq!(entry("media/a.mp3").offset, entry("media/b.mp3").offset);
    remote(&reader).download_all(&no_report).await.unwrap();
    assert_eq!(bucket.server.requests().len(), 3);
    for (path, data) in sounds {
        assert_eq!(reader.data(&path).await.unwrap(), data);
    }
    assert!(is_same_as_original(&bucket));
}

#[tokio::test]
async fn resumes_after_an_interruption() {
    let bucket = Bucket::new();
    bucket.publish("1", &large_sounds(4));
    let source = bucket.open("1").await;
    let paths = ["media/0.mp3", "media/2.mp3"];
    source.prepare(&paths, &no_report).await.unwrap();
    bucket.server.fail(Fault::Truncate);
    let result = source.download_all(&no_report).await;
    assert!(matches!(result, Err(PackError::Network(_))));
    drop(source);

    bucket.server.recover();
    bucket.server.requests();
    let source = bucket.open("1").await;
    source.download_all(&no_report).await.unwrap();
    // Only fetches 1 and 3; reopening doesn't request the header again. The server may notice only now that a cancelled download had asked for one of them.
    let requests = bucket.server.requests();
    let mut ranges: Vec<_> = requests.iter().map(|request| request.range()).collect();
    ranges.sort_unstable();
    ranges.dedup();
    assert_eq!(ranges.len(), 2);
    for range in ranges {
        let (first, last) = range.unwrap();
        assert_eq!(last - first + 1, LARGE as usize);
    }
    assert!(is_same_as_original(&bucket));
}

#[tokio::test]
async fn cancelling_keeps_what_is_downloaded() {
    let bucket = Bucket::new();
    bucket.publish("1", &large_sounds(8));
    let source = bucket.open("1").await;
    let pause = Notify::new();
    // Three files are downloaded at a time, so the first one is complete when a fourth one has begun.
    let report = |progress: DownloadProgress| {
        if progress.received > 3 * LARGE {
            pause.notify_one();
        }
    };
    tokio::select! {
        biased;
        () = pause.notified() => {}
        result = source.download_all(&report) => panic!("not cancelled: {result:?}"),
    }
    let missing = source.missing_bytes();
    assert!(missing > 0 && missing <= 7 * LARGE, "{missing}");
    source.download_all(&no_report).await.unwrap();
    assert_eq!(source.missing_bytes(), 0);
    assert!(is_same_as_original(&bucket));
}

#[tokio::test]
async fn brief_faults_are_retried() {
    let bucket = Bucket::new();
    let sounds = sounds();
    bucket.publish("1", &sounds);
    let reader = open(&bucket).await;
    let faults = [
        Fault::Status(503),
        Fault::Status(429),
        Fault::Truncate,
        Fault::Corrupt,
    ];
    for ((path, data), fault) in sounds.iter().zip(faults) {
        bucket.server.fail_times(fault, 3);
        assert_eq!(reader.data(path).await.unwrap(), *data);
    }
    bucket.server.fail(Fault::Corrupt);
    let path = "media/08.mp3";
    let error = PackError::ChecksumMismatch(path.into());
    assert_eq!(reader.data(path).await, Err(error));
    assert!(!remote(&reader).is_available(&[path]));
}

#[tokio::test]
async fn permanent_faults_fail_at_once() {
    let bucket = Bucket::new();
    bucket.publish("1", &[("media/big.mp3".into(), media(1, 30 << 20))]);
    let reader = open(&bucket).await;
    bucket.server.requests();
    for (fault, error) in [
        (Fault::IgnoreRange, PackError::RangeNotSupported),
        (Fault::WrongPart, PackError::RangeNotSupported),
        (Fault::WrongTotal, PackError::RemoteChanged),
        (Fault::Status(404), PackError::Http(404)),
    ] {
        bucket.server.fail(fault);
        assert_eq!(reader.data("media/big.mp3").await, Err(error));
        assert_eq!(bucket.server.requests().len(), 1);
    }
}

#[tokio::test]
async fn a_damaged_cache_is_downloaded_again() {
    let bucket = Bucket::new();
    let sounds = sounds();
    bucket.publish("1", &sounds);
    let reader = open(&bucket).await;
    let offset = reader.entry("media/02.mp3").unwrap().offset;
    reader.data("media/02.mp3").await.unwrap();
    drop(reader);

    let partial = bucket.downloads().join("pack-1.ieltspack.partial");
    let mut file = File::options().write(true).open(&partial).unwrap();
    file.seek(SeekFrom::Start(offset)).unwrap();
    file.write_all(&[0; 100]).unwrap();
    drop(file);
    let reader = open(&bucket).await;
    assert_eq!(reader.data("media/02.mp3").await.unwrap(), sounds[2].1);
    drop(reader);

    fs::write(&partial, "junk").unwrap();
    let reader = open(&bucket).await;
    assert_eq!(reader.data("media/02.mp3").await.unwrap(), sounds[2].1);
}

/// A cache that can't be read for a moment must not count as a missing one, which would be downloaded again.
#[tokio::test]
async fn a_held_cache_is_not_missing() {
    let bucket = Bucket::new();
    bucket.publish("1", &sounds());
    drop(bucket.open("1").await);
    let open = || LocalCache::open(&bucket.downloads(), "pack-1.ieltspack");
    for suffix in ["partial", "have"] {
        let file = format!("pack-1.ieltspack.{suffix}");
        let Some(held) = HeldFile::new(bucket.downloads().join(file)) else {
            return;
        };
        assert!(matches!(open(), Err(PackError::Io(_))));
        drop(held);
        assert!(open().unwrap().is_some());
    }
}

/// Later versions of the format may use what is reserved today.
#[tokio::test]
async fn a_newer_header_stays_as_it_is() {
    let bucket = Bucket::new();
    bucket.publish("1", &sounds());
    let original = bucket.file("pack-1.ieltspack");
    let mut pack = fs::read(&original).unwrap();
    pack[10] = 9;
    pack[56..60].copy_from_slice(b"new!");
    let checksum = crc32fast::hash(&pack[..60]);
    pack[60..64].copy_from_slice(&checksum.to_le_bytes());
    fs::write(&original, pack).unwrap();

    let source = bucket.open("1").await;
    source.prepare(&["media/03.mp3"], &no_report).await.unwrap();
    drop(source);
    let source = bucket.open("1").await;
    assert!(source.is_available(&["media/03.mp3"]));
    source.download_all(&no_report).await.unwrap();
    assert!(is_same_as_original(&bucket));
}

/// An exercise may still read from a pack that was deleted and is downloaded again.
#[tokio::test]
async fn a_deleted_cache_does_not_complete_the_new_one() {
    let bucket = Bucket::new();
    let sounds = sounds();
    bucket.publish("1", &sounds);
    let old = open(&bucket).await;
    let (last, others) = sounds.split_last().unwrap();
    let others: Vec<_> = others.iter().map(|(path, _)| path).collect();
    remote(&old).prepare(&others, &no_report).await.unwrap();
    for file in bucket.downloaded_files() {
        fs::remove_file(bucket.downloads().join(file)).unwrap();
    }

    let new = open(&bucket).await;
    assert_eq!(old.data(&last.0).await.unwrap(), last.1);
    assert_eq!(remote(&old).missing_bytes(), 0);
    assert_eq!(
        bucket.downloaded_files(),
        ["pack-1.ieltspack.have", "pack-1.ieltspack.partial"]
    );
    remote(&new).download_all(&no_report).await.unwrap();
    assert!(is_same_as_original(&bucket));
}

/// Two exercises may need the same sound, and the full download too.
#[tokio::test]
async fn several_downloads_of_the_same_entries_get_along() {
    let bucket = Bucket::new();
    let sounds = sounds();
    bucket.publish("1", &sounds);
    let reader = open(&bucket).await;
    let source = remote(&reader);
    let results = tokio::join!(
        reader.data("media/07.mp3"),
        source.download_all(&no_report),
        reader.data("media/07.mp3"),
        source.download_all(&no_report),
    );
    assert_eq!(results.0.as_ref(), Ok(&sounds[7].1));
    assert_eq!(results.2.as_ref(), Ok(&sounds[7].1));
    assert_eq!((results.1, results.3), (Ok(()), Ok(())));
    assert_eq!(bucket.downloaded_files(), ["pack-1.ieltspack"]);
    assert!(is_same_as_original(&bucket));
}

/// For example because a virus scanner checked the file at that moment.
#[cfg(unix)]
#[tokio::test]
async fn a_finished_file_that_could_not_be_renamed_gets_its_name_later() {
    let bucket = Bucket::new();
    bucket.publish("1", &sounds());
    let source = bucket.open("1").await;
    // A folder can't be replaced by a file.
    let obstacle = bucket.downloads().join("pack-1.ieltspack");
    fs::create_dir(&obstacle).unwrap();
    let result = source.download_all(&no_report).await;
    assert!(matches!(result, Err(PackError::Io(_))));
    assert_eq!(source.missing_bytes(), 0);
    fs::remove_dir(&obstacle).unwrap();
    source.download_all(&no_report).await.unwrap();
    assert_eq!(bucket.downloaded_files(), ["pack-1.ieltspack"]);
    assert!(is_same_as_original(&bucket));
}

#[tokio::test]
async fn closing_ends_downloads_and_keeps_what_is_there() {
    let bucket = Bucket::new();
    bucket.publish("1", &large_sounds(4));
    let reader = open(&bucket).await;
    let source = remote(&reader);
    bucket.server.fail(Fault::Stall);
    let has_begun = Notify::new();
    let report = |progress: DownloadProgress| {
        if progress.received > 0 {
            has_begun.notify_one();
        }
    };
    let (result, ()) = tokio::join!(source.download_all(&report), async {
        has_begun.notified().await;
        reader.source().close();
    });
    assert_eq!(result, Err(PackError::Cancelled));
    assert_eq!(reader.catalog().await, Err(PackError::Cancelled));
    let result = reader.data("media/0.mp3").await;
    assert_eq!(result, Err(PackError::Cancelled));

    // Somebody else can delete or change the files although the reader still exists.
    assert_eq!(open_files(&bucket.downloads()), 0);
    bucket.server.recover();
    let again = bucket.open("1").await;
    again.download_all(&no_report).await.unwrap();
    assert!(is_same_as_original(&bucket));
}

#[tokio::test]
async fn a_closed_file_is_cancelled() {
    let directory = tempfile::tempdir().unwrap();
    let file: PathBuf = directory.path().join("a.ieltspack");
    write_pack(&file, "1", None);
    let source = FilePackSource::open(&file).unwrap();
    assert!(source.remote().is_none());
    let reader = PackReader::open(Arc::new(source)).await.unwrap();
    reader.data("media/a.mp3").await.unwrap();
    reader.source().close();
    let result = reader.data("media/a.mp3").await;
    assert_eq!(result, Err(PackError::Cancelled));
    assert_eq!(open_files(directory.path()), 0);
}

#[test]
fn progress_is_a_fraction() {
    let fraction = |received, total| DownloadProgress { received, total }.fraction();
    assert_eq!(fraction(0, 0), 1.0);
    assert_eq!(fraction(1, 4), 0.25);
    assert_eq!(fraction(5, 4), 1.0);
}
