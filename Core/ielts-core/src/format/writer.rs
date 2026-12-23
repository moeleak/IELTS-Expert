use std::collections::HashSet;
use std::fs::File;
use std::io::{BufWriter, Seek, SeekFrom, Write};
use std::path::{Path, PathBuf};

use super::{PackEntry, PackEntryKind, PackHeader, PackIndex, path};
use crate::PackError;
use crate::source::files::TemporaryFile;

/// Every entry starts at a multiple of this.
const ALIGNMENT: usize = 16;

/// Writes a pack from start to end into a temporary file, which replaces the destination once everything succeeded. Without [`PackWriter::finish`] nothing is left behind.
pub struct PackWriter {
    destination: PathBuf,
    // Closed before the temporary file is deleted.
    file: BufWriter<File>,
    temporary: TemporaryFile,
    position: u64,
    entries: Vec<PackEntry>,
    paths: HashSet<String>,
    tail_offset: Option<u64>,
}

impl PackWriter {
    pub fn new(destination: impl Into<PathBuf>) -> Result<Self, PackError> {
        let destination = destination.into();
        let (file, temporary) = TemporaryFile::create_for(&destination)?;
        let mut file = BufWriter::new(file);
        file.write_all(&[0; PackHeader::SIZE])?;
        Ok(Self {
            destination,
            file,
            temporary,
            position: PackHeader::SIZE as u64,
            entries: Vec::new(),
            paths: HashSet::new(),
            tail_offset: None,
        })
    }

    pub fn destination(&self) -> &Path {
        &self.destination
    }

    pub fn add(&mut self, data: &[u8], path: &str, kind: PackEntryKind) -> Result<(), PackError> {
        path::validate(path)?;
        if !self.paths.insert(path.into()) {
            return Err(PackError::DuplicatePath(path.into()));
        }
        let offset = self.position.next_multiple_of(ALIGNMENT as u64);
        let padding = (offset - self.position) as usize;
        self.file.write_all(&[0; ALIGNMENT][..padding])?;
        self.file.write_all(data)?;
        let entry = PackEntry {
            path: path.into(),
            kind,
            crc: crc32fast::hash(data),
            offset,
            length: data.len() as u64,
        };
        self.position = entry.end();
        self.entries.push(entry);
        Ok(())
    }

    /// Entries added from now on belong to the tail, which is downloaded when opening an online pack, so only add small files.
    pub fn begin_tail(&mut self) {
        self.tail_offset.get_or_insert(self.position);
    }

    pub fn finish(mut self) -> Result<PackHeader, PackError> {
        self.begin_tail();
        let index = PackIndex::new(self.entries)?;
        let entry_count = index.entries().len() as u32;
        let index = index.encode();
        let header = PackHeader {
            minor: PackHeader::CURRENT_MINOR,
            flags: 0,
            index_offset: self.position,
            index_length: index.len() as u64,
            file_length: self.position + index.len() as u64,
            index_crc: crc32fast::hash(&index),
            entry_count,
            tail_offset: self.tail_offset.unwrap_or(self.position),
        };
        self.file.write_all(&index)?;
        self.file.seek(SeekFrom::Start(0))?;
        self.file.write_all(&header.encode())?;
        self.file.flush()?;
        self.file.get_ref().sync_all()?;
        drop(self.file);
        self.temporary.replace(&self.destination)?;
        Ok(header)
    }
}
