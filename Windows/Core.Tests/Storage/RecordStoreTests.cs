using IELTSExpert.Core.Grading;
using IELTSExpert.Core.Model;
using IELTSExpert.Core.Storage;
using IELTSExpert.Core.Tests.Format;
using IELTSExpert.Core.Text;

namespace IELTSExpert.Core.Tests.Storage;

[TestClass]
public sealed class RecordStoreTests : IDisposable
{
    private readonly RecordDatabase database = new(":memory:");
    private readonly ManualTime time = new();
    private readonly RecordStore store;

    public RecordStoreTests() => store = new RecordStore(database, "pack", time);

    public void Dispose() => database.Dispose();

    private Attempt NewAttempt(string unit = "u", bool isMock = false) => new()
    {
        PackID = store.PackID, Subject = Subject.Reading, IsMock = isMock, Title = "Tïtle “1”", UnitIDs = [unit], StartedAt = time.GetUtcNow(), UpdatedAt = time.GetUtcNow(), Total = 40,
        Responses = new Dictionary<int, string> { [3] = "it’s", [1] = "\"茶\"" }, Flagged = [2, 7], Elapsed = 61.5,
    };

    [TestMethod]
    public void AttemptsAreReadBackUnchanged()
    {
        var attempt = NewAttempt();
        Assert.IsTrue(store.Save(attempt));
        var saved = store.Attempts().Single();
        Assert.AreEqual((attempt.Id, attempt.Title, attempt.Subject, attempt.StartedAt, attempt.Elapsed, false), (saved.Id, saved.Title, saved.Subject, saved.StartedAt, saved.Elapsed, saved.IsSubmitted));
        CollectionAssert.AreEquivalent(attempt.Responses.ToList(), saved.Responses.ToList());
        CollectionAssert.AreEqual(new[] { 2, 7 }, saved.Flagged.ToList());
        CollectionAssert.AreEqual(new[] { "u" }, saved.UnitIDs.ToList());
        Assert.IsNull(saved.Band);

        time.Advance(5);
        store.Save(attempt with { UpdatedAt = time.GetUtcNow(), SubmittedAt = time.GetUtcNow(), Correct = 40 });
        saved = store.Attempts().Single();
        Assert.AreEqual((time.GetUtcNow(), 40, 9.0), (saved.SubmittedAt, saved.Correct, saved.Band));
        Assert.IsNotNull(store.Attempt(attempt.Id));
        store.DeleteAttempt(attempt.Id);
        Assert.IsNull(store.Attempt(attempt.Id));
    }

    [TestMethod]
    public void OnlyAnUnsubmittedPracticeOfTheUnitIsContinued()
    {
        store.Save(NewAttempt(isMock: true));
        store.Save(NewAttempt("other"));
        store.Save(NewAttempt() with { SubmittedAt = time.GetUtcNow() });
        store.Save(NewAttempt() with { UnitIDs = ["u", "v"] });
        Assert.IsNull(store.UnfinishedPractice("u"));
        var first = NewAttempt();
        store.Save(first);
        time.Advance(1);
        var second = NewAttempt();
        store.Save(second);
        Assert.AreEqual(second.Id, store.UnfinishedPractice("u")?.Id);
    }

    [TestMethod]
    public void OnlyASubmittedPracticeOfTheUnitIsReviewed()
    {
        var submitted = time.GetUtcNow();
        store.Save(NewAttempt(isMock: true) with { SubmittedAt = submitted });
        store.Save(NewAttempt("other") with { SubmittedAt = submitted });
        store.Save(NewAttempt() with { UnitIDs = ["u", "v"], SubmittedAt = submitted });
        store.Save(NewAttempt());
        Assert.IsNull(store.SubmittedPractice("u"));
        var second = NewAttempt() with { SubmittedAt = submitted.AddMinutes(1) };
        store.Save(NewAttempt() with { SubmittedAt = submitted });
        store.Save(second);
        store.Save(NewAttempt() with { SubmittedAt = submitted.AddSeconds(1) });
        Assert.AreEqual(second.Id, store.SubmittedPractice("u")?.Id);
    }

