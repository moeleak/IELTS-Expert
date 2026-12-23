use std::fs::{self, File, OpenOptions};
use std::io::{self, ErrorKind};
use std::path::{Path, PathBuf};

use super::{PackFile, files};
use crate::PackError;
use crate::format::{PackHeader, PackIndex};

/// A cache on disk, holding a complete or a partially downloaded pack.
///
/// The name of the pack is that of the complete one. While parts are missing, the file is called `<name>.partial`, and `<name>.have` is a list of what is there.
#[derive(Debug)]
pub(crate) struct LocalCache {
    pub file: PackFile,
    /// Nothing when the pack is complete.
    pub ledger: Option<PackFile>,
    pub header: PackHeader,
    pub index: PackIndex,
    /// Which entries are there.
    pub present: Vec<bool>,
}

/// The file with the content.
pub(super) fn partial_path(path: &Path) -> PathBuf {
    path.with_added_extension("partial")
}

/// A copy of the header, followed by one byte per entry: 1 means written.
pub(super) fn ledger_path(path: &Path) -> PathBuf {
    path.with_added_extension("have")
}

/// Whether everything is written, according to the ledger at this path. Finds nothing when there is no ledger.
pub(super) fn is_ledger_complete(path: &Path) -> io::Result<bool> {
    match files::retry(|| fs::read(ledger_path(path))) {
        Ok(ledger) => Ok(ledger.len() > PackHeader::SIZE
            && ledger[PackHeader::SIZE..].iter().all(|mark| *mark == 1)),
        Err(error) if error.kind() == ErrorKind::NotFound => Ok(false),
        Err(error) => Err(error),
    }
}

impl LocalCache {
    /// Finds nothing when there is no cache, or a damaged one. An error means that there is one, but it can't be read now: downloading everything again would replace it.
    pub fn open(directory: &Path, name: &str) -> Result<Option<Self>, PackError> {
        let path = directory.join(name);
        let cache = if path.is_file() {
            Self::open_complete(&path)
        } else if partial_path(&path).is_file() && ledger_path(&path).is_file() {
            Self::open_partial(&path)
        } else {
            return Ok(None);
        };
        match cache {
            Ok(cache) => Ok(Some(cache)),
            Err(error @ PackError::Io(_)) => Err(error),
            Err(_) => Ok(None),
        }
    }

    /// Reserves the room for a new pack, of which only its header and tail are there. `head` is the header as it came from the server.
    pub fn create(
        path: &Path,
        head: &[u8],
        header: PackHeader,
        index: PackIndex,
        tail: &[u8],
    ) -> Result<Self, PackError> {
        if let Some(directory) = path.parent() {
            fs::create_dir_all(directory)?;
        }
        let mut options = File::options();
        options.read(true).write(true).create(true).truncate(true);
        let file = PackFile::open(&partial_path(path), &options)?;
        file.reserve(header.file_length)?;
        file.write(head, 0)?;
        file.write(tail, header.tail_offset)?;

        let entries = index.entries().iter();
        let present: Vec<_> = entries
            .map(|entry| entry.offset >= header.tail_offset)
            .collect();
        let marks: Vec<_> = present.iter().copied().map(u8::from).collect();
        let ledger = PackFile::open(&ledger_path(path), &options)?;
        ledger.write(&[head, &marks].concat(), 0)?;
        Ok(Self {
            file,
            ledger: Some(ledger),
            header,
            index,
            present,
        })
    }

    fn open_complete(path: &Path) -> Result<Self, PackError> {
        let file = open(path, File::options().read(true))?;
        let (header, index) = read_index(&file)?;
        Ok(Self {
            present: vec![true; index.entries().len()],
            file,
            ledger: None,
            header,
            index,
        })
    }

    fn open_partial(path: &Path) -> Result<Self, PackError> {
        let mut options = File::options();
        options.read(true).write(true);
        let file = open(&partial_path(path), &options)?;
        let (header, index) = read_index(&file)?;
        let ledger = open(&ledger_path(path), &options)?;
        if ledger.read(0, PackHeader::SIZE)? != file.read(0, PackHeader::SIZE)? {
            return Err(PackError::Corrupted(
                "the cache doesn’t belong to this question pack".into(),
            ));
        }
        let present = ledger.read(PackHeader::SIZE as u64, index.entries().len())?;
        Ok(Self {
            present: present.into_iter().map(|value| value == 1).collect(),
            file,
            ledger: Some(ledger),
            header,
            index,
        })
    }
}

fn open(path: &Path, options: &OpenOptions) -> Result<PackFile, PackError> {
    Ok(files::retry(|| PackFile::open(path, options))?)
}

fn read_index(file: &PackFile) -> Result<(PackHeader, PackIndex), PackError> {
    let header = PackHeader::parse(&file.read(0, PackHeader::SIZE)?)?;
    if file.length()? != header.file_length {
        return Err(PackError::Corrupted(
            "the cache has the wrong length".into(),
        ));
    }
    // The header was checked, so the index is short.
    let index = file.read(header.index_offset, header.index_length as usize)?;
    let index = PackIndex::parse(&index, &header)?;
    Ok((header, index))
}
