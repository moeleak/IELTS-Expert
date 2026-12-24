use std::fs;

use super::*;
use crate::PackError;
use crate::testing::{file_names, manifest, media, write_pack};

fn corrupted(reason: &str) -> PackError {
    PackError::Corrupted(reason.into())
}

#[test]
fn crc_matches_known_vectors() {
    assert_eq!(crc32fast::hash(b"123456789"), 0xCBF4_3926);
    assert_eq!(crc32fast::hash(b""), 0);
}

#[tokio::test]
async fn written_pack_is_read_again() {
    let directory = tempfile::tempdir().unwrap();
    let file = directory.path().join("a.ieltspack");
    let header = write_pack(&file, "7", None);
    let reader = PackReader::open_file(&file).await.unwrap();
    assert_eq!(*reader.header(), header);
    assert_eq!(*reader.manifest(), manifest("7"));
    assert!(reader.catalog().await.unwrap().exams.is_empty());
    assert_eq!(reader.data("media/a.mp3").await.unwrap(), media(1, 5000));
    assert_eq!(reader.data("media/b.png").await.unwrap(), media(2, 33));
    let entries = reader.index().entries();
    assert!(entries.iter().all(|entry| entry.offset % 16 == 0));
    assert!(reader.entry(path::CATALOG).unwrap().offset >= header.tail_offset);
    assert_eq!(
        reader.data("nope").await,
        Err(PackError::EntryNotFound("nope".into()))
    );
    assert_eq!(file_names(directory.path()), ["a.ieltspack"]);
}

#[test]
fn abandoned_writer_leaves_nothing_behind() {
    let directory = tempfile::tempdir().unwrap();
    let mut writer = PackWriter::new(directory.path().join("a.ieltspack")).unwrap();
    writer.add(&[1], "x", PackEntryKind::Other).unwrap();
    assert_eq!(file_names(directory.path()).len(), 1);
    drop(writer);
    assert!(file_names(directory.path()).is_empty());
}

#[test]
fn unsafe_paths_are_rejected() {
    let directory = tempfile::tempdir().unwrap();
    let mut writer = PackWriter::new(directory.path().join("a.ieltspack")).unwrap();
    let long = "a".repeat(1025);
    for path in [
        "",
        "/etc/passwd",
        "../x",
        "a/../b",
        "a//b",
        "a/./b",
        "a\\b",
        "a/",
        "a\0b",
        &long,
    ] {
        assert_eq!(
            writer.add(&[], path, PackEntryKind::Other),
            Err(PackError::InvalidPath(path.into()))
        );
    }
    writer.add(&[], &long[1..], PackEntryKind::Other).unwrap();
}

#[test]
fn duplicate_paths_are_rejected() {
    let directory = tempfile::tempdir().unwrap();
    let mut writer = PackWriter::new(directory.path().join("a.ieltspack")).unwrap();
    writer.add(&[], "x", PackEntryKind::Other).unwrap();
    let duplicate = PackError::DuplicatePath("x".into());
    assert_eq!(
        writer.add(&[], "x", PackEntryKind::Other),
        Err(duplicate.clone())
    );
    let index = PackIndex::new(vec![
        entry("x", 64, 1),
        entry("y", 80, 1),
        entry("x", 96, 1),
    ]);
    assert_eq!(index.unwrap_err(), duplicate);
}

/// Changes the file, opens it again and returns the error.
async fn error_after(change: impl FnOnce(&mut Vec<u8>)) -> Option<PackError> {
    let directory = tempfile::tempdir().unwrap();
    let file = directory.path().join("a.ieltspack");
    write_pack(&file, "1", None);
    let mut data = fs::read(&file).unwrap();
    change(&mut data);
    fs::write(&file, data).unwrap();
    match PackReader::open_file(&file).await {
        Ok(reader) => reader.data("media/a.mp3").await.err(),
        Err(error) => Some(error),
    }
}

#[tokio::test]
async fn damage_is_detected() {
    assert_eq!(error_after(|_| {}).await, None);
    assert_eq!(
        error_after(|data| *data = b"hello".into()).await,
        Some(PackError::NotAPack)
    );
    assert_eq!(
        error_after(|data| *data = vec![0; 500]).await,
        Some(PackError::NotAPack)
    );
    assert_eq!(
        error_after(|data| data[8] = 2).await,
        Some(PackError::UnsupportedVersion { major: 2, minor: 0 })
    );
    assert_eq!(
        error_after(|data| data[20] ^= 1).await,
        Some(corrupted("the header checksum doesn’t match"))
    );
    assert_eq!(
        error_after(|data| data[100] ^= 1).await,
        Some(PackError::ChecksumMismatch("media/a.mp3".into()))
    );
    assert_eq!(
        error_after(|data| *data.iter_mut().nth_back(2).unwrap() ^= 1).await,
        Some(corrupted("the index checksum doesn’t match"))
    );
    assert_eq!(
        error_after(|data| data.push(0)).await,
        Some(corrupted(
            "the file length is wrong, so the download may be incomplete"
        ))
    );
}

#[tokio::test]
async fn every_truncation_is_an_error_and_not_a_crash() {
    let directory = tempfile::tempdir().unwrap();
    let file = directory.path().join("a.ieltspack");
    write_pack(&file, "1", Some(&[("media/a.mp3", media(1, 40))]));
    let data = fs::read(&file).unwrap();
    for length in 0..data.len() {
        fs::write(&file, &data[..length]).unwrap();
        assert!(PackReader::open_file(&file).await.is_err(), "{length}");
    }
}

