use crate::PackError;

/// The first 64 bytes of the file, all little-endian. See `Core/FORMAT.md` for the layout.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct PackHeader {
    pub minor: u16,
    pub flags: u32,
    pub index_offset: u64,
    pub index_length: u64,
    pub file_length: u64,
    pub index_crc: u32,
    pub entry_count: u32,
    /// From here to the end come the catalog, manifest and index, which are fetched in one request when the pack is online.
    pub tail_offset: u64,
}

const MAGIC: &[u8; 8] = b"IELTSPAK";

/// The index only holds paths and offsets and is far smaller than this; a larger value means the header is damaged.
const MAXIMUM_INDEX_LENGTH: u64 = 64 << 20;

/// The checksum of the header covers everything before it.
const CHECKSUM: usize = PackHeader::SIZE - 4;

impl PackHeader {
    pub const SIZE: usize = 64;
    pub const CURRENT_MAJOR: u16 = 1;
    pub const CURRENT_MINOR: u16 = 0;

    pub fn encode(&self) -> [u8; Self::SIZE] {
        let mut data = [0; Self::SIZE];
        let mut put = |offset: usize, bytes: &[u8]| {
            data[offset..offset + bytes.len()].copy_from_slice(bytes);
        };
        put(0, MAGIC);
        put(8, &Self::CURRENT_MAJOR.to_le_bytes());
        put(10, &self.minor.to_le_bytes());
        put(12, &self.flags.to_le_bytes());
        put(16, &self.index_offset.to_le_bytes());
        put(24, &self.index_length.to_le_bytes());
        put(32, &self.file_length.to_le_bytes());
        put(40, &self.index_crc.to_le_bytes());
        put(44, &self.entry_count.to_le_bytes());
        put(48, &self.tail_offset.to_le_bytes());
        let checksum = crc32fast::hash(&data[..CHECKSUM]);
        data[CHECKSUM..].copy_from_slice(&checksum.to_le_bytes());
        data
    }

    pub fn parse(data: &[u8]) -> Result<Self, PackError> {
        if !data.starts_with(MAGIC) {
            return Err(PackError::NotAPack);
        }
        let Some(data) = data.first_chunk::<{ Self::SIZE }>() else {
            return Err(PackError::Corrupted("the header is incomplete".into()));
        };
        let u16_at = |offset| u16::from_le_bytes(bytes_at(data, offset));
        let u32_at = |offset| u32::from_le_bytes(bytes_at(data, offset));
        let u64_at = |offset| u64::from_le_bytes(bytes_at(data, offset));

        let (major, minor) = (u16_at(8), u16_at(10));
        // Check the version first: an incompatible format may have a different header, which must not be reported as damage.
        if major != Self::CURRENT_MAJOR {
            return Err(PackError::UnsupportedVersion { major, minor });
        }
        if crc32fast::hash(&data[..CHECKSUM]) != u32_at(CHECKSUM) {
            return Err(PackError::Corrupted(
                "the header checksum doesn’t match".into(),
            ));
        }
        let header = Self {
            minor,
            flags: u32_at(12),
            index_offset: u64_at(16),
            index_length: u64_at(24),
            file_length: u64_at(32),
            index_crc: u32_at(40),
            entry_count: u32_at(44),
            tail_offset: u64_at(48),
        };
        if header.has_valid_offsets() {
            Ok(header)
        } else {
            Err(PackError::Corrupted(
                "an offset in the header is invalid".into(),
            ))
        }
    }

    fn has_valid_offsets(&self) -> bool {
        // No system has longer files.
        i64::try_from(self.file_length).is_ok()
            && self.index_length <= MAXIMUM_INDEX_LENGTH
            && self.index_offset.checked_add(self.index_length) == Some(self.file_length)
            && (Self::SIZE as u64..=self.index_offset).contains(&self.tail_offset)
    }
}

/// The caller asks for bytes inside the data only.
pub(super) fn bytes_at<const N: usize>(data: &[u8], offset: usize) -> [u8; N] {
    let mut bytes = [0; N];
    bytes.copy_from_slice(&data[offset..offset + N]);
    bytes
}
