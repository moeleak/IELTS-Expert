use std::fs::File;
use std::path::{Path, PathBuf};
use std::sync::{Arc, Mutex};

use async_trait::async_trait;

use super::{PackFile, PackSource};
use crate::PackError;
use crate::ffi::{blocking, lock};
use crate::format::{PackEntry, PackHeader};

pub struct FilePackSource {
    path: PathBuf,
    /// Nothing after it was closed.
    file: Mutex<Option<Arc<PackFile>>>,
    length: u64,
}

impl FilePackSource {
    /// A file on a network drive that isn't connected takes a long time to open.
    pub fn open(path: impl Into<PathBuf>) -> Result<Self, PackError> {
        let path = path.into();
        let file = PackFile::open(&path, File::options().read(true));
        let file = file.and_then(|file| Ok((file.length()?, file)));
        let (length, file) =
            file.map_err(|error| PackError::Io(format!("{}: {error}", path.display())))?;
        Ok(Self {
            path,
            file: Mutex::new(Some(file.into())),
            length,
        })
    }

    pub fn path(&self) -> &Path {
        &self.path
    }

    fn file(&self) -> Result<Arc<PackFile>, PackError> {
        lock(&self.file).clone().ok_or(PackError::Cancelled)
    }
}

#[async_trait]
impl PackSource for FilePackSource {
    fn length(&self) -> u64 {
        self.length
    }

    async fn read(&self, offset: u64, count: usize) -> Result<Vec<u8>, PackError> {
        let end = offset.checked_add(count as u64);
        if end.is_none_or(|end| end > self.length) {
            return Err(if self.length < PackHeader::SIZE as u64 {
                PackError::NotAPack
            } else {
                PackError::Corrupted("the data is truncated".into())
            });
        }
        let file = self.file()?;
        blocking(move || file.read(offset, count)).await
    }

    async fn load(&self, entry: &PackEntry) -> Result<Vec<u8>, PackError> {
        let (file, entry) = (self.file()?, entry.clone());
        blocking(move || entry.verified(file.read_entry(&entry)?)).await
    }

    fn close(&self) {
        lock(&self.file).take();
    }
}
