//! The command line tool for question packs. It imports the original data, and it is not part of the apps.

mod arguments;
mod commands;
mod importer;
mod summary;

use std::process::ExitCode;

use anyhow::{Result, bail};

use arguments::Arguments;

const USAGE: &str = "\
Usage:
  ieltspack build <data directory> -o <output directory> --version <pack version> [--min-app <minimum app version>]
  ieltspack sample <output file>
  ieltspack info <pack>
  ieltspack verify <pack>
  ieltspack extract <pack> <path in the pack> [-o <file>]";

#[tokio::main]
async fn main() -> ExitCode {
    let arguments = std::env::args_os().skip(1);
    let arguments = arguments.map(|argument| argument.to_string_lossy().into_owned());
    match run(Arguments::new(arguments)).await {
        Ok(()) => ExitCode::SUCCESS,
        Err(error) => {
            eprintln!("{error:#}");
            ExitCode::FAILURE
        }
    }
}

async fn run(mut arguments: Arguments) -> Result<()> {
    match arguments.next().as_deref() {
        Some("build") => commands::build::run(arguments),
        Some("sample") => commands::sample::run(arguments),
        Some("info") => commands::inspect::info(arguments).await,
        Some("verify") => commands::inspect::verify(arguments).await,
        Some("extract") => commands::inspect::extract(arguments).await,
        _ => bail!(USAGE),
    }
}
