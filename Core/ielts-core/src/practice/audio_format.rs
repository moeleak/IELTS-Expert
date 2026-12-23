use crate::Num;

/// What the header of an audio file tells: how long it plays, and which part of it contains sound.
///
/// Players learn the duration of an MP3 file only while playing it. All files in question packs have a constant bit rate, so it follows from their size.
#[derive(Debug, Clone, PartialEq, uniffi::Record)]
pub struct AudioFormat {
    /// "audio/mpeg" or "audio/wav".
    pub content_type: String,
    pub start: Num,
    pub length: Num,
    /// In seconds.
    pub duration: f64,
}

/// Thousands of bits per second.
const LAYER_THREE_V1: [usize; 15] = [
    0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320,
];
const LAYER_THREE_V2: [usize; 15] = [0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160];

impl AudioFormat {
    /// Nothing when the data is neither MP3 nor WAV.
    pub fn read(data: &[u8]) -> Option<Self> {
        if data.starts_with(b"RIFF") {
            Self::read_wave(data)
        } else {
            Self::read_mp3(data)
        }
    }

    fn read_mp3(data: &[u8]) -> Option<Self> {
        let mut start = 0;
        // The title and picture before the sound. Its size has seven bits per byte.
        while let Some(tag @ [b'I', b'D', b'3', _, _, flags, a, b, c, d, _, ..]) = data.get(start..)
        {
            let size = [a, b, c, d]
                .iter()
                .fold(0, |size, byte| size << 7 | usize::from(**byte));
            let footer = if flags & 0x10 == 0 { 0 } else { 10 };
            start += (10 + size + footer).min(tag.len());
        }
        let mut sound = data.get(start..)?;
        if let Some(position) = sound.len().checked_sub(128)
            && position > 0
            && sound[position..].starts_with(b"TAG")
        {
            sound = &sound[..position];
        }
        let (skipped, rate) = sound
            .windows(4)
            .enumerate()
            .find_map(|(position, header)| Some((position, bit_rate(header)?)))?;
        let length = sound.len() - skipped;
        Some(Self {
            content_type: "audio/mpeg".into(),
            start: Num::try_from(start + skipped).ok()?,
            length: Num::try_from(length).ok()?,
            duration: length as f64 * 8.0 / rate as f64,
        })
    }

    fn read_wave(data: &[u8]) -> Option<Self> {
        if data.get(8..12)? != b"WAVE" {
            return None;
        }
        let number = |offset: usize| {
            let bytes = data.get(offset..offset + 4)?;
            Some(u32::from_le_bytes(bytes.try_into().ok()?))
        };
        let mut bytes_per_second = 0;
        let mut offset = 12;
        loop {
            let size = number(offset + 4)? as usize;
            match &data[offset..offset + 4] {
                b"fmt " => bytes_per_second = number(offset + 16).unwrap_or_default(),
                b"data" if bytes_per_second == 0 => return None,
                b"data" => {
                    // The size of a file that was never finished is too large.
                    let length = size.min(data.len() - offset - 8);
                    return Some(Self {
                        content_type: "audio/wav".into(),
                        start: 0,
                        length: Num::try_from(data.len()).ok()?,
                        duration: length as f64 / f64::from(bytes_per_second),
                    });
                }
                _ => {}
            }
            if size > data.len() {
                return None;
            }
            offset += 8 + size + size % 2;
        }
    }
}

/// Bits per second of the MPEG Layer III frame that starts here; nothing when there is none.
fn bit_rate(header: &[u8]) -> Option<usize> {
    if header[0] != 0xFF || header[1] & 0xE0 != 0xE0 {
        return None;
    }
    let (version, layer) = (header[1] >> 3 & 3, header[1] >> 1 & 3);
    let (rate, frequency) = (usize::from(header[2] >> 4), header[2] >> 2 & 3);
    if version == 1 || layer != 1 || matches!(rate, 0 | 15) || frequency == 3 {
        return None;
    }
    let rates = if version == 3 {
        LAYER_THREE_V1
    } else {
        LAYER_THREE_V2
    };
    Some(rates[rate] * 1000)
}

#[cfg(test)]
mod tests {
    use super::*;

    /// A frame header with 128 kbit/s and 44.1 kHz, followed by silence.
    fn sound(length: usize) -> Vec<u8> {
        let mut data = vec![0xFF, 0xFB, 0x90, 0x00];
        data.resize(length, 0);
        data
    }

    fn read(data: &[u8]) -> (String, Num, Num, f64) {
        let format = AudioFormat::read(data).unwrap();
        (
            format.content_type,
            format.start,
            format.length,
            format.duration,
        )
    }

    #[test]
    fn duration_follows_from_the_size() {
        assert_eq!(read(&sound(32_000)), ("audio/mpeg".into(), 0, 32_000, 2.0));
        // MPEG 2 has other rates: 64 kbit/s and 22.05 kHz.
        let mut slow = sound(32_000);
        (slow[1], slow[2]) = (0xF3, 0x80);
        assert_eq!(read(&slow).3, 4.0);
    }

    #[test]
    fn tags_are_not_sound() {
        // 0x01 0x02 in the last two bytes is 130, because each byte has seven bits.
        let mut front = b"ID3\x04\0\0\0\0\x01\x02".to_vec();
        front.resize(140, 0);
        let mut back = b"TAG".to_vec();
        back.resize(128, 0);
        let data = [front.clone(), sound(16_000), back].concat();
        assert_eq!(read(&data), ("audio/mpeg".into(), 140, 16_000, 1.0));
        // A second tag, which has a footer of ten bytes.
        let second = [b"ID3\x04\0\x10\0\0\0\0".as_slice(), &[0; 10]].concat();
        let data = [front, second, sound(16_000)].concat();
        assert_eq!(read(&data), ("audio/mpeg".into(), 160, 16_000, 1.0));
    }

    fn wave(bytes_per_second: u32, size: u32) -> Vec<u8> {
        let mut data = b"RIFF\0\0\0\0WAVEfmt \x10\0\0\0\x01\0\x01\0".to_vec();
        data.extend(8000_u32.to_le_bytes());
        data.extend(bytes_per_second.to_le_bytes());
        data.extend(b"\x02\0\x10\0data");
        data.extend(size.to_le_bytes());
        data.resize(44 + 24_000, 0);
        data
    }

    #[test]
    fn wave_has_its_duration_in_the_header() {
        for size in [24_000, u32::MAX] {
            let expected = ("audio/wav".into(), 0, 24_044, 1.5);
            assert_eq!(read(&wave(16_000, size)), expected);
        }
        assert_eq!(AudioFormat::read(&wave(0, 24_000)), None);
    }

    #[test]
    fn other_data_is_rejected() {
        for text in [
            "",
            "ID3",
            "RIFF",
            "RIFF0000WAVEdata",
            "This is text, not sound.",
            "ID3\u{4}\0\0\u{7F}\u{7F}\u{7F}\u{7F}and nothing else",
            "RIFF0000WAVEfmt \u{10}\0\0\0",
        ] {
            assert_eq!(AudioFormat::read(text.as_bytes()), None, "{text}");
        }
    }
}