#[tokio::test]
async fn unreadable_content_is_named() {
    let directory = tempfile::tempdir().unwrap();
    let file = directory.path().join("a.ieltspack");
    write_pack(&file, "1", Some(&[("units/a.json", b"{}".into())]));
    let reader = PackReader::open_file(&file).await.unwrap();
    assert_eq!(
        reader.exam("a").await,
        Err(corrupted("can’t parse units/a.json"))
    );
    let missing = directory.path().join("b.ieltspack");
    let Err(PackError::Io(reason)) = PackReader::open_file(&missing).await else {
        panic!("opened a missing file");
    };
    assert!(reason.contains("b.ieltspack"), "{reason}");
}

fn entry(path: &str, offset: u64, length: u64) -> PackEntry {
    PackEntry {
        path: path.into(),
        kind: PackEntryKind::Other,
        crc: 0,
        offset,
        length,
    }
}

/// An index with a valid checksum but malicious content.
#[test]
fn forged_indexes_are_rejected() {
    fn encode(entries: &[PackEntry]) -> Vec<u8> {
        let records = entries
            .iter()
            .flat_map(|entry| PackIndex::new(vec![entry.clone()]).unwrap().encode());
        records.collect()
    }
    fn parse(data: &[u8], entry_count: u32) -> Result<PackIndex, PackError> {
        let header = PackHeader {
            minor: 0,
            flags: 0,
            index_offset: 1000,
            index_length: data.len() as u64,
            file_length: 1000 + data.len() as u64,
            index_crc: crc32fast::hash(data),
            entry_count,
            tail_offset: 64,
        };
        PackIndex::parse(data, &header)
    }
    let rejects = |entries: &[PackEntry], expected: PackError| {
        let count = entries.len() as u32;
        assert_eq!(parse(&encode(entries), count).unwrap_err(), expected);
    };

    let valid = [entry("a", 64, 10), entry("b", 80, 10)];
    assert_eq!(parse(&encode(&valid), 2).unwrap().entries(), valid);
    rejects(
        &[entry("a", 64, 32), entry("b", 80, 10)],
        corrupted("overlapping entry: b"),
    );
    for (offset, length) in [
        (990, 20),
        // The sum overflows.
        (u64::MAX - 1, 10),
        (64, u64::MAX - 1),
        (0, 10),
    ] {
        rejects(
            &[entry("a", offset, length)],
            corrupted("entry out of bounds: a"),
        );
    }
    for path in ["a", "b"] {
        rejects(
            &[entry(path, 64, 1), entry("a", 80, 1)],
            corrupted("the index is not sorted by path"),
        );
    }
    rejects(
        &[entry("../a", 64, 1)],
        PackError::InvalidPath("../a".into()),
    );
    let one = encode(&[entry("a", 64, 1)]);
    assert_eq!(
        parse(&one, u32::MAX).unwrap_err(),
        corrupted("the number of index entries is invalid")
    );
    assert_eq!(
        parse(&encode(&valid), 1).unwrap_err(),
        corrupted("there is extra data after the index")
    );
    let changed = |position: usize, value| {
        let mut data = one.clone();
        data[position] = value;
        parse(&data, 1)
    };
    assert_eq!(
        changed(0, 9).unwrap().entries()[0].kind,
        PackEntryKind::Other
    );
    assert_eq!(changed(1, 1).unwrap_err(), corrupted("unknown encoding 1"));
    assert_eq!(
        changed(2, 2).unwrap_err(),
        corrupted("the data is truncated")
    );
    assert_eq!(
        changed(24, 0xFF).unwrap_err(),
        corrupted("an index path is not valid text")
    );
}

const HEADER: PackHeader = PackHeader {
    minor: 0,
    flags: 0,
    index_offset: 100,
    index_length: 24,
    file_length: 124,
    index_crc: 0,
    entry_count: 1,
    tail_offset: 64,
};

#[test]
fn forged_headers_are_rejected() {
    let change = |position: usize, value: u64| {
        let mut data = HEADER.encode();
        data[position..position + 8].copy_from_slice(&value.to_le_bytes());
        let checksum = crc32fast::hash(&data[..60]);
        data[60..].copy_from_slice(&checksum.to_le_bytes());
        PackHeader::parse(&data)
    };
    assert_eq!(change(48, 64), Ok(HEADER));
    for (position, value) in [
        (16, 99),
        (16, u64::MAX - 23),
        (24, u64::MAX),
        (32, 125),
        (32, u64::MAX),
        (48, 63),
        (48, 101),
    ] {
        assert_eq!(
            change(position, value),
            Err(corrupted("an offset in the header is invalid")),
            "{value} at {position}"
        );
    }
    assert_eq!(
        PackHeader::parse(&HEADER.encode()[..63]),
        Err(corrupted("the header is incomplete"))
    );
}

#[test]
fn newer_minor_version_still_opens() {
    let header = PackHeader { minor: 9, ..HEADER };
    assert_eq!(PackHeader::parse(&header.encode()), Ok(header));
}

/// In UTF-16 order the second path would come first.
#[test]
fn paths_are_sorted_by_their_bytes() {
    let index = PackIndex::new(vec![entry("😀", 64, 0), entry("\u{FFE5}", 64, 0)]).unwrap();
    assert_eq!(index.entries()[0].path, "\u{FFE5}");
    assert_eq!(index.position("😀"), Some(1));
    assert_eq!(index.get("a"), None);
}
