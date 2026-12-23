use std::fs;
use std::path::Path;
use std::time::Duration;

use tokio::time::timeout;

use super::remote::sounds;
use crate::PackError;
use crate::format::PackReader;
use crate::source::RemotePackSource;
use crate::testing::{Bucket, Fault, HeldFile, media};
use crate::update::PackRelease;

fn remote(reader: &PackReader) -> &RemotePackSource {
    reader.source().remote().unwrap()
}

fn version(reader: &PackReader) -> &str {
    &reader.manifest().content_version
}

#[tokio::test]
async fn opens_online_once_and_then_offline() {
    let bucket = Bucket::new();
    bucket.publish("1", &sounds());
    assert_eq!(bucket.library().active_release().await, Ok(None));
    assert_eq!(version(&bucket.library().open().await.unwrap()), "1");
    bucket.server.fail(Fault::Status(503));
    assert_eq!(version(&bucket.library().open().await.unwrap()), "1");
    let active = bucket.library().active_release().await.unwrap();
    assert_eq!(active.unwrap().version, "1");
}

#[tokio::test]
async fn an_update_reuses_unchanged_entries() {
    let bucket = Bucket::new();
    let sounds = sounds();
    bucket.publish("1", &sounds);
    let library = bucket.library();
    let old = library.open().await.unwrap();
    let paths = ["media/00.mp3", "media/01.mp3", "media/02.mp3"];
    remote(&old).prepare(&paths, &|_| {}).await.unwrap();

    let mut changed = sounds.clone();
    changed[1].1 = media(99, 1500);
    changed.insert(1, ("media/00a.mp3".into(), media(50, 10)));
    bucket.publish("2", &changed);
    let release = library.latest_release().await.unwrap();
    assert!(release.is_newer("1"));
    let updated = library.install(&release).await.unwrap();
    assert!(remote(&updated).is_available(&["media/00.mp3", "media/02.mp3"]));
    assert!(!remote(&updated).is_available(&["media/01.mp3"]));
    let data = updated.data("media/01.mp3").await.unwrap();
    assert_eq!(data, media(99, 1500));
    // An old version that is still open stays readable after the switch.
    assert_eq!(old.data("media/02.mp3").await.unwrap(), sounds[2].1);
    drop(old);
    library.remove_unused().await;
    let files = [
        "active.json",
        "pack-2.ieltspack.have",
        "pack-2.ieltspack.partial",
    ];
    assert_eq!(bucket.downloaded_files(), files);
}

#[tokio::test]
async fn an_update_of_a_complete_pack_downloads_no_media() {
    let bucket = Bucket::new();
    bucket.publish("1", &sounds());
    let library = bucket.library();
    let reader = library.open().await.unwrap();
    remote(&reader).download_all(&|_| {}).await.unwrap();
    drop(reader);
    let reader = library.open().await.unwrap();
    assert!(reader.source().remote().is_none());
    drop(reader);
    bucket.publish("2", &sounds());
    let release = library.latest_release().await.unwrap();
    bucket.server.requests();
    library.install(&release).await.unwrap();
    assert_eq!(bucket.server.requests().len(), 2);
    let reader = library.open().await.unwrap();
    assert!(reader.source().remote().is_none());
    assert_eq!(version(&reader), "2");
    assert_eq!(
        bucket.downloaded_files(),
        ["active.json", "pack-2.ieltspack"]
    );
}

#[tokio::test]
async fn a_failed_update_keeps_the_old_version() {
    let bucket = Bucket::new();
    bucket.publish("1", &sounds());
    let library = bucket.library();
    library.open().await.unwrap();
    bucket.publish("2", &sounds());
    fs::remove_file(bucket.file("pack-2.ieltspack")).unwrap();
    let release = library.latest_release().await.unwrap();
    let result = library.install(&release).await;
    assert_eq!(result.err(), Some(PackError::Http(404)));
    assert_eq!(version(&library.open().await.unwrap()), "1");

    bucket.publish_with("3", &sounds(), "1.5", b"{}".into());
    let release = library.latest_release().await.unwrap();
    let result = library.install(&release).await;
    let error = PackError::AppUpdateRequired("1.5".into());
    assert_eq!(result.err(), Some(error));
    let active = library.active_release().await.unwrap();
    assert_eq!(active.unwrap().version, "1");
}

