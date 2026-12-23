use serde::Deserialize;

use super::semantic_version::{SemanticVersion, is_newer};

/// The fields used from the `releases/latest` endpoint of GitHub.
#[derive(Debug, Clone, PartialEq, Eq, Deserialize)]
pub struct AppRelease {
    #[serde(rename = "tag_name")]
    pub tag: String,
    #[serde(rename = "body")]
    pub notes: Option<String>,
    #[serde(rename = "draft")]
    pub is_draft: bool,
    #[serde(rename = "prerelease")]
    pub is_prerelease: bool,
    pub assets: Vec<ReleaseAsset>,
}

#[derive(Debug, Clone, PartialEq, Eq, Deserialize)]
pub struct ReleaseAsset {
    pub name: String,
    #[serde(rename = "browser_download_url")]
    pub download_url: String,
    pub size: u64,
}

impl AppRelease {
    pub fn endpoint(repository: &str) -> String {
        format!("https://api.github.com/repos/{repository}/releases/latest")
    }

    pub fn is_newer(&self, current: &str) -> bool {
        !self.is_draft && !self.is_prerelease && is_newer(&self.tag, current)
    }

    /// The first section of the notes, without its heading. The sections after it explain the download and installation.
    pub fn changes(&self) -> String {
        let notes = self.notes.as_deref().unwrap_or_default();
        let text = notes.replace("\r\n", "\n");
        let text = text.trim();
        if !text.starts_with("## ") {
            return text.into();
        }
        let section = text.find('\n').map_or("", |start| &text[start..]);
        let end = section.find("\n## ").unwrap_or(section.len());
        section[..end].trim().into()
    }

    /// The installer for Windows. It updates both editions; the offline edition keeps its question pack.
    pub fn windows_installer(&self, repository: &str) -> Option<&str> {
        let version: SemanticVersion = self.tag.parse().ok()?;
        self.download(&format!("IELTS-Expert-{version}-Setup.exe"), repository)
    }

    /// The disk image of the standard edition for the Mac.
    pub fn mac_installer(&self, repository: &str) -> Option<&str> {
        let version: SemanticVersion = self.tag.parse().ok()?;
        self.download(&format!("IELTS-Expert-{version}.dmg"), repository)
    }

    /// The disk image of the offline edition for the Mac exceeds GitHub's limit of 2 GiB per file and consists of several files, so this is the page that lists them.
    pub fn mac_offline_page(&self, repository: &str) -> Option<String> {
        let version: SemanticVersion = self.tag.parse().ok()?;
        let name = format!("IELTS-Expert-Offline-{version}.dmg");
        let has_image = self.assets.iter().any(|asset| asset.name == name);
        has_image.then(|| format!("https://github.com/{repository}/releases/tag/{}", self.tag))
    }

    /// A file attached to the release. Only addresses in the configured repository are accepted.
    fn download(&self, name: &str, repository: &str) -> Option<&str> {
        let folder = format!("https://github.com/{repository}/releases/download/");
        let mut assets = self.assets.iter();
        let asset =
            assets.find(|asset| asset.name == name && is_file_in(&asset.download_url, &folder));
        asset.map(|asset| asset.download_url.as_str())
    }
}

/// GitHub ignores the case of a repository. After the folder come the tag and the name of the file; anything that could lead out of it is refused.
fn is_file_in(address: &str, folder: &str) -> bool {
    let Some((start, file)) = address.split_at_checked(folder.len()) else {
        return false;
    };
    let is_plain = |part: &str| {
        let is_allowed = |byte: u8| byte.is_ascii_alphanumeric() || b"-_.".contains(&byte);
        !matches!(part, "" | "." | "..") && part.bytes().all(is_allowed)
    };
    start.eq_ignore_ascii_case(folder) && file.split('/').all(is_plain)
}

#[cfg(test)]
mod tests {
    use serde_json::{from_value, json};

    use super::*;

    const DOWNLOADS: &str = "https://github.com/me/ielts/releases/download/v1.10.0/";

