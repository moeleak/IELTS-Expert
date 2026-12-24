use std::path::PathBuf;
use std::sync::Arc;

use serde::de::DeserializeOwned;

use super::{PackEntry, PackHeader, PackIndex, path};
use crate::PackError;
use crate::ffi::blocking;
use crate::model::{
    Catalog, ExamUnit, PackManifest, RecallDocument, SpellingSet, Transcript, WritingTask,
};
use crate::source::{FilePackSource, PackSource};

/// An open pack only holds the index and manifest; everything else is read on demand.
///
/// Drop it before its file is replaced: Windows keeps open files.
#[derive(Clone)]
pub struct PackReader {
    source: Arc<dyn PackSource>,
    header: PackHeader,
    index: Arc<PackIndex>,
    manifest: PackManifest,
}

impl PackReader {
    pub(crate) async fn open(source: Arc<dyn PackSource>) -> Result<Self, PackError> {
        let header = PackHeader::parse(&source.read(0, PackHeader::SIZE).await?)?;
        if source.length() != header.file_length {
            return Err(PackError::Corrupted(
                "the file length is wrong, so the download may be incomplete".into(),
            ));
        }
        // The header was checked, so the index is short.
        let index_length = header.index_length as usize;
        let index = source.read(header.index_offset, index_length).await?;
        let index = blocking(move || PackIndex::parse(&index, &header)).await?;
        let entry = find(&index, path::MANIFEST)?;
        let manifest = parse(&source.load(entry).await?, path::MANIFEST)?;
        Ok(Self {
            source,
            header,
            index: index.into(),
            manifest,
        })
    }

    pub async fn open_file(path: impl Into<PathBuf>) -> Result<Self, PackError> {
        let path = path.into();
        let source = blocking(move || FilePackSource::open(&path)).await?;
        Self::open(Arc::new(source)).await
    }

    pub(crate) fn source(&self) -> &Arc<dyn PackSource> {
        &self.source
    }

    pub fn header(&self) -> &PackHeader {
        &self.header
    }

    pub fn index(&self) -> &PackIndex {
        &self.index
    }

    pub fn manifest(&self) -> &PackManifest {
        &self.manifest
    }

    pub fn entry(&self, path: &str) -> Result<&PackEntry, PackError> {
        find(&self.index, path)
    }

    /// Returns content that passed its CRC check.
    pub async fn data(&self, path: &str) -> Result<Vec<u8>, PackError> {
        self.source.load(self.entry(path)?).await
    }

    pub async fn decode<T>(&self, path: &str) -> Result<T, PackError>
    where
        T: DeserializeOwned + Send + 'static,
    {
        let data = self.data(path).await?;
        let path = path.to_owned();
        blocking(move || parse(&data, &path)).await
    }

    pub async fn catalog(&self) -> Result<Catalog, PackError> {
        self.decode(path::CATALOG).await
    }

    pub async fn exam(&self, id: &str) -> Result<ExamUnit, PackError> {
        self.decode(&path::exam(id)).await
    }

    pub async fn transcript(&self, id: &str) -> Result<Transcript, PackError> {
        self.decode(&path::transcript(id)).await
    }

    pub async fn writing(&self, id: &str) -> Result<WritingTask, PackError> {
        self.decode(&path::writing(id)).await
    }

    pub async fn spelling(&self, id: &str) -> Result<SpellingSet, PackError> {
        self.decode(&path::spelling(id)).await
    }

    pub async fn recall(&self, id: &str) -> Result<RecallDocument, PackError> {
        self.decode(&path::recall(id)).await
    }
}

fn find<'a>(index: &'a PackIndex, path: &str) -> Result<&'a PackEntry, PackError> {
    let entry = index.get(path);
    entry.ok_or_else(|| PackError::EntryNotFound(path.into()))
}

fn parse<T: DeserializeOwned>(data: &[u8], path: &str) -> Result<T, PackError> {
    let parsed = serde_json::from_slice(data);
    parsed.map_err(|_| PackError::Corrupted(format!("can’t parse {path}")))
}
