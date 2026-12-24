namespace IELTSExpert.Core.Tests;

[TestClass]
public class OtherRunTests
{
    [OneThreadTest]
    public async Task NotesAreListedWrittenAndDeleted()
    {
        using var sample = await Sample.OpenAsync();
        using var run = await sample.Context.ExerciseAsync("sample-r1");
        var notes = run.Notes;
        var changes = new ChangeLog(notes);
        var text = TextContent.From("Bees live on roofs.");
        var id = sample.Store.Annotate("sample-r1", "passage", new TextSpan(0, 4), text, note: "")!.Value;
        notes.Open(id);
        Assert.AreSequenceEqual(["IsPresented", "Items", "Requested"], changes.Take().Split(' ').Order());
        Assert.AreEqual((true, id, id), (notes.IsPresented, notes.Requested, notes.Items.Single().Annotation.Id));
        notes.Focused();
        Assert.AreEqual(("Requested", null), (changes.Take(), notes.Requested));

        notes.Write(id, "a\ud83d");
        Assert.AreEqual(("Items", "a\ud83d"), (changes.Take(), notes.Text(notes.Items.Single())));
        notes.Write(id, "a🐝");
        Assert.AreEqual(("a🐝", "a🐝"), (notes.Text(notes.Items.Single()), notes.Items.Single().Annotation.Note));
        notes.Write(id, "");
        Assert.AreEqual("", notes.Text(notes.Items.Single()));
        changes.Take();
        notes.Delete(id);
        Assert.AreSequenceEqual(["IsPresented", "Items"], changes.Take().Split(' ').Order(), "the last note closes the panel");
        Assert.IsEmpty(sample.Store.Annotations("sample-r1"));
        notes.IsPresented = true;
        Assert.AreEqual("IsPresented", changes.Take());
    }

    [OneThreadTest]
    public async Task DictationPlaysOneSentence()
    {
        using var sample = await Sample.OpenAsync();
        var run = await sample.Context.IntensiveAsync("sample-l1");
        ChangeLog changes = new(run), player = new(run.Audio);
        run.IsDictating = true;
        Assert.AreEqual("IsDictating", changes.Take());
        var sentence = run.Sentences[1];
        run.Play(sentence);
        Assert.AreEqual((1, sentence), (run.Current, run.CurrentSentence));
        Assert.IsTrue(run.Audio.IsPlaying);
        sample.Time.Advance(3);
        Assert.IsFalse(run.Audio.IsPlaying, "the sentence is over");
        Assert.IsLessThan(4.2, run.Audio.CurrentTime);
        changes.Take();

        run.Type("I would like \ud83d", sentence);
        Assert.AreEqual(("", "I would like \ud83d"), (changes.Take(), run.Input(sentence)));
        run.Type("I would like to cook", sentence);
        run.Check(sentence);
        Assert.AreEqual(("Results", true), (changes.Take(), run.Results[1].Length > 5));
        run.Check(sentence);
        Assert.AreEqual("", changes.Take());
        run.Retry(sentence);
        Assert.AreEqual(("Results", 0), (changes.Take(), run.Results.Count));

        run.Move(1);
        Assert.AreEqual(2, run.Current);
        run.IsDictating = false;
        run.IsLooping = true;
        run.Play(run.Sentences[2], run.Sentences[2].Words[3].Start);
        sample.Time.Advance(2.5);
        Assert.IsTrue(run is { Current: 2, Audio.IsPlaying: true }, "it repeats the sentence");
        run.Dispose();
        run.Toggle();
        Assert.IsFalse(sample.Outputs[^1].IsPlaying);
    }