    [TestMethod]
    public void MistakesAreCountedAndMastered()
    {
        var unit = Make.Unit("u", Make.Group("g", Make.Completion, Make.Question(1, "tea"), Make.Question(2, "milk")));
        void Submit(string first, string second)
        {
            time.Advance(60);
            var attempt = NewAttempt() with { Responses = new Dictionary<int, string> { [1] = first, [2] = second }, SubmittedAt = time.GetUtcNow() };
            Assert.IsTrue(store.Submit(attempt, [unit], Grader.Grade(unit.Groups, attempt.Responses)));
        }

        Submit("tea", "water");
        var mistake = store.Mistakes().Single();
        Assert.AreEqual((2, 1, "water", false, time.GetUtcNow()), (mistake.Number, mistake.WrongCount, mistake.LastResponse, mistake.IsMastered, mistake.LastWrongAt));
        Assert.AreEqual(1, store.OpenMistakeCount());

        Submit("tea", "milk");
        Assert.IsTrue(store.Mistakes().Single().IsMastered);
        Assert.AreEqual(0, store.OpenMistakeCount());

        Submit("", "wine");
        Assert.AreEqual(2, store.OpenMistakeCount());
        mistake = store.Mistakes().Single(item => item.Number == 2);
        Assert.AreEqual((2, "wine", false), (mistake.WrongCount, mistake.LastResponse, mistake.IsMastered));

        store.SetMastered(mistake.Id, true);
        Assert.AreEqual(1, store.OpenMistakeCount());
        store.SetMastered(mistake.Id, false);
        Assert.AreEqual(2, store.OpenMistakeCount());
        Assert.AreEqual(3, store.Attempts().Count);
    }

    [TestMethod]
    public void HighlightsMergeOnlyWithinTheSameText()
    {
        var content = new TextContent("The road was built by the council.");
        store.Annotate("unit", "q1/prompt", new TextSpan(4, 8), content, null);
        store.Annotate("unit", "q2/prompt", new TextSpan(4, 8), content, null);
        var merged = store.Annotate("unit", "q1/prompt", new TextSpan(9, 9), content, null);
        Assert.AreEqual(2, store.Annotations("unit").Count);
        Assert.AreEqual("road was built", store.Annotations("unit").Single(annotation => annotation.Id == merged).Quote);
        // Next to each other, but without a common character.
        store.Annotate("unit", "q1/prompt", new TextSpan(18, 3), content, null);
        Assert.AreEqual(3, store.Annotations("unit").Count);
        Assert.IsEmpty(store.Annotations("other"));
    }

    [TestMethod]
    public void NotesReplaceHighlightsButNotOtherNotes()
    {
        var content = new TextContent("The road was built by the council.");
        store.Annotate("unit", "a", new TextSpan(0, 12), content, null);
        var first = store.Annotate("unit", "a", new TextSpan(4, 4), content, "one");
        var annotation = store.Annotations("unit").Single();
        Assert.AreEqual(("road", "one"), (annotation.Quote, annotation.Note));
        store.Annotate("unit", "a", new TextSpan(4, 14), content, "two");
        store.Annotate("unit", "a", new TextSpan(0, 34), content, null);
        Assert.AreEqual(3, store.Annotations("unit").Count);

        store.UpdateNote(first!.Value, "changed");
        Assert.AreEqual("changed", store.Annotations("unit")[0].Note);
        store.UpdateNote(first.Value, null);
        Assert.IsNull(store.Annotations("unit")[0].Note);
        store.DeleteAnnotation(first.Value);
        Assert.AreEqual(2, store.Annotations("unit").Count);
    }

    [TestMethod]
    public void DraftsAreSeparateFromMockExamsAndOldVersions()
    {
        Essay Essay(bool isMock = false, bool isSubmitted = false) => new()
        {
            PackID = store.PackID, UnitID = "w", Text = "One\ntwo", StartedAt = time.GetUtcNow(), UpdatedAt = time.GetUtcNow(), IsMock = isMock, SubmittedAt = isSubmitted ? time.GetUtcNow() : null,
        };
        store.Save([Essay(isMock: true), Essay(isSubmitted: true)]);
        Assert.IsNull(store.Draft("w"));
        var draft = Essay();
        store.Save([draft]);
        store.Save([draft with { Text = "Three", Elapsed = 5 }]);
        Assert.AreEqual((draft.Id, "Three", 5.0), (store.Draft("w")!.Id, store.Draft("w")!.Text, store.Draft("w")!.Elapsed));
        store.DeleteEssays([draft.Id]);
        Assert.IsNull(store.Draft("w"));
        Assert.AreEqual(2, store.Essays().Count);
    }

    [TestMethod]
    public void SpellingRemembersWhatIsNotMastered()
    {
        store.RecordSpelling("s", "France", false);
        store.RecordSpelling("s", "France", false);
        store.RecordSpelling("s", "tea", true);
        store.RecordSpelling("t", "milk", false);
        Assert.IsTrue(store.SpellingMistakes()["s"].SetEquals(["France"]));
        store.RecordSpelling("s", "France", true);
        CollectionAssert.AreEqual(new[] { "t" }, store.SpellingMistakes().Keys.ToList());
        CollectionAssert.Contains(store.Spelling().ToList(), new SpellingRecord("s", "France", 3, 2, true));
    }

