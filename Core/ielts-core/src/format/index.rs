use super::header::bytes_at;
use super::{PackHeader, path};
use crate::PackError;

#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash)]
#[repr(u8)]
pub enum PackEntryKind {
    Json = 0,
    Audio = 1,
    Image = 2,
    Other = 255,
}

impl From<u8> for PackEntryKind {
    fn from(value: u8) -> Self {
        match value {
            0 => Self::Json,
            1 => Self::Audio,
            2 => Self::Image,
            _ => Self::Other,
        }
    }
}

#[derive(Debug, Clone, PartialEq, Eq)]
pub struct PackEntry {
    pub path: String,
    pub kind: PackEntryKind,
    pub crc: u32,
    pub offset: u64,
    pub length: u64,
}

impl PackEntry {
    pub fn end(&self) -> u64 {
        self.offset + self.length
    }

    /// Returns the content if it passes the CRC check.
    pub fn verified(&self, data: Vec<u8>) -> Result<Vec<u8>, PackError> {
        self.verify(&data)?;
        Ok(data)
    }

    pub fn verify(&self, data: &[u8]) -> Result<(), PackError> {
        if data.len() as u64 == self.length && crc32fast::hash(data) == self.crc {
            Ok(())
        } else {
            Err(PackError::ChecksumMismatch(self.path.clone()))
        }
    }
}

/// The table of entries, sorted by path in UTF-8 byte order.
#[derive(Debug, Clone)]
pub struct PackIndex {
    entries: Vec<PackEntry>,
}

/// The part of a record before the path.
const FIXED_RECORD_SIZE: usize = 24;

impl PackIndex {
    pub fn new(mut entries: Vec<PackEntry>) -> Result<Self, PackError> {
        entries.sort_by(|a, b| a.path.cmp(&b.path));
        match entries.windows(2).find(|pair| pair[0].path == pair[1].path) {
            Some(pair) => Err(PackError::DuplicatePath(pair[0].path.clone())),
            None => Ok(Self { entries }),
        }
    }

    pub fn entries(&self) -> &[PackEntry] {
        &self.entries
    }

    pub fn get(&self, path: &str) -> Option<&PackEntry> {
        self.position(path).map(|position| &self.entries[position])
    }

    pub fn position(&self, path: &str) -> Option<usize> {
        let found = self
            .entries
            .binary_search_by(|entry| entry.path.as_str().cmp(path));
        found.ok()
    }

    pub fn encode(&self) -> Vec<u8> {
        let mut data = Vec::new();
        for entry in &self.entries {
            // Encoding: 0 means stored as is
            data.extend([entry.kind as u8, 0]);
            // A valid path has at most 1024 bytes.
            data.extend((entry.path.len() as u16).to_le_bytes());
            data.extend(entry.crc.to_le_bytes());
            data.extend(entry.offset.to_le_bytes());
            data.extend(entry.length.to_le_bytes());
            data.extend(entry.path.bytes());
        }
        data
    }

    pub fn parse(mut data: &[u8], header: &PackHeader) -> Result<Self, PackError> {
        let corrupted = |reason: &str| Err(PackError::Corrupted(reason.into()));
        if data.len() as u64 != header.index_length || crc32fast::hash(data) != header.index_crc {
            return corrupted("the index checksum doesn’t match");
        }
        if u64::from(header.entry_count) * FIXED_RECORD_SIZE as u64 > header.index_length {
            return corrupted("the number of index entries is invalid");
        }
        let mut entries: Vec<PackEntry> = Vec::with_capacity(header.entry_count as usize);
        for _ in 0..header.entry_count {
            let Some((record, rest)) = data.split_at_checked(FIXED_RECORD_SIZE) else {
                return corrupted("the data is truncated");
            };
            let path_length = u16::from_le_bytes(bytes_at(record, 2));
            let Some((path, rest)) = rest.split_at_checked(path_length.into()) else {
                return corrupted("the data is truncated");
            };
            data = rest;
            let Ok(path) = str::from_utf8(path) else {
                return corrupted("an index path is not valid text");
            };
            let encoding = record[1];
            if encoding != 0 {
                return corrupted(&format!("unknown encoding {encoding}"));
            }
            path::validate(path)?;
            let entry = PackEntry {
                path: path.into(),
                kind: record[0].into(),
                crc: u32::from_le_bytes(bytes_at(record, 4)),
                offset: u64::from_le_bytes(bytes_at(record, 8)),
                length: u64::from_le_bytes(bytes_at(record, 16)),
            };
            let end = entry.offset.checked_add(entry.length);
            if entry.offset < PackHeader::SIZE as u64
                || end.is_none_or(|end| end > header.index_offset)
            {
                return corrupted(&format!("entry out of bounds: {path}"));
            }
            if entries.last().is_some_and(|last| last.path >= entry.path) {
                return corrupted("the index is not sorted by path");
            }
            entries.push(entry);
        }
        if !data.is_empty() {
            return corrupted("there is extra data after the index");
        }

        let mut by_offset: Vec<_> = entries.iter().collect();
        by_offset.sort_by_key(|entry| (entry.offset, entry.length));
        let mut end = PackHeader::SIZE as u64;
        for entry in by_offset {
            if entry.offset < end {
                return corrupted(&format!("overlapping entry: {}", entry.path));
            }
            end = entry.end();
        }
        Ok(Self { entries })
    }
}
