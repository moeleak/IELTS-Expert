namespace IELTSExpert.Core.Tests;

[TestClass]
public class StateComparisonTests
{
    private static IntensiveRunState State(params DictationWord[] words) => new(1, false, true, new Dictionary<int, DictationWord[]> { [3] = words });

    [TestMethod]
    public void CopiesAreComparedByTheirContent()
    {
        DictationWord bee = new("bee", DictationState.Correct), roof = new("roof", DictationState.Missed);
        Assert.IsEmpty(StateComparison.Changes(State(bee, roof), State(bee with { }, roof with { })));
        Assert.AreSequenceEqual(["Results"], StateComparison.Changes(State(bee, roof), State(roof, bee)));
        Assert.AreSequenceEqual(["Results"], StateComparison.Changes(State(bee), State(bee, roof)));
        Assert.AreSequenceEqual(["Current", "IsLooping"], StateComparison.Changes(State(bee), State(bee) with { Current = null, IsLooping = true }));
    }

    [TestMethod]
    public void VariantsAreCompared()
    {
        FullDownload running = new FullDownload.Running(new DownloadProgress(1, 2)), later = new FullDownload.Running(new DownloadProgress(2, 2));
        Assert.IsTrue(StateComparison.AreEqual(running, new FullDownload.Running(new DownloadProgress(1, 2))));
        Assert.IsFalse(StateComparison.AreEqual(running, later));
        Assert.IsFalse(StateComparison.AreEqual(running, new FullDownload.Idle()));
        Assert.IsFalse(StateComparison.AreEqual(null, running));
        Assert.IsTrue(StateComparison.AreEqual(null, null));
    }
}
