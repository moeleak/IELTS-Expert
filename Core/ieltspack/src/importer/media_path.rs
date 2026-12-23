//! Where the media of the original data go inside the pack.

use anyhow::{Context, Result};
use ielts_core::format::PackEntryKind;

/// A file under `data/assets`, and its path in the pack.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct MediaPath {
    pub path: String,
    pub source: String,
}

/// `…/practice/part/<id>/part-exam-audio/<file>` → `media/part/<id>/<file>`
pub fn resolve(reference: &str) -> Result<MediaPath> {
    parse(reference).with_context(|| format!("unknown media address: {reference}"))
}

fn parse(reference: &str) -> Option<MediaPath> {
    let source = &reference[reference.find("practice/")?..];
    let source = source.split('?').next()?;
    let parts: Vec<_> = source.split('/').filter(|part| !part.is_empty()).collect();
    let [_, owner, id, _, file] = parts[..] else {
        return None;
    };
    if parts.contains(&"..") {
        return None;
    }
    let owner = match owner {
        "listening-guidance-audio" => "guidance",
        owner => owner,
    };
    Some(MediaPath {
        path: format!("media/{owner}/{id}/{file}"),
        source: source.into(),
    })
}

pub fn kind(path: &str) -> PackEntryKind {
    let extension = path.rsplit_once('.').map_or("", |(_, extension)| extension);
    match extension.to_lowercase().as_str() {
        "mp3" => PackEntryKind::Audio,
        "png" | "jpg" | "jpeg" => PackEntryKind::Image,
        _ => PackEntryKind::Other,
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn shortens_and_drops_query() {
        let media = resolve("https://static.example.com/practice/group/12/group-question-image/34.jpg?x-oss-process=style/thumb").unwrap();
        assert_eq!(media.path, "media/group/12/34.jpg");
        assert_eq!(
            media.source,
            "practice/group/12/group-question-image/34.jpg"
        );
        let guidance = resolve("practice/listening-guidance-audio/1/audio/intro.mp3").unwrap();
        assert_eq!(guidance.path, "media/guidance/1/intro.mp3");
        for address in [
            "https://static.example.com/practice/../../../etc/passwd",
            "practice/a/b/c",
            "practice/a/b/c/d/e",
            "a.mp3",
            "",
        ] {
            assert!(resolve(address).is_err(), "{address}");
        }
    }

    #[test]
    fn kinds_come_from_the_extension() {
        assert_eq!(kind("media/a/1/a.MP3"), PackEntryKind::Audio);
        assert_eq!(kind("media/a/1/a.jpeg"), PackEntryKind::Image);
        assert_eq!(kind("media/a/1/a"), PackEntryKind::Other);
    }
}
