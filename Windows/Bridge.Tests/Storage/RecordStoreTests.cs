namespace IELTSExpert.Core.Tests;

[TestClass]
public class RecordStoreTests
{
    [OneThreadTest]
    public async Task ChangesAreReportedByTheirKind()
    {
        using var sample = await Sample.OpenAsync();
        var store = sample.Store;
        List<RecordKinds> kinds = [];
        store.Changed += kinds.Add;
        var count = 0;
        store.Changed += _ => count = store.Annotations("sample-r1").Count;
        var text = TextContent.From("Bees live on roofs.");
        var id = store.Annotate("sample-r1", "passage", new TextSpan(0, 4), text, note: null)!.Value;
        Assert.AreEqual(("Bees", null), (store.Annotations("sample-r1").Single().Quote, store.Annotations("sample-r1").Single().Note));
        Assert.AreEqual(1, count, "it was already saved");
        Assert.IsTrue(store.UpdateNote(id, "insects"));
        Assert.IsTrue(store.DeleteAnnotation(id));
        Assert.AreEqual(0, count);
        Assert.AreSequenceEqual([RecordKinds.Annotations, RecordKinds.Annotations, RecordKinds.Annotations], kinds);
        kinds.Clear();
        Assert.IsEmpty(store.Attempts());
        Assert.IsEmpty(store.Essays());
        Assert.IsEmpty(kinds, "reading changes nothing");
    }

    /// <summary>Another list of the same records also hears about it, but not an exercise that has ended.</summary>
    [OneThreadTest]
    public async Task ListsFollowTheRecords()
    {
        using var sample = await Sample.OpenAsync();
        var (store, context) = (sample.Store, sample.Context);
        var changes = 0;
        store.Changed += _ => changes++;
        using (var run = await context.ExerciseAsync("sample-r1"))
        {
            run.Start();
            run.Session.Respond(1, "TRUE");
            run.Submit();
        }
        var row = context.HistoryRows().Single();
        Assert.AreEqual(("0/5", false), (row.Result.Replace(" ", "", StringComparison.Ordinal), row.IsEssay));
        Assert.IsInstanceOfType<Activity.Resume>(row.Activity);
        var group = context.MistakeGroups(Subject.Reading, includesMastered: false).Single();
        Assert.IsEmpty(context.MistakeGroups(Subject.Listening, includesMastered: true));
        Assert.AreEqual(store.OpenMistakeCount(), group.Mistakes.Length);
        changes = 0;
        Assert.IsTrue(store.SetMastered(group.Mistakes[0].Id, true));
        Assert.AreEqual((1, group.Mistakes.Length - 1), (changes, store.OpenMistakeCount()));

        using var review = await context.ResumeAsync(row.Id);
        Assert.AreEqual((true, "TRUE"), (review.Session.IsReview, review.Session.Response(1)));
        Assert.IsTrue(store.DeleteAttempt(row.Id));
        Assert.AreEqual(2, changes);
        Assert.IsEmpty(context.HistoryRows());
    }

    /// <summary>A new version of the pack is opened while an exercise goes on with the old one. The lists for the new one show what it saves.</summary>
    [OneThreadTest]
    public async Task ListsOfANewVersionHearAboutAnOpenExercise()
    {
        using var sample = await Sample.OpenAsync();
        using var run = await sample.Context.ExerciseAsync("sample-r1");
        run.Start();
        var store = sample.CreateStore();
        var (kinds, count) = (RecordKinds.None, 0);
        store.Changed += changed =>
        {
            kinds |= changed;
            count = store.OpenMistakeCount();
        };
        run.Session.Respond(1, "TRUE");
        run.Submit();
        Assert.AreEqual((RecordKinds.Attempts | RecordKinds.Mistakes, 5), (kinds, count));
    }

    /// <summary>The lists would only look empty.</summary>
    [OneThreadTest]
    [DataRow("history")]
    [DataRow("mistakes")]
    [DataRow("library")]
    [DataRow("exercise")]
    public async Task DamagedRecordsAreReportedByWhatReadsThem(string list)
    {
        using var sample = await Sample.OpenAsync();
        sample.DamageRecords();
        using IDisposable? opened = list switch
        {
            "library" => sample.Library.List(SidebarSection.Reading, sample.Context),
            "exercise" => await sample.Context.ExerciseAsync("sample-r1"),
            _ => null,
        };
        if (list == "history") Assert.IsEmpty(sample.Context.HistoryRows());
        if (list == "mistakes") Assert.IsEmpty(sample.Context.MistakeGroups(null, includesMastered: true));
        Assert.HasCount(1, sample.Failures);
    }

    [TestMethod]
    public void UnreadableRecordsAreNotReplaced()
    {
        using var directory = new TemporaryDirectory();
        var file = directory["Records.sqlite"];
        File.WriteAllText(file, new string('x', 4096));
        Assert.Throws<RecordException>(() => new RecordDatabase(file));
        Assert.AreEqual(4096, new FileInfo(file).Length);
    }
}
