//! Reads everything in a real question pack. Packs never go to the repository or to GitHub Actions, so run this on your own computer:
//!
//! `PACK_PATH=<pack> cargo test -p ielts-core --test real_pack -- --ignored --nocapture`

use ielts_core::PackError;
use ielts_core::format::{PackEntryKind, PackReader, path};
use ielts_core::model::{
    Catalog, ExamUnit, PackManifest, RecallDocument, SpellingSet, Transcript, WritingTask, json,
};
use serde::Serialize;
use serde::de::DeserializeOwned;

async fn open() -> PackReader {
    let path = std::env::var_os("PACK_PATH").expect("PACK_PATH isn't set");
    PackReader::open_file(path).await.unwrap()
}

async fn copy<T>(reader: &PackReader, path: &str) -> Result<Vec<u8>, PackError>
where
    T: DeserializeOwned + Serialize + Send + 'static,
{
    Ok(json::write(&reader.decode::<T>(path).await?))
}

/// Writing what was read has to give the same bytes, or a field was lost or misunderstood.
#[tokio::test]
#[ignore = "needs a real question pack"]
async fn every_document_is_written_as_it_was_read() {
    let reader = open().await;
    let mut count = 0;
    for entry in reader.index().entries() {
        if entry.kind != PackEntryKind::Json {
            continue;
        }
        let name = entry.path.as_str();
        let folder = name.split_once('/').map_or(name, |(folder, _)| folder);
        let copy = match folder {
            path::MANIFEST => copy::<PackManifest>(&reader, name).await,
            path::CATALOG => copy::<Catalog>(&reader, name).await,
            "units" => copy::<ExamUnit>(&reader, name).await,
            "transcripts" => copy::<Transcript>(&reader, name).await,
            "writing" => copy::<WritingTask>(&reader, name).await,
            "spelling" => copy::<SpellingSet>(&reader, name).await,
            "recall" => copy::<RecallDocument>(&reader, name).await,
            _ => panic!("unknown document {name}"),
        };
        assert!(
            copy.unwrap() == reader.data(name).await.unwrap(),
            "{name} changed"
        );
        count += 1;
    }
    println!("{count} documents");
    assert!(count > 100);
}
