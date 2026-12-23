//! Helpers for the tests of several modules.

use std::fs;
use std::path::Path;

use crate::format::{PackEntryKind, PackHeader, PackWriter, path};
use crate::model::{Catalog, PackCounts, PackManifest, json};

pub const PACK_ID: &str = "test.pack";

/// The names of all files in a folder, sorted.
pub fn file_names(directory: &Path) -> Vec<String> {
    let files = fs::read_dir(directory).unwrap();
    let mut names: Vec<_> = files
        .map(|file| file.unwrap().file_name().into_string().unwrap())
        .collect();
    names.sort();
    names
}

/// The media depends on a seed, to create a new version where some of the content changed.
pub fn media(seed: u64, count: usize) -> Vec<u8> {
    // Repeats a 4 KB pseudo-random block with its number at the start, so that every block differs.
    let mut state = seed.wrapping_mul(0x9E37_79B9_7F4A_7C15) | 1;
    let mut block = Vec::new();
    for _ in 0..512 {
        state = state
            .wrapping_mul(6_364_136_223_846_793_005)
            .wrapping_add(1_442_695_040_888_963_407);
        block.extend(state.to_le_bytes());
    }
    let mut data = Vec::new();
    while data.len() < count {
        block[..4].copy_from_slice(&(data.len() as u32).to_le_bytes());
        data.extend_from_slice(&block);
    }
    data.truncate(count);
    data
}

pub fn manifest(version: &str) -> PackManifest {
    PackManifest {
        pack_id: PACK_ID.into(),
        content_version: version.into(),
        schema_version: PackManifest::CURRENT_SCHEMA,
        title: "Test".into(),
        created_at: String::new(),
        counts: PackCounts::default(),
    }
}

/// Writes a small pack with two sounds, which `media` replaces, and an empty catalog.
pub fn write_pack(file: &Path, version: &str, media: Option<&[(&str, Vec<u8>)]>) -> PackHeader {
    let standard = [
        ("media/a.mp3", self::media(1, 5000)),
        ("media/b.png", self::media(2, 33)),
    ];
    let mut writer = PackWriter::new(file).unwrap();
    let mut add = |data: &[u8], path, kind| writer.add(data, path, kind).unwrap();
    for (path, data) in media.unwrap_or(&standard) {
        add(data, path, PackEntryKind::Audio);
    }
    writer.begin_tail();
    let mut add = |data: Vec<u8>, path| writer.add(&data, path, PackEntryKind::Json).unwrap();
    add(json::write(&Catalog::default()), path::CATALOG);
    add(json::write(&manifest(version)), path::MANIFEST);
    writer.finish().unwrap()
}
