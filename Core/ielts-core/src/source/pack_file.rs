use std::fs::{File, OpenOptions};
use std::io::{self, ErrorKind};
use std::path::Path;

use crate::PackError;
use crate::format::PackEntry;

/// An open file that is read and written at given positions, so several tasks can use it at the same time. It can still be renamed and deleted, on Windows as well.
#[derive(Debug)]
pub(crate) struct PackFile(File);

impl PackFile {
    pub fn open(path: &Path, options: &OpenOptions) -> io::Result<Self> {
        options.open(path).map(Self)
    }

    pub fn length(&self) -> io::Result<u64> {
        Ok(self.0.metadata()?.len())
    }

    /// Makes an empty file as long as the pack. Only the parts that are written later take space on the disk.
    pub fn reserve(&self, length: u64) -> io::Result<()> {
        // Without this, writing the end of the file would first fill everything before it with zeros.
        #[cfg(windows)]
        set_sparse(&self.0);
        self.0.set_len(length)
    }

    /// Waits until everything is on the disk. Some file systems can't do that, but the file works there as well.
    pub fn save(&self) {
        let _ = self.0.sync_all();
    }

    pub fn read(&self, offset: u64, count: usize) -> Result<Vec<u8>, PackError> {
        let mut data = Vec::new();
        data.try_reserve_exact(count).map_err(io::Error::from)?;
        data.resize(count, 0);
        let mut done = 0;
        while done < count {
            match read_at(&self.0, &mut data[done..], offset + done as u64) {
                Ok(0) => return Err(PackError::Corrupted("the data is truncated".into())),
                Ok(read) => done += read,
                Err(error) if error.kind() == ErrorKind::Interrupted => {}
                Err(error) => return Err(error.into()),
            }
        }
        Ok(data)
    }

    /// The content of an entry, not yet checked.
    pub fn read_entry(&self, entry: &PackEntry) -> Result<Vec<u8>, PackError> {
        let count = usize::try_from(entry.length).map_err(io::Error::other)?;
        self.read(entry.offset, count)
    }

    pub fn write(&self, data: &[u8], offset: u64) -> io::Result<()> {
        let mut done = 0;
        while done < data.len() {
            match write_at(&self.0, &data[done..], offset + done as u64) {
                Ok(0) => return Err(ErrorKind::WriteZero.into()),
                Ok(written) => done += written,
                Err(error) if error.kind() == ErrorKind::Interrupted => {}
                Err(error) => return Err(error),
            }
        }
        Ok(())
    }
}

#[cfg(unix)]
use std::os::unix::fs::FileExt;
#[cfg(windows)]
use std::os::windows::fs::FileExt;

#[cfg(unix)]
fn read_at(file: &File, data: &mut [u8], offset: u64) -> io::Result<usize> {
    file.read_at(data, offset)
}

#[cfg(unix)]
fn write_at(file: &File, data: &[u8], offset: u64) -> io::Result<usize> {
    file.write_at(data, offset)
}

/// This also moves the position of the file, which nobody uses.
#[cfg(windows)]
fn read_at(file: &File, data: &mut [u8], offset: u64) -> io::Result<usize> {
    file.seek_read(data, offset)
}

#[cfg(windows)]
fn write_at(file: &File, data: &[u8], offset: u64) -> io::Result<usize> {
    file.seek_write(data, offset)
}

/// Disks with another file system than NTFS don't support this. The pack still works there, but takes its full size from the start.
#[cfg(windows)]
fn set_sparse(file: &File) {
    use std::os::windows::io::AsRawHandle;
    use std::ptr::{null, null_mut};
    use windows_sys::Win32::System::IO::DeviceIoControl;
    use windows_sys::Win32::System::Ioctl::FSCTL_SET_SPARSE;

    let mut returned = 0;
    // SAFETY: the handle is open as long as the file is borrowed, and this request takes no input and gives no output.
    unsafe {
        DeviceIoControl(
            file.as_raw_handle(),
            FSCTL_SET_SPARSE,
            null(),
            0,
            null_mut(),
            0,
            &mut returned,
            null_mut(),
        );
    }
}

#[cfg(test)]
mod tests {
    use std::thread;
    use std::time::{Duration, Instant};

    use super::*;

    fn create(directory: &tempfile::TempDir) -> PackFile {
        let mut options = File::options();
        options.read(true).write(true).create_new(true);
        PackFile::open(&directory.path().join("file"), &options).unwrap()
    }

    #[test]
    fn reserved_files_are_filled_in_any_order() {
        let directory = tempfile::tempdir().unwrap();
        let file = create(&directory);
        file.reserve(1 << 20).unwrap();
        assert_eq!(file.length().unwrap(), 1 << 20);
        file.write(b"end", (1 << 20) - 3).unwrap();
        file.write(b"start", 0).unwrap();
        assert_eq!(file.read(0, 6).unwrap(), b"start\0");
        assert_eq!(file.read((1 << 20) - 4, 4).unwrap(), b"\0end");
        let truncated = PackError::Corrupted("the data is truncated".into());
        assert_eq!(file.read((1 << 20) - 2, 3), Err(truncated));
    }

    /// A new online pack must not take the size of the whole pack on the disk.
    #[test]
    fn reserved_files_take_no_space() {
        const LENGTH: u64 = 3 << 30;
        let directory = tempfile::tempdir().unwrap();
        let file = create(&directory);
        let started = Instant::now();
        file.reserve(LENGTH).unwrap();
        file.write(&[1, 2, 3], LENGTH - 3).unwrap();
        assert_eq!(file.length().unwrap(), LENGTH);
        // Filling three gigabytes with zeros takes longer than this on any disk.
        assert!(started.elapsed() < Duration::from_secs(1));
        #[cfg(windows)]
        {
            use std::os::windows::fs::MetadataExt;
            use windows_sys::Win32::Storage::FileSystem::FILE_ATTRIBUTE_SPARSE_FILE;
            let attributes = file.0.metadata().unwrap().file_attributes();
            assert_ne!(attributes & FILE_ATTRIBUTE_SPARSE_FILE, 0);
        }
    }

    #[test]
    fn threads_read_and_write_at_the_same_time() {
        let directory = tempfile::tempdir().unwrap();
        let file = create(&directory);
        file.reserve(8 * 4096).unwrap();
        thread::scope(|scope| {
            for number in 0..8_u8 {
                let file = &file;
                scope.spawn(move || {
                    let offset = u64::from(number) * 4096;
                    for round in 0..50 {
                        let data = [number ^ round; 4096];
                        file.write(&data, offset).unwrap();
                        assert_eq!(file.read(offset, 4096).unwrap(), data);
                    }
                });
            }
        });
    }

    #[test]
    fn sizes_that_do_not_fit_into_the_memory_are_an_error() {
        let directory = tempfile::tempdir().unwrap();
        assert!(matches!(
            create(&directory).read(0, usize::MAX),
            Err(PackError::Io(_))
        ));
    }
}