/// Everybody who used version 1.0.0 has such files. Both apps wrote the same ones, except for the order in `active.json`. The media is made-up text.
#[tokio::test]
async fn downloads_of_version_1_0_0_are_continued() {
    let vectors = Path::new(env!("CARGO_MANIFEST_DIR")).join("tests/vectors/downloads-1.0.0");
    let pack = "pack-1.ieltspack";
    for active in ["active-windows.json", "active-mac.json"] {
        let bucket = Bucket::new();
        let copy = |from: &str, to: &str| {
            fs::copy(vectors.join(from), bucket.downloads().join(to)).unwrap();
        };
        fs::copy(vectors.join(pack), bucket.file(pack)).unwrap();
        fs::create_dir(bucket.downloads()).unwrap();
        for file in ["pack-1.ieltspack.partial", "pack-1.ieltspack.have"] {
            copy(file, file);
        }
        copy(active, "active.json");

        let reader = bucket.library().open().await.unwrap();
        let there = ["media/b.mp3", "media/c.mp3"];
        assert!(remote(&reader).is_available(&there));
        for path in there {
            reader.data(path).await.unwrap();
        }
        assert!(bucket.server.requests().is_empty());
        assert_eq!(remote(&reader).downloaded_bytes(), 693);
        assert_eq!(remote(&reader).missing_bytes(), 450);
        remote(&reader).download_all(&|_| {}).await.unwrap();
        // One for "a" and one for "d"
        assert_eq!(bucket.server.requests().len(), 2);
        let files = ["active.json", pack];
        assert_eq!(bucket.downloaded_files(), files);
        let complete = fs::read(bucket.downloads().join(pack)).unwrap();
        assert_eq!(complete, fs::read(vectors.join(pack)).unwrap());

        // The complete download of an old version looks like this one.
        let reader = bucket.library().open().await.unwrap();
        assert!(reader.source().remote().is_none());
        assert!(bucket.server.requests().is_empty());
    }
}

/// So whoever returns to version 1.0.0 doesn't have to download again either.
#[tokio::test]
async fn downloads_have_the_format_of_version_1_0_0() {
    let vectors = Path::new(env!("CARGO_MANIFEST_DIR")).join("tests/vectors/downloads-1.0.0");
    let bucket = Bucket::new();
    let pack = "pack-1.ieltspack";
    fs::copy(vectors.join(pack), bucket.file(pack)).unwrap();
    let release = fs::read(vectors.join("active-mac.json")).unwrap();
    fs::write(bucket.file(PackRelease::FILE_NAME), &release).unwrap();
    let reader = bucket.library().open().await.unwrap();
    for path in ["media/b.mp3", "media/c.mp3"] {
        reader.data(path).await.unwrap();
    }
    let file = |name: &str| fs::read(bucket.downloads().join(name)).unwrap();
    assert_eq!(file("active.json"), release);
    for name in ["pack-1.ieltspack.partial", "pack-1.ieltspack.have"] {
        assert_eq!(file(name), fs::read(vectors.join(name)).unwrap(), "{name}");
    }
}

/// A new version can have content that this app doesn't understand.
#[tokio::test]
async fn a_version_with_an_unreadable_catalog_is_not_used() {
    let bucket = Bucket::new();
    bucket.publish("1", &sounds());
    let library = bucket.library();
    library.open().await.unwrap();
    bucket.publish_with("2", &sounds(), "1.0", b"{}".into());
    let release = library.latest_release().await.unwrap();
    let result = library.install(&release).await;
    let error = PackError::Corrupted("can’t parse catalog.json".into());
    assert_eq!(result.err(), Some(error));
    let active = library.active_release().await.unwrap();
    assert_eq!(active.unwrap().version, "1");
    assert_eq!(version(&library.open().await.unwrap()), "1");
}

