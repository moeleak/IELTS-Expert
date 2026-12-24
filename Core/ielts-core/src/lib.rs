//! Everything that the Mac app and the Windows app have in common: the question pack, grading, the records and the course of every exercise.
//!
//! The apps only draw the interface, play the sound and keep the settings. They reach this library through UniFFI; see `docs/DEVELOPMENT.md`.

uniffi::setup_scaffolding!();

pub mod app;
mod error;
mod ffi;
pub mod format;
pub mod grading;
pub mod library;
pub mod localization;
pub mod model;
pub mod navigation;
pub mod practice;
pub mod source;
pub mod storage;
#[cfg(test)]
mod testing;
pub mod text;
pub mod update;

pub use error::PackError;
pub use ffi::{Cancellation, Num};
