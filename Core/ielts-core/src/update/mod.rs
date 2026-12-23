//! New versions of the app and of the question pack.

mod app_release;
mod pack_release;
mod release_notes;
mod semantic_version;
mod update_model;

pub use app_release::{AppRelease, ReleaseAsset};
pub use pack_release::PackRelease;
pub use release_notes::plain_release_notes;
pub use semantic_version::{SemanticVersion, is_newer};
pub use update_model::{
    AppUpdate, PackUpdate, UpdateCheck, UpdateModel, UpdateObserver, UpdateState,
};
