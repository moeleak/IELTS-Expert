using System.Buffers.Binary;
using System.Text;

namespace IELTSExpert.Core.Practice;

/// <summary>
/// The duration of an audio file and the part of it that contains sound.
/// The player of Windows learns the duration of an MP3 file only while playing it. All files in question packs have a constant bit rate, so it follows from their size.
/// </summary>
public readonly record struct AudioFormat(string ContentType, int Start, int Length, double Duration)
{
    private static readonly int[] LayerThreeV1 = [0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320];
    private static readonly int[] LayerThreeV2 = [0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160];

    /// <summary>Null when the data is neither MP3 nor WAV.</summary>
    public static AudioFormat? Read(ReadOnlySpan<byte> data) => data.StartsWith("RIFF"u8) ? ReadWave(data) : ReadMP3(data);

    private static AudioFormat? ReadMP3(ReadOnlySpan<byte> data)
    {
        var start = 0;
        // The title and picture before the sound. Its size has seven bits per byte.
        while (data.Length - start > 10 && data[start..].StartsWith("ID3"u8))
        {
            var tag = data[start..];
            var hasFooter = (tag[5] & 0x10) != 0;
            start += 10 + (tag[6] << 21 | tag[7] << 14 | tag[8] << 7 | tag[9]) + (hasFooter ? 10 : 0);
        }
        var end = data.Length;
        if (end - start > 128 && data[(end - 128)..].StartsWith("TAG"u8)) end -= 128;
        for (; start + 4 <= end; start++)
        {
            if (BitRate(data[start..]) is { } rate) return new AudioFormat("audio/mpeg", start, end - start, (end - start) * 8.0 / rate);
        }
        return null;
    }

    /// <summary>Bits per second of the MPEG Layer III frame that starts here; null when there is none.</summary>
    private static int? BitRate(ReadOnlySpan<byte> header)
    {
        if (header[0] != 0xFF || (header[1] & 0xE0) != 0xE0) return null;
        var version = header[1] >> 3 & 3;
        var layer = header[1] >> 1 & 3;
        var rate = header[2] >> 4;
        var frequency = header[2] >> 2 & 3;
        if (version == 1 || layer != 1 || rate is 0 or 15 || frequency == 3) return null;
        return (version == 3 ? LayerThreeV1 : LayerThreeV2)[rate] * 1000;
    }

    private static AudioFormat? ReadWave(ReadOnlySpan<byte> data)
    {
        if (data.Length < 12 || !data[8..].StartsWith("WAVE"u8)) return null;
        var bytesPerSecond = 0;
        for (var offset = 12; offset + 8 <= data.Length;)
        {
            var size = BinaryPrimitives.ReadUInt32LittleEndian(data[(offset + 4)..]);
            var name = Encoding.ASCII.GetString(data.Slice(offset, 4));
            if (name == "fmt " && offset + 20 <= data.Length) bytesPerSecond = BinaryPrimitives.ReadInt32LittleEndian(data[(offset + 16)..]);
            if (name == "data") return bytesPerSecond <= 0 ? null : new AudioFormat("audio/wav", 0, data.Length, Math.Min(size, data.Length - offset - 8) / (double)bytesPerSecond);
            if (size > data.Length) return null;
            offset += 8 + (int)size + (int)(size & 1);
        }
        return null;
    }
}