    [OneThreadTest]
    public async Task SpellingGoesOnFromWordToWord()
    {
        using var sample = await Sample.OpenAsync();
        List<RecordKinds> kinds = [];
        sample.Store.Changed += kinds.Add;
        using (var run = await sample.Context.SpellingAsync("sample-s1"))
        {
            Assert.AreEqual((3, "sample-s1-1"), (run.AudioPaths.Count, run.Drill.Current?.Id));
            var changes = new ChangeLog(run);
            await run.PlayAsync(run.AudioPaths[0]);
            Assert.IsTrue(sample.Outputs[^1].IsPlaying);
            run.Stop();
            Assert.AreEqual((false, ""), (sample.Outputs[^1].IsPlaying, changes.Take()));

            run.Input = "\ud83d";
            Assert.AreEqual(("Input", "\ud83d"), (changes.Take(), run.Input));
            run.Input = "cellar";
            Assert.AreEqual("Input", changes.Take());
            run.Confirm();
            Assert.AreEqual("Drill", changes.Take());
            run.Confirm();
            Assert.AreSequenceEqual(["Drill", "Input"], changes.Take().Split(' ').Order());
            Assert.AreEqual(("", "sample-s1-2", 1), (run.Input, run.Drill.Current?.Id, run.Drill.FinishedCount));
            run.Reveal();
            Assert.IsTrue(kinds.All(kind => kind == RecordKinds.Spelling) && kinds.Count == 2);

            sample.AudioDefect = "no media player";
            await run.PlayAsync(run.AudioPaths[1]);
            Assert.Contains("no media player", run.AudioError ?? "");
        }
        using var mistakes = await sample.Context.SpellingMistakesAsync();
        Assert.AreEqual((1, "sample-s1-2"), (mistakes.Drill.Total, mistakes.Drill.Current?.Id));
    }

    [OneThreadTest]
    public async Task EssaysAreSavedAndKeptAsVersions()
    {
        using var sample = await Sample.OpenAsync();
        using (var run = await sample.Context.WritingAsync(["sample-w1", "sample-w2"], isMock: true))
        {
            Assert.AreEqual((2, true, "sample-w1", 3600.0), (run.Tasks.Count, run.IsMock, run.Task.Id, run.Limit));
            ChangeLog changes = new(run);
            run.Index = 1;
            Assert.AreEqual(("Index", "sample-w2"), (changes.Take(), run.Task.Id));
            run.Write("Museums are free", 1);
            Assert.AreSequenceEqual(["CanSubmit", "Progress", "Texts", "WordCounts"], changes.Take().Split(' ').Order());
            Assert.AreEqual((3, "Museums are free"), (run.WordCounts[1], run.Texts[1]));
            run.Write("Museums are free", 1);
            Assert.AreEqual("", changes.Take());
            run.Write("Museums \ud83d", 1);
            Assert.AreEqual("Museums \ud83d", run.Texts[1]);
            run.Write("Museums 🐝", 1);
            await Task.Delay(20);
            changes.Take();
            sample.Time.Advance(1);
            Assert.AreEqual("Elapsed Remaining", changes.Take());
            run.Submit();
            Assert.IsTrue(run is { IsSubmitted: true, IsSaved: true });
        }
        Assert.AreEqual("Museums 🐝", sample.Store.Essays().Single(essay => essay.UnitId == "sample-w2").Text);

        using (var draft = await sample.Context.WritingAsync(["sample-w2"], isMock: false))
        {
            Assert.IsFalse(draft.IsSubmitted);
            draft.Write("Another text", 0);
        }
        using var restored = await sample.Context.WritingAsync(["sample-w2"], isMock: false);
        Assert.AreEqual("Another text", restored.Texts[0]);
        restored.Submit();
        restored.StartNewDraft(keepsText: true);
        Assert.AreEqual((false, "Another text"), (restored.IsSubmitted, restored.Texts[0]));
        restored.Discard();
    }

    [OneThreadTest]
    public async Task RecallAndMediaCanBeRead()
    {
        using var sample = await Sample.OpenAsync();
        Assert.HasCount(2, (await sample.Context.RecallAsync("sample-m1")).Sections[0].Entries);
        string?[] images = [.. (await sample.Context.Content.Exam("sample-l2")).Groups.Select(group => group.Image)];
        Assert.AreSequenceEqual(["media/sample/map.png"], images.OfType<string>());
        Assert.AreSequenceEqual("PNG"u8.ToArray(), (await sample.Context.Content.DataAsync("media/sample/map.png"))[1..4]);
        await Assert.ThrowsAsync<PackException.EntryNotFound>(() => sample.Context.Content.DataAsync("media/missing.png"));
        Assert.HasCount(1, sample.Context.PaperChoices(Subject.Reading, 1));
        Assert.AreSequenceEqual(["sample-r1", "sample-r2", "sample-r3"], sample.Context.DrawPaper(Subject.Reading)!);
    }
}