    [TestMethod]
    public void PacksDoNotSeeEachOther()
    {
        var other = new RecordStore(database, "other", time);
        store.Save(NewAttempt());
        store.RecordSpelling("s", "France", false);
        store.Annotate("unit", "a", new TextSpan(0, 3), new TextContent("The road"), "note");
        Assert.IsEmpty(other.Attempts());
        Assert.IsEmpty(other.SpellingMistakes());
        Assert.IsEmpty(other.Annotations("unit"));
    }

    [TestMethod]
    public void ChangesAreReportedAfterTheyAreSaved()
    {
        var seen = new List<string>();
        store.Changed += kinds => seen.Add($"{kinds} {store.Attempts().Count}");
        store.Save(NewAttempt());
        store.RecordSpelling("s", "France", false);
        CollectionAssert.AreEqual(new[] { "Attempts 1", "Spelling 1" }, seen);
    }

    [TestMethod]
    public void FailedWritesAreReported()
    {
        using var directory = new TemporaryDirectory();
        using var records = new RecordDatabase(directory["Records.sqlite"]);
        var broken = new RecordStore(records, "pack", time);
        var errors = new List<string>();
        records.WriteFailed += errors.Add;
        broken.Changed += _ => Assert.Fail("nothing was saved");
        records.Execute("DROP TABLE attempts");
        Assert.IsFalse(broken.Save(NewAttempt()));
        Assert.HasCount(1, errors);
    }

    /// <summary>The question pack stays usable when a part of the file is damaged.</summary>
    [TestMethod]
    public void UnreadableRecordsAppearEmpty()
    {
        using var directory = new TemporaryDirectory();
        using (var records = new RecordDatabase(directory["Records.sqlite"]))
        {
            var store = new RecordStore(records, "pack", time);
            for (var count = 0; count < 500; count++) store.Save(NewAttempt());
        }
        using (var file = File.OpenWrite(directory["Records.sqlite"]))
        {
            // The first page has the structure. Everything else is overwritten.
            file.Position = 4096;
            file.Write(Enumerable.Repeat((byte)0xAB, (int)file.Length - 4096).ToArray());
        }
        using var damaged = new RecordDatabase(directory["Records.sqlite"]);
        var errors = new List<string>();
        damaged.ReadFailed += errors.Add;
        var reading = new RecordStore(damaged, "pack", time);
        Assert.IsEmpty(reading.Attempts());
        Assert.IsNull(reading.UnfinishedPractice("u"));
        Assert.AreEqual(0, reading.OpenMistakeCount());
        Assert.HasCount(1, errors, "once is enough");
    }

    /// <summary>The window stands still while it waits, so it must not wait long.</summary>
    [TestMethod]
    public void LockedFileIsReportedSoon()
    {
        using var directory = new TemporaryDirectory();
        using var records = new RecordDatabase(directory["Records.sqlite"]);
        using var other = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={directory["Records.sqlite"]};Pooling=False");
        other.Open();
        using var transaction = other.BeginTransaction();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Assert.IsFalse(new RecordStore(records, "pack", time).Save(NewAttempt()));
        Assert.IsLessThan(5, watch.Elapsed.TotalSeconds);
    }
}

[TestClass]
public class RecordDatabaseTests
{
    [TestMethod]
    public void RecordsSurviveARestart()
    {
        using var directory = new TemporaryDirectory();
        var file = Path.Combine(directory.Path, "new folder", "Records.sqlite");
        for (var count = 1; count <= 3; count++)
        {
            using var database = new RecordDatabase(file);
            var store = new RecordStore(database, "pack");
            store.RecordSpelling("s", "France", true);
            Assert.AreEqual(count, store.Spelling().Single().Attempts);
        }
        // Nothing keeps the file open, which would prevent an uninstaller from deleting it.
        File.Move(file, file + ".moved");
    }

    [TestMethod]
    public void FileOfANewerVersionIsLeftAlone()
    {
        using var directory = new TemporaryDirectory();
        using (var database = new RecordDatabase(directory["Records.sqlite"])) database.Execute("PRAGMA user_version = 99");
        var before = File.ReadAllBytes(directory["Records.sqlite"]);
        Assert.ThrowsExactly<InvalidOperationException>(() => new RecordDatabase(directory["Records.sqlite"]));
        CollectionAssert.AreEqual(before, File.ReadAllBytes(directory["Records.sqlite"]));
    }

    [TestMethod]
    public void DamagedFileIsLeftAlone()
    {
        using var directory = new TemporaryDirectory();
        var data = Sample.Media(1, 10_000);
        File.WriteAllBytes(directory["Records.sqlite"], data);
        Assert.Throws<System.Data.Common.DbException>(() => new RecordDatabase(directory["Records.sqlite"]));
        CollectionAssert.AreEqual(data, File.ReadAllBytes(directory["Records.sqlite"]));
    }
}