#[tokio::test]
async fn a_cancelled_update_keeps_the_old_version() {
    let bucket = Bucket::new();
    let sounds = sounds();
    bucket.publish("1", &sounds);
    let library = bucket.library();
    let reader = library.open().await.unwrap();
    reader.data("media/00.mp3").await.unwrap();
    drop(reader);
    bucket.publish("2", &sounds);
    let release = library.latest_release().await.unwrap();
    bucket.server.fail(Fault::Stall);
    let install = library.install(&release);
    assert!(timeout(Duration::from_millis(50), install).await.is_err());
    let reader = library.open().await.unwrap();
    assert_eq!(version(&reader), "1");
    assert!(remote(&reader).is_available(&["media/00.mp3"]));
}

/// What has begun on the disk goes on after that, but it must not come in the way of the next call.
#[tokio::test]
async fn an_update_can_be_cancelled_at_any_moment() {
    let sounds = sounds();
    let mut moment = Duration::ZERO;
    loop {
        let bucket = Bucket::new();
        bucket.publish("1", &sounds);
        let library = bucket.library();
        let reader = library.open().await.unwrap();
        reader.data("media/00.mp3").await.unwrap();
        drop(reader);
        bucket.publish("2", &sounds);
        let release = library.latest_release().await.unwrap();
        let install = library.install(&release);
        let is_cancelled = timeout(moment, install).await.is_err();

        let reader = library.open().await.unwrap();
        let active = library.active_release().await.unwrap().unwrap();
        assert_eq!(active.version, version(&reader));
        assert!(is_cancelled || active.version == "2");
        let is_available = remote(&reader).is_available(&["media/00.mp3"]);
        assert!(is_available, "{moment:?} {}", active.version);
        drop(reader);
        // It is no obstacle for the next attempt.
        let reader = library.install(&release).await.unwrap();
        assert_eq!(version(&reader), "2");
        assert!(remote(&reader).is_available(&["media/00.mp3"]));
        if !is_cancelled {
            break;
        }
        moment += Duration::from_millis(1) + moment / 8;
    }
}

#[tokio::test]
async fn downloads_held_by_another_program_are_not_replaced() {
    for file in [
        "active.json",
        "pack-1.ieltspack.partial",
        "pack-1.ieltspack.have",
    ] {
        let bucket = Bucket::new();
        bucket.publish("1", &sounds());
        let library = bucket.library();
        let reader = library.open().await.unwrap();
        reader.data("media/00.mp3").await.unwrap();
        drop(reader);
        bucket.publish("2", &sounds());
        let Some(held) = HeldFile::new(bucket.downloads().join(file)) else {
            return;
        };
        let error = library.open().await.err();
        assert!(matches!(error, Some(PackError::Io(_))), "{file}: {error:?}");
        drop(held);
        let again = library.open().await.unwrap();
        assert_eq!(version(&again), "1");
        assert!(remote(&again).is_available(&["media/00.mp3"]));
    }
}

#[tokio::test]
async fn bad_manifests_and_clearing() {
    let bucket = Bucket::new();
    bucket.publish("1", &sounds());
    let library = bucket.library();
    library.open().await.unwrap();
    library.clear().await.unwrap();
    assert!(bucket.downloaded_files().is_empty());
    let latest = bucket.file(PackRelease::FILE_NAME);
    fs::write(&latest, "<html>").unwrap();
    let error = PackError::Corrupted("can’t parse latest.json".into());
    assert_eq!(library.open().await.err(), Some(error));
    fs::write(&latest, vec![0; 100 << 10]).unwrap();
    let error = PackError::Corrupted("the server returned too much data".into());
    assert_eq!(library.latest_release().await, Err(error));
    let elsewhere =
        r#"{"packID":"p","version":"1","file":"../x.ieltspack","size":1,"minimumAppVersion":"1"}"#;
    fs::write(&latest, elsewhere).unwrap();
    let error = PackError::InvalidPath("../x.ieltspack".into());
    assert_eq!(library.latest_release().await, Err(error));
}
