//! Moving and deleting files. On Windows a virus scanner or the search index may hold a new file for a moment.

use std::fs::{self, File};
use std::io::{self, ErrorKind, Write};
use std::path::{Path, PathBuf};
use std::thread;
use std::time::Duration;

use uuid::Uuid;

const ATTEMPTS: u64 = 10;

/// Opens or reads a file that another program may hold for a moment. A missing file is reported at once, because it must not be mistaken for one that can't be used now.
pub fn retry<T>(mut action: impl FnMut() -> io::Result<T>) -> io::Result<T> {
    let mut attempt = 1;
    loop {
        match action() {
            Err(error) if attempt < ATTEMPTS && error.kind() != ErrorKind::NotFound => {
                thread::sleep(Duration::from_millis(20 * attempt));
                attempt += 1;
            }
            result => return result,
        }
    }
}

/// Moves a file and replaces the one that is already there.
pub fn replace(from: &Path, to: &Path) -> io::Result<()> {
    retry(|| fs::rename(from, to))
}

/// A file that can't be deleted now is deleted at the next cleanup.
pub fn try_delete(path: &Path) {
    let _ = fs::remove_file(path);
}

/// Replaces a small file in one step, so that a power failure leaves either the old or the new content.
pub fn write_atomically(path: &Path, data: &[u8]) -> io::Result<()> {
    let (temporary, mut file) = TemporaryFile::create_for(path)?;
    file.write_all(data)?;
    file.sync_all()?;
    drop(file);
    temporary.replace(path)
}

/// The path of a file that is still being written, next to the one that it will replace. It is deleted when it wasn't finished. On Windows it has to be closed before that.
#[derive(Debug)]
pub struct TemporaryFile(PathBuf);

impl TemporaryFile {
    /// The file comes last, so that it is closed first.
    pub fn create_for(destination: &Path) -> io::Result<(Self, File)> {
        let name = destination.file_name().unwrap_or_default();
        let name = format!(".{}.{}.tmp", name.display(), Uuid::new_v4().simple());
        let path = destination.with_file_name(name);
        let file = File::create_new(&path)?;
        Ok((Self(path), file))
    }

    pub fn replace(self, destination: &Path) -> io::Result<()> {
        replace(&self.0, destination)
    }
}

impl Drop for TemporaryFile {
    fn drop(&mut self) {
        try_delete(&self.0);
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::testing::file_names;

    #[test]
    fn small_files_are_replaced_in_one_step() {
        let directory = tempfile::tempdir().unwrap();
        let path = directory.path().join("latest.json");
        for content in ["old", "new"] {
            write_atomically(&path, content.as_bytes()).unwrap();
            assert_eq!(fs::read_to_string(&path).unwrap(), content);
        }
        assert_eq!(file_names(directory.path()), ["latest.json"]);
    }

    #[test]
    fn failed_writes_leave_nothing_behind() {
        let directory = tempfile::tempdir().unwrap();
        // A folder with files can't be replaced by a file.
        let path = directory.path().join("folder");
        fs::create_dir(&path).unwrap();
        fs::write(path.join("a"), "").unwrap();
        assert!(write_atomically(&path, b"new").is_err());
        assert_eq!(file_names(directory.path()), ["folder"]);
    }

    #[test]
    fn held_files_are_tried_again_and_missing_ones_are_not() {
        let mut attempts = 0;
        let mut fail_twice = |kind: ErrorKind| {
            attempts += 1;
            if attempts % 3 == 0 {
                Ok(attempts)
            } else {
                Err(io::Error::from(kind))
            }
        };
        assert_eq!(
            retry(|| fail_twice(ErrorKind::PermissionDenied)).unwrap(),
            3
        );
        assert!(retry(|| fail_twice(ErrorKind::NotFound)).is_err());
        assert_eq!(attempts, 4);
    }
}
