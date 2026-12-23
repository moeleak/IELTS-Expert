//! Everything that the Mac app and the Windows app have in common: the question pack, grading, the records and the course of every exercise.
//!
//! The apps only draw the interface, play the sound and keep the settings. They reach this library through UniFFI; see `docs/DEVELOPMENT.md`.

uniffi::setup_scaffolding!();

mod error;
mod ffi;
mod localization;

pub use error::PackError;
pub use ffi::{Cancellation, Num};
pub use localization::{
    FileSizeStyle, Language, LocalizedArgument, StringCatalog, answer_state, band_text,
    closest_language, file_size, file_size_in, join_list, language, register_catalog, set_language,
    translate, translate_error,
};
