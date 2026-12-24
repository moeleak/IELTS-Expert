use serde::{Deserialize, Serialize};

use super::semantic_version::{SemanticVersion, is_newer};
use crate::PackError;

/// The `latest.json` in the bucket, which names the newest pack.
#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize, uniffi::Record)]
#[serde(rename_all = "camelCase")]
pub struct PackRelease {
    #[serde(rename = "packID")]
    pub pack_id: String,
    pub version: String,
    pub file: String,
    pub size: u64,
    pub minimum_app_version: String,
}

impl PackRelease {
    pub const FILE_NAME: &str = "latest.json";

    /// Where the bucket names its newest pack.
    pub fn endpoint(folder: &str) -> String {
        address_in(folder, Self::FILE_NAME)
    }

    /// The file can only give a name; downloads always come from the built-in bucket.
    pub fn address_in(&self, folder: &str) -> Result<String, PackError> {
        let is_allowed = |byte: u8| byte.is_ascii_alphanumeric() || b"-_.".contains(&byte);
        let is_name = self.file.ends_with(".ieltspack")
            && !self.file.starts_with('.')
            && self.file.bytes().all(is_allowed);
        if is_name {
            Ok(address_in(folder, &self.file))
        } else {
            Err(PackError::InvalidPath(self.file.clone()))
        }
    }

    pub fn is_newer(&self, installed: &str) -> bool {
        is_newer(&self.version, installed)
    }

    pub fn supports(&self, app_version: &str) -> bool {
        let required = self.minimum_app_version.parse::<SemanticVersion>();
        let current = app_version.parse::<SemanticVersion>();
        matches!((current, required), (Ok(current), Ok(required)) if current >= required)
    }
}

/// Adds a file name to the address of a folder, with or without a slash at its end.
fn address_in(folder: &str, name: &str) -> String {
    format!("{}/{name}", folder.trim_end_matches('/'))
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::model::json;

    fn release(file: &str) -> PackRelease {
        PackRelease {
            pack_id: "p".into(),
            version: "2".into(),
            file: file.into(),
            size: 1,
            minimum_app_version: "1.2".into(),
        }
    }

    #[test]
    fn releases_only_resolve_inside_the_bucket() {
        for folder in [
            "https://bucket.example.com/ielts",
            "https://bucket.example.com/ielts/",
        ] {
            assert_eq!(
                release("IELTS-Expert-2.ieltspack")
                    .address_in(folder)
                    .unwrap(),
                "https://bucket.example.com/ielts/IELTS-Expert-2.ieltspack"
            );
            for file in [
                "../x.ieltspack",
                "https://evil.com/x.ieltspack",
                "x.dmg",
                ".ieltspack",
                "a b.ieltspack",
                "é.ieltspack",
                "",
            ] {
                assert_eq!(
                    release(file).address_in(folder),
                    Err(PackError::InvalidPath(file.into()))
                );
            }
        }
    }

    #[test]
    fn versions_decide_about_an_update() {
        let release = release("x");
        assert!(release.is_newer("1.9") && !release.is_newer("2.0"));
        assert!(release.supports("1.10") && !release.supports("1.1.9"));
        assert!(release.supports("1.2.0") && !release.supports("nightly"));
    }

    #[test]
    fn the_file_is_easy_to_read() {
        let written = "{\n  \"file\" : \"x\",\n  \"minimumAppVersion\" : \"1.2\",\n  \"packID\" : \"p\",\n  \"size\" : 1,\n  \"version\" : \"2\"\n}";
        assert_eq!(json::write_pretty(&release("x")), written.as_bytes());
        assert_eq!(
            serde_json::from_str::<PackRelease>(written).unwrap(),
            release("x")
        );
    }
}
