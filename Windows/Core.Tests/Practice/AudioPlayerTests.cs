using System.Globalization;
using IELTSExpert.Core.Format;
using IELTSExpert.Core.Practice;

namespace IELTSExpert.Core.Tests.Practice;

[TestClass]
public sealed class AudioPlayerTests : IDisposable
{
    private readonly ManualTime time = new();
    private readonly List<SilentAudioOutput> outputs = [];
    private readonly AudioPlayer player;

    /// <summary>An opening of 4 seconds, two parts of 10 and 20 seconds, and an ending of 6 seconds.</summary>
    public AudioPlayerTests() => player = Player(new AudioTrack(Make.Sound(4), "intro"), new AudioTrack(Make.Sound(10), "a", 0), new AudioTrack(Make.Sound(20), "b", 1), new AudioTrack(Make.Sound(6), "outro"));

    public void Dispose() => player.Dispose();

    private AudioPlayer Player(params AudioTrack[] tracks) => new(tracks, (_, format) =>
    {
        var output = new SilentAudioOutput(format.Duration, time);
        outputs.Add(output);
        return output;
    }, time);

    private string State => string.Create(CultureInfo.InvariantCulture, $"{player.TrackIndex} {player.CurrentTime:0.0} {(player.IsPlaying ? "playing" : "paused")}");

    [TestMethod]
    public void TracksPlayInOrder()
    {
        Assert.AreEqual(40, player.TotalDuration);
        player.Play();
        time.Advance(3);
        Assert.AreEqual("0 3.0 playing", State);
        Assert.IsNull(player.CurrentUnit);
        time.Advance(3);
        Assert.AreEqual("1 2.0 playing", State);
        Assert.AreEqual(0, player.CurrentUnit);
        time.Advance(35);
        Assert.AreEqual("3 6.0 paused", State);
        // Playing again starts the last track over.
        player.Play();
        time.Advance(1);
        Assert.AreEqual("3 1.0 playing", State);
    }

    [TestMethod]
    public void PausingKeepsThePosition()
    {
        player.Play();
        time.Advance(1.5);
        player.Toggle();
        time.Advance(10);
        Assert.AreEqual("0 1.5 paused", State);
        player.Skip(1);
        player.Toggle();
        time.Advance(1);
        Assert.AreEqual("0 3.5 playing", State);
        player.Skip(-60);
        Assert.AreEqual("0 0.0 playing", State);
    }

    [TestMethod]
    public void SpeedAppliesToEveryTrack()
    {
        player.Rate = 2;
        player.Play();
        time.Advance(1);
        Assert.AreEqual("0 2.0 playing", State);
        time.Advance(2);
        Assert.AreEqual("1 2.0 playing", State);
        player.Rate = 0.5;
        time.Advance(2);
        Assert.AreEqual("1 3.0 playing", State);
    }

    [TestMethod]
    [DataRow(0.0, "0 0.0 paused")]
    [DataRow(4.0, "1 0.0 paused")]
    [DataRow(15.0, "2 1.0 paused")]
    [DataRow(39.0, "3 5.0 paused")]
    [DataRow(500.0, "3 6.0 paused")]
    public void PositionInTheWholeExamFindsTheTrack(double offset, string expected)
    {
        player.SeekOverall(offset);
        Assert.AreEqual(expected, State);
    }

    [TestMethod]
    public void ReviewStopsAfterEachPart()
    {
        player.StopsAfterTrack = true;
        player.Select(0);
        Assert.AreEqual("1 0.0 paused", State);
        player.Play();
        time.Advance(15);
        Assert.AreEqual("1 10.0 paused", State);
        player.Seek(3);
        player.Select(0);
        Assert.AreEqual("1 3.0 paused", State);
        player.Select(1);
        Assert.AreEqual("2 0.0 paused", State);
        player.Select(9);
        Assert.AreEqual(2, player.TrackIndex);
    }

    [TestMethod]
    public void SentenceStopsAtItsEnd()
    {
        player.Select(1);
        player.Seek(2);
        player.StopTime = 3.5;
        player.Play();
        time.Advance(5);
        Assert.AreEqual("2 3.5 paused", State);
        Assert.IsNull(player.StopTime);
        player.Play();
        time.Advance(5);
        Assert.AreEqual("2 8.5 playing", State);
    }

    [TestMethod]
    public void LoopRepeats()
    {
        player.Select(0);
        player.Loop = (8, 9.5);
        player.Seek(8);
        player.Play();
        time.Advance(4);
        Assert.AreEqual("1 9.0 playing", State);
        // The end of a loop may be after the end of the track.
        player.Loop = (8, 10.5);
        time.Advance(2);
        Assert.AreEqual("1 9.0 playing", State);
        // Another unit has other sentences.
        player.Select(1);
        Assert.IsNull(player.Loop);
    }

    [TestMethod]
    public void MissingSoundDeviceIsReported()
    {
        player.Play();
        outputs[1].Fail("a track that isn't playing");
        Assert.IsNull(player.Error);
        outputs[0].Fail("no device");
        Assert.AreEqual("no device", player.Error);
        Assert.IsFalse(player.IsPlaying);
        player.Play();
        Assert.IsNull(player.Error);
    }

    [TestMethod]
    public void PlayingAgainAfterAFailureContinuesAtThePosition()
    {
        player.Select(1);
        player.Seek(7);
        outputs[2].Defect = "no device";
        player.Play();
        time.Advance(1);
        Assert.AreEqual(("no device", "2 7.0 paused"), (player.Error, State));
        player.Play();
        time.Advance(1);
        Assert.AreEqual(("no device", "2 7.0 paused"), (player.Error, State), "it failed again");
        outputs[2].Defect = null;
        outputs[2].Position = 0;
        player.Play();
        time.Advance(1);
        Assert.AreEqual((null, "2 8.0 playing"), (player.Error, State));
    }

    [TestMethod]
    public void FailureOfALaterTrackAppearsWhenItsTurnComes()
    {
        outputs[1].Defect = "no device";
        outputs[1].Fail("no device");
        player.Play();
        time.Advance(3);
        Assert.AreEqual((null, "0 3.0 playing"), (player.Error, State));
        time.Advance(2);
        Assert.AreEqual(("no device", "1 0.0 paused"), (player.Error, State));
    }

    [TestMethod]
    public void AnotherTrackHasAnotherDuration()
    {
        var log = new ChangeLog(player);
        player.Select(1);
        Assert.AreEqual("TrackIndex Duration CurrentUnit", log.Take());
        Assert.AreEqual((20.0, 1), (player.Duration, player.CurrentUnit));
    }

    [TestMethod]
    public void BrokenSoundIsRejectedAndNothingStaysOpen()
    {
        outputs.Clear();
        var error = Assert.ThrowsExactly<PackException>(() => Player(new AudioTrack(Make.Sound(1), "good"), new AudioTrack([1, 2, 3], "media/bad.mp3")));
        Assert.Contains("media/bad.mp3", error.Message);
        Assert.HasCount(1, outputs);
    }

    [TestMethod]
    public void NothingHappensAfterDisposing()
    {
        player.Play();
        player.Dispose();
        time.Advance(60);
        // The report was already on its way.
        outputs[0].Fail("no device");
        player.Play();
        player.Seek(2);
        Assert.IsFalse(player.IsPlaying);
        Assert.AreEqual((0, null), (player.TrackIndex, player.Error));
    }
}
