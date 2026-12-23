using IELTSExpert.Core.Practice;

namespace IELTSExpert.Core.Tests.Practice;

[TestClass]
public class AudioFormatTests
{
    /// <summary>A frame header with 128 kbit/s and 44.1 kHz, followed by silence.</summary>
    private static byte[] Sound(int length) => [0xFF, 0xFB, 0x90, 0x00, .. new byte[length - 4]];

    [TestMethod]
    public void DurationFollowsFromTheSize()
    {
        var format = AudioFormat.Read(Sound(32_000))!.Value;
        Assert.AreEqual(("audio/mpeg", 0, 32_000, 2.0), (format.ContentType, format.Start, format.Length, format.Duration));
    }

    [TestMethod]
    public void TagsAreNotSound()
    {
        // 0x01 0x02 in the last two bytes is 130, because each byte has seven bits.
        byte[] front = [.. "ID3"u8, 4, 0, 0, 0, 0, 1, 2, .. new byte[130]], back = [.. "TAG"u8, .. new byte[125]];
        var format = AudioFormat.Read([.. front, .. Sound(16_000), .. back])!.Value;
        Assert.AreEqual((140, 16_000, 1.0), (format.Start, format.Length, format.Duration));
    }

    [TestMethod]
    public void WaveHasItsDurationInTheHeader()
    {
        byte[] wave = [.. "RIFF"u8, 0, 0, 0, 0, .. "WAVE"u8, .. "fmt "u8, 16, 0, 0, 0, 1, 0, 1, 0, .. BitConverter.GetBytes(8000), .. BitConverter.GetBytes(16_000), 2, 0, 16, 0, .. "data"u8, .. BitConverter.GetBytes(24_000), .. new byte[24_000]];
        var format = AudioFormat.Read(wave)!.Value;
        Assert.AreEqual(("audio/wav", 0, wave.Length, 1.5), (format.ContentType, format.Start, format.Length, format.Duration));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("ID3")]
    [DataRow("RIFF")]
    [DataRow("RIFF0000WAVEdata")]
    [DataRow("This is text, not sound.")]
    public void OtherDataIsRejected(string text) => Assert.IsNull(AudioFormat.Read(System.Text.Encoding.ASCII.GetBytes(text)));
}