    fn release(tag: &str, assets: &[(&str, &str)]) -> AppRelease {
        let assets = assets.iter().map(|(name, address)| {
            json!({"name": name, "browser_download_url": address, "size": 5, "extra": 1})
        });
        let release = json!({
            "tag_name": tag, "body": "Notes", "draft": false, "prerelease": false, "extra": 1,
            "assets": assets.collect::<Vec<_>>(),
        });
        from_value(release).unwrap()
    }

    /// A release with the files of both apps in the folder of its tag.
    fn complete(tag: &str) -> AppRelease {
        let names = [
            "IELTS-Expert-1.10.0.dmg",
            "IELTS-Expert-1.10.0-Setup.exe",
            "IELTS-Expert-Offline-1.10.0.dmg",
        ];
        let addresses = names.map(|name| format!("{DOWNLOADS}{name}"));
        let assets: Vec<_> = names
            .into_iter()
            .zip(addresses.iter().map(String::as_str))
            .collect();
        release(tag, &assets)
    }

    #[test]
    fn only_published_versions_are_newer() {
        let release = complete("v1.10.0");
        assert!(release.is_newer("1.9.0") && !release.is_newer("1.10"));
        assert!(!complete("nightly").is_newer("1.0"));
        for (is_draft, is_prerelease) in [(true, false), (false, true)] {
            let release = AppRelease {
                is_draft,
                is_prerelease,
                ..release.clone()
            };
            assert!(!release.is_newer("1.0"));
        }
        assert_eq!(
            AppRelease::endpoint("me/ielts"),
            "https://api.github.com/repos/me/ielts/releases/latest"
        );
    }

    #[test]
    fn installers_only_come_from_the_repository() {
        let release = complete("v1.10.0");
        assert_eq!(
            release.windows_installer("Me/ielts"),
            Some(format!("{DOWNLOADS}IELTS-Expert-1.10.0-Setup.exe").as_str())
        );
        assert_eq!(
            release.mac_installer("Me/ielts"),
            Some(format!("{DOWNLOADS}IELTS-Expert-1.10.0.dmg").as_str())
        );
        for (release, repository) in [
            (&release, "other/ielts"),
            (&complete("v1.11.0"), "me/ielts"),
            (&complete("nightly"), "me/ielts"),
        ] {
            assert_eq!(release.windows_installer(repository), None);
            assert_eq!(release.mac_installer(repository), None);
        }
    }

    #[test]
    fn other_addresses_are_refused() {
        for address in [
            "http://github.com/me/ielts/releases/download/a.exe",
            "https://evil.com/me/ielts/releases/download/a.exe",
            "https://github.com@evil.com/me/ielts/releases/download/a.exe",
            "https://github.com/me/ielts/releases/download/../../../../evil/x/releases/a.exe",
            "https://github.com/me/ielts/releases/download/%2e%2e/%2e%2e/a.exe",
            "https://github.com/me/ielts/releases/download/..\\..\\a.exe",
            "https://github.com/me/ielts/releases/download/",
            "https://github.com/é/ielts/releases/download/a.exe",
            "",
        ] {
            let assets = [
                ("IELTS-Expert-1.10.0-Setup.exe", address),
                ("IELTS-Expert-1.10.0.dmg", address),
            ];
            let release = release("v1.10.0", &assets);
            assert_eq!(release.windows_installer("me/ielts"), None, "{address}");
            assert_eq!(release.mac_installer("me/ielts"), None, "{address}");
        }
    }

    #[test]
    fn offline_images_are_listed_on_a_page() {
        assert_eq!(
            complete("v1.10.0").mac_offline_page("me/ielts").as_deref(),
            Some("https://github.com/me/ielts/releases/tag/v1.10.0")
        );
        let older = release("v1.10.0", &[("IELTS-Expert-Offline-1.9.0.dmg", "")]);
        assert_eq!(older.mac_offline_page("me/ielts"), None);
    }

    #[test]
    fn releases_may_have_no_notes() {
        let mut release = complete("v1.10.0");
        assert_eq!(release.changes(), "Notes");
        release.notes = None;
        assert_eq!(release.changes(), "");
    }
}
