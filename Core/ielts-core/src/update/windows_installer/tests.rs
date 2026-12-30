use super::*;
use crate::testing::Bucket;
use ring::rand::SystemRandom;
use ring::signature::{Ed25519KeyPair, KeyPair};
use serde_json::json;
use std::sync::Mutex;

const FILE: &str = "IELTS-Expert-1.2.3-Setup.exe";
const DATA: &[u8] = b"test installer";

#[derive(Default)]
struct Progress(Mutex<Vec<(u64, u64)>>);

impl ProgressObserver for Progress {
    fn progress(&self, received: u64, total: u64) {
        self.0.lock().unwrap().push((received, total));
    }
}

fn signed(data: &[u8]) -> (String, serde_json::Value) {
    let key = Ed25519KeyPair::generate_pkcs8(&SystemRandom::new()).unwrap();
    let pair = Ed25519KeyPair::from_pkcs8(key.as_ref()).unwrap();
    let signer = pair.public_key().as_ref();
    let hash = hex(digest::digest(&digest::SHA256, data).as_ref());
    let size = data.len();
    let text = format!("IELTS Expert Windows update\n{FILE}\n{size}\n{hash}\n");
    (
        hex(digest::digest(&digest::SHA256, signer).as_ref()),
        json!({
            "file":FILE, "size":size, "sha256":hash, "signer":STANDARD.encode(signer),
            "signature":STANDARD.encode(pair.sign(text.as_bytes()).as_ref()),
        }),
    )
}

#[test]
fn binds_the_installer_to_its_release_and_repository() {
    let config = AppConfiguration {
        version: "1.2.2".into(),
        repository: Some("example/repo".into()),
        ..Default::default()
    };
    let base = "https://github.com/example/repo/releases/download/v1.2.3";
    let update = AppUpdate {
        version: "1.2.3".into(),
        installer: format!("{base}/{FILE}"),
        notes: String::new(),
    };
    assert_eq!(
        release(&config, &update).unwrap(),
        (base.into(), FILE.into())
    );
    for address in [
        base.replace("https:", "http:"),
        base.replace("repo", "other"),
        base.replace("1.2.3", "1.2.1"),
    ] {
        let other = AppUpdate {
            installer: format!("{address}/{FILE}"),
            ..update.clone()
        };
        assert!(release(&config, &other).is_err());
    }
    for version in ["1.2.3", "1.3", "2"] {
        assert!(
            release(
                &AppConfiguration {
                    version: version.into(),
                    ..config.clone()
                },
                &update
            )
            .is_err()
        );
    }
}

#[test]
fn rejects_tampering_and_substituted_signers() {
    let (pin, value) = signed(DATA);
    let check = |v: &serde_json::Value, name: &str| {
        Manifest::verify(&serde_json::to_vec(v).unwrap(), name, &pin).is_ok()
    };
    assert!(check(&value, FILE));
    assert!(!check(&value, "IELTS-Expert-1.3.0-Setup.exe"));
    assert!(!check(&signed(DATA).1, FILE));
    for (k, v) in [
        ("size", json!(DATA.len() + 1)),
        ("file", json!("other.exe")),
        ("sha256", json!("0".repeat(64))),
        ("signature", json!(STANDARD.encode([0; 64]))),
    ] {
        let mut altered = value.clone();
        altered[k] = v;
        assert!(!check(&altered, FILE));
    }
}

#[tokio::test]
async fn only_verified_files_can_be_reused() {
    let bucket = Bucket::new();
    let dir = tempfile::tempdir().unwrap();
    let (pin, manifest) = signed(DATA);
    let progress = Progress::default();
    fs::write(bucket.file("windows-update.json"), manifest.to_string()).unwrap();
    let base = bucket.server.address();
    let fetch = || {
        prepare(
            &bucket.fetcher,
            &base,
            FILE,
            dir.path().into(),
            &pin,
            &progress,
        )
    };
    let path = dir.path().join(FILE);
    fs::write(bucket.file(FILE), DATA).unwrap();
    let first = fetch().await.unwrap();
    assert_eq!(first.path(), path.to_string_lossy());
    assert_eq!(
        *progress.0.lock().unwrap().last().unwrap(),
        (DATA.len() as u64, DATA.len() as u64)
    );
    #[cfg(windows)]
    assert!(fs::write(&path, b"modified").is_err());
    drop(first);
    fs::remove_file(bucket.file(FILE)).unwrap();
    drop(fetch().await.unwrap());
    fs::write(&path, vec![0; DATA.len()]).unwrap();
    for contents in [
        vec![0; DATA.len()],
        vec![0; DATA.len() - 1],
        vec![0; DATA.len() + 1],
    ] {
        fs::write(bucket.file(FILE), contents).unwrap();
        assert!(matches!(fetch().await, Err(PackError::InvalidInstaller)));
    }
    fs::write(bucket.file(FILE), DATA).unwrap();
    drop(fetch().await.unwrap());
    assert_eq!(fs::read(&path).unwrap(), DATA);
    assert_eq!(fs::read_dir(dir.path()).unwrap().count(), 1);
}

#[test]
fn removes_only_installers_that_are_no_longer_needed() {
    let dir = tempfile::tempdir().unwrap();
    let folder = dir.path().join("Updates");
    fs::create_dir(&folder).unwrap();
    for name in [FILE, "IELTS-Expert-1.2.4-Setup.exe", "private.exe"] {
        fs::write(folder.join(name), DATA).unwrap();
    }
    remove_installed(&AppConfiguration {
        version: "1.2.3".into(),
        folder: dir.path().to_string_lossy().into_owned(),
        ..Default::default()
    });
    assert!(!folder.join(FILE).exists());
    assert!(folder.join("IELTS-Expert-1.2.4-Setup.exe").exists());
    assert!(folder.join("private.exe").exists());
}
