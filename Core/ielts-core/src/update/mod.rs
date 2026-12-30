//! New versions of the app and of the question pack.

mod app_release;
mod pack_release;
mod release_notes;
mod semantic_version;
mod update_model;
mod windows_installer;

pub use app_release::{AppRelease, ReleaseAsset};
pub use pack_release::PackRelease;
pub use semantic_version::SemanticVersion;
pub use update_model::{
    AppUpdate, PackUpdate, UpdateCheck, UpdateModel, UpdateObserver, UpdateState,
};
pub use windows_installer::{WindowsInstaller, download_windows_installer};
