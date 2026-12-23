//! Which answers are correct, and what they are worth.

pub mod answer_matcher;
mod grader;

pub use grader::{UnitGrade, estimate_band, grade};
