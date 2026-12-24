//! Helpers for the tests of several modules.

mod app;
mod bucket;
mod practice_pack;
mod range_server;
mod silent_audio;
mod slow_fetcher;

use std::fs::{self, File};
use std::path::{Path, PathBuf};

use crate::Num;
use crate::format::{PackEntryKind, PackHeader, PackWriter, path};
use crate::model::{
    AnswerOption, Catalog, ExamUnit, Inline, InlineStyle, MatchingContent, PackCounts,
    PackManifest, Question, QuestionBody, QuestionGroup, Subject, json,
};

pub use app::{FixedSpace, MemoryPreferences, Settings, until};
pub use bucket::Bucket;
pub use practice_pack::{sound, spelling_item, transcript, write_practice_pack};
pub use range_server::{Fault, RangeServer};
pub use silent_audio::{SilentAudio, SilentOutput};
pub use slow_fetcher::SlowFetcher;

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

/// How many files of a folder this process has open. Only Linux tells.
#[cfg(target_os = "linux")]
pub fn open_files(directory: &Path) -> usize {
    let is_inside = |file: fs::DirEntry| {
        let path = fs::read_link(file.path());
        path.is_ok_and(|path| path.starts_with(directory))
    };
    let files = fs::read_dir("/proc/self/fd").unwrap().flatten();
    files.map(is_inside).filter(|is_inside| *is_inside).count()
}

#[cfg(not(target_os = "linux"))]
pub fn open_files(_: &Path) -> usize {
    0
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
    let catalog = json::write(&Catalog::default());
    write_pack_with_catalog(file, version, media.unwrap_or(&standard), catalog)
}

pub fn write_pack_with_catalog(
    file: &Path,
    version: &str,
    media: &[(&str, Vec<u8>)],
    catalog: Vec<u8>,
) -> PackHeader {
    let mut writer = PackWriter::new(file).unwrap();
    let mut add = |data: &[u8], path, kind| writer.add(data, path, kind).unwrap();
    for (path, data) in media {
        add(data, path, PackEntryKind::Audio);
    }
    writer.begin_tail();
    let mut add = |data: Vec<u8>, path| writer.add(&data, path, PackEntryKind::Json).unwrap();
    add(catalog, path::CATALOG);
    add(json::write(&manifest(version)), path::MANIFEST);
    writer.finish().unwrap()
}

pub fn question(number: Num, answers: &[&str]) -> Question {
    Question {
        id: format!("q{number}"),
        number,
        prompt: vec![],
        options: vec![],
        answers: answers.iter().copied().map(String::from).collect(),
        explanations: vec![],
        evidence: None,
        paragraph: None,
    }
}

pub fn group(id: &str, body: QuestionBody, questions: Vec<Question>) -> QuestionGroup {
    QuestionGroup {
        id: id.into(),
        range: String::new(),
        instructions: vec![],
        title: None,
        subtitle: None,
        body,
        questions,
    }
}

/// Options whose texts are their labels.
pub fn options(labels: &[&str]) -> Vec<AnswerOption> {
    let options = labels.iter().map(|label| AnswerOption {
        label: (*label).into(),
        text: (*label).into(),
    });
    options.collect()
}

pub fn completion() -> QuestionBody {
    QuestionBody::Completion {
        content: vec![],
        image: None,
    }
}

pub fn matching(reusable: bool, headings: bool) -> QuestionBody {
    let content = MatchingContent {
        content: vec![],
        options: options(&["A", "B", "C"]),
        reusable,
        headings,
        image: None,
    };
    QuestionBody::Matching { content }
}

pub fn multi_choice() -> QuestionBody {
    QuestionBody::MultiChoice {
        stem: vec![],
        options: options(&["A", "B", "C", "D"]),
    }
}

pub fn inline(text: &str) -> Inline {
    Inline::Text {
        value: text.into(),
        style: InlineStyle::default(),
    }
}

/// A reading unit without a passage.
pub fn unit(id: &str, groups: Vec<QuestionGroup>) -> ExamUnit {
    ExamUnit {
        id: id.into(),
        subject: Subject::Reading,
        title: format!("Unit {id}"),
        title_zh: None,
        part: 1,
        instructions: vec![],
        passage: None,
        audio: None,
        groups,
    }
}

/// Holds a file as another program does, so that nobody else can open it.
pub struct HeldFile {
    #[cfg(unix)]
    path: PathBuf,
    _file: File,
}

impl HeldFile {
    /// Does nothing for the administrator of a Unix system, who can open every file.
    #[cfg(unix)]
    pub fn new(path: PathBuf) -> Option<Self> {
        use std::os::unix::fs::PermissionsExt;

        let file = File::open(&path).unwrap();
        fs::set_permissions(&path, fs::Permissions::from_mode(0o000)).unwrap();
        let held = Self { path, _file: file };
        File::open(&held.path).is_err().then_some(held)
    }

    #[cfg(windows)]
    pub fn new(path: PathBuf) -> Option<Self> {
        use std::os::windows::fs::OpenOptionsExt;

        let mut options = File::options();
        let file = options.read(true).write(true).share_mode(0).open(path);
        Some(Self {
            _file: file.unwrap(),
        })
    }
}

#[cfg(unix)]
impl Drop for HeldFile {
    fn drop(&mut self) {
        use std::os::unix::fs::PermissionsExt;

        fs::set_permissions(&self.path, fs::Permissions::from_mode(0o644)).unwrap();
    }
}
