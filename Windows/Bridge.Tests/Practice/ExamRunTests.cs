namespace IELTSExpert.Core.Tests;

[TestClass]
public class ExamRunTests
{
    [OneThreadTest]
    public async Task CallToTheSessionUpdatesTheRunOnce()
    {
        using var sample = await Sample.OpenAsync();
        using var run = await sample.Context.ExerciseAsync("sample-r1");
        run.Start();
        ChangeLog changes = new(run), session = new(run.Session);
        var before = run.Summary;

        run.Session.Respond(1, "TRUE");
        Assert.AreEqual(("Summary", "Responses AnsweredCount"), (changes.Take(), session.Take()));
        Assert.AreNotEqual(before, run.Summary);
        Assert.AreEqual(("TRUE", 1, 1), (run.Session.Response(1), run.Session.AnsweredCount, run.Session.Current));

        // The same again.
        run.Session.Respond(1, "TRUE");
        run.Session.Current = 1;
        Assert.AreEqual(("", ""), (changes.Take(), session.Take()));

        run.Session.Respond(1, "FALSE");
        Assert.AreEqual(("", "Responses"), (changes.Take(), session.Take()));
    }

    /// <summary>A view that hears about a change may change something itself, and every other view is told everything once.</summary>
    [OneThreadTest]
    public async Task ViewsMayCallTheLibraryWhileTheyHearAboutAChange()
    {
        using var sample = await Sample.OpenAsync();
        using var run = await sample.Context.ExerciseAsync("sample-r1");
        run.Session.PropertyChanged += (_, args) =>
        {
            Assert.AreEqual(run.Session.Responses.Count, run.Session.AnsweredCount, "never half of a change");
            if (args.PropertyName == nameof(ExamSession.Responses) && run.Session.AnsweredCount == 1) run.Session.Respond(2, "TRUE");
        };
        ChangeLog changes = new(run), session = new(run.Session);
        run.Session.Respond(1, "TRUE");
        Assert.AreEqual(2, run.Session.AnsweredCount);
        var names = session.Take().Split(' ');
        // The second answer changes the answers again, but the count was not reported before.
        Assert.AreSequenceEqual(["AnsweredCount", "Current", "Responses", "Responses"], names.Order());
        Assert.AreEqual("Summary Summary", changes.Take());
    }

    [OneThreadTest]
    public async Task TickUpdatesPlayerSessionAndRun()
    {
        using var sample = await Sample.OpenAsync();
        using var run = await sample.Context.ExerciseAsync("sample-l1");
        var audio = run.Audio!;
        Assert.IsTrue(run.IsWaiting(ExamAppearance.Computer) && run.ControllableAudio(ExamAppearance.Computer) is null);
        ChangeLog changes = new(run), player = new(audio), session = new(run.Session);
        run.Play();
        Assert.AreSame(audio, run.ControllableAudio(ExamAppearance.Computer));
        Assert.AreEqual(("HasStarted", "IsPlaying"), (changes.Take(), player.Take()));

        // The clock of the library is the one of the computer.
        await Task.Delay(20);
        sample.Time.Advance(2.5);
        Assert.AreEqual((2.5, 1), (Math.Round(audio.CurrentTime, 2), run.CurrentSentence));
        Assert.IsGreaterThan(0.01, run.Session.Elapsed);
        Assert.AreSequenceEqual(["CurrentSentence", "CurrentSentence"], changes.Take().Split(' '));
        Assert.AreSequenceEqual(["CurrentTime"], player.Take().Split(' ').Distinct());
        Assert.AreSequenceEqual(["Elapsed"], session.Take().Split(' ').Distinct());

        audio.Pause();
        sample.Time.Advance(5);
        Assert.AreEqual((false, 2.5), (audio.IsPlaying, Math.Round(audio.CurrentTime, 2)));
        Assert.AreEqual("IsPlaying", player.Take());
    }

    [OneThreadTest]
    public async Task PlayerFollowsTheOutput()
    {
        using var sample = await Sample.OpenAsync();
        using var run = await sample.Context.ExerciseAsync("sample-l1");
        var audio = run.Audio!;
        audio.Rate = 1.5;
        run.Play();
        audio.Seek(audio.Duration - 3);
        sample.Time.Advance(1);
        Assert.AreEqual(audio.Duration - 1.5, audio.CurrentTime, 0.02);
        sample.Time.Advance(2);
        // The report of the output comes after what the thread is doing now.
        await Task.Yield();
        Assert.IsFalse(audio.IsPlaying);

        audio.Seek(1);
        audio.Play();
        var changes = new ChangeLog(audio);
        await Task.Run(() => sample.Outputs[^1].Fail("no device"));
        await Task.Yield();
        Assert.Contains("no device", audio.Error ?? "");
        Assert.AreSequenceEqual(["Error", "IsPlaying"], changes.Take().Split(' ').Order());
        audio.Play();
        Assert.AreEqual((true, null), (audio.IsPlaying, audio.Error));
    }

    [OneThreadTest]
    public async Task MissingOutputIsExplained()
    {
        using var sample = await Sample.OpenAsync();
        sample.AudioDefect = "no media player";
        var error = await Assert.ThrowsExactlyAsync<PackException.Audio>(() => sample.Context.ExerciseAsync("sample-l1"));
        Assert.Contains("no media player", error.Message);
    }

    [OneThreadTest]
    public async Task SubmittedExerciseIsOpenedAsReview()
    {
        using var sample = await Sample.OpenAsync();
        List<RecordKinds> kinds = [];
        sample.Store.Changed += kinds.Add;
        using (var run = await sample.Context.ExerciseAsync("sample-l1"))
        {
            run.Start();
            foreach (var (number, answer) in new[] { (1, "friday"), (2, "coat") }) run.Session.Type(answer, number, hasCursor: true);
            // Every answer is saved.
            Assert.AreSequenceEqual([RecordKinds.Attempts, RecordKinds.Attempts], kinds);
            kinds.Clear();
            ChangeLog session = new(run.Session), changes = new(run);
            run.Submit();
            Assert.AreEqual((2, 3), (run.Session.Grade?.Correct(), run.Session.Grade?.Total()));
            Assert.IsTrue(run.Session.IsReview && run.IsSaved);
            Assert.AreEqual(OptionMark.Correct, run.Session.Mark("B", run.Session.Question(3)!));
            var reported = session.Take().Split(' ');
            Assert.HasCount(reported.Length, reported.Distinct());
            Assert.Contains("Grade", reported);
            Assert.Contains("IsReview", reported);
            Assert.Contains("Summary", changes.Take());
            Assert.AreEqual(RecordKinds.Attempts | RecordKinds.Mistakes, kinds.Single());
        }
        Assert.AreEqual(1, sample.Store.OpenMistakeCount());

        using var review = await sample.Context.ExerciseAsync("sample-l1");
        Assert.AreEqual((true, "friday", 2), (review.Session.IsReview, review.Session.Response(1), review.Session.Grade?.Correct()));
        review.Locate(review.Session.Question(2)!);
        Assert.AreEqual((3, 3), (review.Session.Evidence?.First, review.Session.Evidence?.Last));
        Assert.AreEqual((true, 3), (review.Audio!.IsPlaying, review.CurrentSentence));
        review.Play(review.Transcripts["sample-l1"].Sentences.First());
        Assert.AreEqual(0, review.CurrentSentence);

        using var again = await sample.Context.PracticeAsync("sample-l1");
        Assert.IsFalse(again.Session.IsReview);
        using var mistake = await sample.Context.MistakeAsync("sample-l1", 3, "A");
        Assert.AreEqual((true, "A", false), (mistake.Session.IsReview, mistake.Session.Response(3), mistake.ShowsScore));
    }

    /// <summary>The questions follow the recording, which goes on by itself and can't be controlled.</summary>
    [OneThreadTest]
    public async Task MockExamFollowsItsRecording()
    {
        using var sample = await Sample.OpenAsync();
        using (var run = await sample.Context.MockAsync(Subject.Listening, ["sample-l1", "sample-l2", "sample-l3", "sample-l4"]))
        {
            run.Start();
            var audio = run.Audio!;
            Assert.AreEqual((true, true, null, null), (run.IsLiveMock, run.IsListening, audio.CurrentUnit, run.ControllableAudio(ExamAppearance.Native)));
            await PlayTrackAsync(audio);
            Assert.AreEqual((0, 0), (audio.CurrentUnit, run.Session.UnitIndex));
            ChangeLog player = new(audio), session = new(run.Session);
            await PlayTrackAsync(audio);
            Assert.AreEqual((2, 1, 1, true), (audio.TrackIndex, audio.CurrentUnit, run.Session.UnitIndex, audio.IsPlaying));
            Assert.Contains("UnitIndex", session.Take().Split(' '));
            var names = player.Take().Split(' ');
            Assert.AreEqual((1, 1), (names.Count(name => name == "TrackIndex"), names.Count(name => name == "CurrentUnit")));
            sample.Time.Advance(1);
        }
        var attempt = sample.Store.Attempts().Single();
        Assert.IsTrue(attempt.IsMock && !attempt.IsSubmitted());
        Assert.Contains("media/sample/outro.wav", sample.Context.Paths(new Activity.Resume(attempt.Id))!);
        using var again = await sample.Context.ResumeAsync(attempt.Id);
        Assert.IsFalse(again.HasStarted);
        again.Start();
        Assert.IsTrue(again.IsListening);
        again.Discard();
        Assert.IsNull(sample.Context.Paths(new Activity.Resume(attempt.Id)));

        async Task PlayTrackAsync(AudioPlayer audio)
        {
            sample.Time.Advance(audio.Duration - audio.CurrentTime + 0.05);
            await Task.Yield();
        }
    }

    [OneThreadTest]
    public async Task LayoutAndOptionsComeFromTheLibrary()
    {
        using var sample = await Sample.OpenAsync();
        using var run = await sample.Context.MockAsync(Subject.Reading, ["sample-r1", "sample-r2", "sample-r3"]);
        var session = run.Session;
        Assert.AreEqual((3, 13, true), (session.Units.Count, session.Numbers.Count, session.IsMock));
        Assert.HasCount(4, session.HeadingGaps(1));
        run.Start();
        session.ShowUnit(1);
        var headings = session.Unit.Groups[0];
        Assert.IsTrue(session.IsInPassage(headings));
        Assert.AreEqual(("A  first", "first", "A"), (new Option("A", "first").FullTitle(), new Option("A", "first").ExamTitle(showsLetter: false), new Option("A", "A").FullTitle()));
        session.TapOption("ii", headings);
        Assert.AreEqual((true, "ii"), (session.IsPicked("ii", headings), session.Picked?.Label));
        session.TapGap(14);
        Assert.AreEqual(("ii", null, 1), (session.Response(14), session.Picked, session.AnsweredCountIn(1)));
        var payload = new OptionPayload(headings.Id, "ii", 14);
        Assert.IsTrue(session.CanPlace(payload, 15) && session.Place(payload, 15));
        Assert.AreEqual(("", "ii"), (session.Response(14), session.Response(15)));
        Assert.IsFalse(session.Place(payload with { GroupId = "other" }, 14));

        session.GoTo(29);
        Assert.AreEqual((2, 29), (session.UnitIndex, session.FocusRequest.Number));
        var choice = session.Unit.Groups[1];
        session.Toggle("C", choice);
        session.Toggle("A", choice);
        Assert.AreSequenceEqual(["A", "C"], session.ChosenLabels(choice));
        Assert.AreEqual((false, 29), (session.CanToggle("B", choice), session.PlaceOf(30)));
        Assert.IsTrue(session.Markers(2)[^1] is { } marker && session.IsAnswered(marker));
        Assert.IsFalse(session.CanStep(1));
        session.ToggleFlag(29);
        Assert.AreSequenceEqual([29], session.Flagged);
    }

    [OneThreadTest]
    public async Task HalfAnEmojiStaysInItsField()
    {
        using var sample = await Sample.OpenAsync();
        using var run = await sample.Context.ExerciseAsync("sample-l1");
        // An input method hands over an emoji in two steps.
        run.Session.Type("a\ud83d", 1, hasCursor: true);
        Assert.AreEqual("a\ud83d", run.Session.Response(1));
        run.Session.Type("a\ud83d\udc1d", 1, hasCursor: true);
        Assert.AreEqual(("a🐝", "a🐝"), (run.Session.Response(1), run.Session.Responses[1]));
        // Nothing else follows after the first half.
        run.Session.Type("b\ud83d", 1, hasCursor: true);
        run.Session.Respond(1, "c");
        Assert.AreEqual("c", run.Session.Response(1));
        run.Session.Type("Friday \ud83d", 1, hasCursor: true);
        run.Submit();
        Assert.AreEqual((0, 3), (run.Session.Grade?.Correct(), sample.Store.Mistakes().Count));

        // The notes work with offsets of the text, so a selection may end in an emoji.
        var text = TextContent.From("A 🐝 bee");
        Assert.AreEqual(3, text.Text.IndexOf('\udc1d', StringComparison.Ordinal));
        var id = sample.Store.Annotate("sample-r1", "passage", new TextSpan(0, 3), text, note: "x\ud83d");
        Assert.IsNotNull(id);
        Assert.AreEqual(new TextSpan(0, 3), sample.Store.Annotations("sample-r1").Single().Range);
    }

    [OneThreadTest]
    public async Task FailedSaveIsReportedAndRepeated()
    {
        using var sample = await Sample.OpenAsync();
        using var run = await sample.Context.ExerciseAsync("sample-r1");
        run.Start();
        run.Session.Respond(1, "FALSE");
        sample.BlockWrites();
        run.Submit();
        Assert.IsFalse(run.IsSaved);
        Assert.HasCount(1, sample.Failures);
        Assert.Contains("full", sample.Failures[0]);
        sample.AllowWrites();
        var changes = new ChangeLog(run);
        // It isn't tried again with every tick.
        for (var attempt = 0; attempt < 200 && !run.IsSaved; attempt++)
        {
            await Task.Delay(100);
            sample.Time.Advance(1);
        }
        Assert.AreEqual("IsSaved", changes.Take());
        Assert.HasCount(1, sample.Store.Attempts());
    }

    [OneThreadTest]
    public async Task OtherThreadsAreRejected()
    {
        using var sample = await Sample.OpenAsync();
        using var run = await sample.Context.ExerciseAsync("sample-r1");
        var thread = Environment.CurrentManagedThreadId;
        run.Session.PropertyChanged += (_, _) => Assert.AreEqual(thread, Environment.CurrentManagedThreadId);
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => Task.Run(() => run.Session.Respond(1, "TRUE")));
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => Task.Run(() => sample.Store.Attempts()));
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => Task.Run(run.Dispose));
        Assert.AreEqual(0, run.Session.AnsweredCount);
        run.Session.Respond(1, "TRUE");
        Assert.AreEqual(1, run.Session.AnsweredCount);
        // Nor did the clock stop.
        run.Start();
        await Task.Delay(20);
        sample.Time.Advance(1);
        Assert.IsGreaterThan(0.01, run.Session.Elapsed);
    }

    [OneThreadTest]
    public async Task ClosingFreesEverythingAndLaterCallsDoNothing()
    {
        using var sample = await Sample.OpenAsync();
        var content = sample.Context.Content;
        var run = await sample.Context.ExerciseAsync("sample-l1");
        run.Play();
        run.Session.Type("Friday", 1, hasCursor: true);
        var other = sample.Directory["other.ieltspack"];
        File.Copy(Sample.File, other);
        Assert.IsNull(await sample.Library.OpenCustomPackAsync(other));
        // The exercise keeps the old pack open.
        Assert.AreEqual("sample-r1", (await content.Exam("sample-r1")).Id);

        ChangeLog changes = new(run), session = new(run.Session), player = new(run.Audio!);
        run.Dispose();
        run.Dispose();
        await Assert.ThrowsAsync<PackException.Cancelled>(() => content.Exam("sample-r1"));
        await Assert.ThrowsAsync<OperationCanceledException>(() => content.DataAsync("media/sample/map.png"));
        // On Windows this would fail for a file that is still open.
        File.Delete(sample.Directory["pack.ieltspack"]);
        Assert.IsFalse(sample.Outputs[^1].IsPlaying);

        run.Session.Type("Monday", 1, hasCursor: true);
        run.Audio!.Play();
        run.Submit();
        sample.Time.Advance(20);
        Assert.AreEqual(("", "", ""), (changes.Take(), session.Take(), player.Take()));
        Assert.AreEqual(("Friday", null), (run.Session.Response(1), run.ControllableAudio(ExamAppearance.Native)));
        // What was typed is in the records.
        Assert.AreEqual("Friday", sample.Store.Attempts().Single().Responses[1]);
    }

    [OneThreadTest]
    public async Task OpeningCanBeStopped()
    {
        using var sample = await Sample.OpenAsync();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => sample.Context.ExerciseAsync("sample-l1", cancellation.Token));
        using var late = new CancellationTokenSource();
        using var gate = new ManualResetEventSlim();
        sample.CreatingOutput = gate.Wait;
        var opening = sample.Context.ExerciseAsync("sample-l1", late.Token);
        Assert.IsFalse(opening.IsCompleted);
        gate.Set();
        // It is open by now, but this thread was too busy to hear about it.
        Thread.Sleep(200);
        await late.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => opening);
        await Assert.ThrowsAsync<PackException.EntryNotFound>(() => sample.Context.ExerciseAsync("missing"));
        var content = sample.Context.Content;
        sample.Library.Dispose();
        await Assert.ThrowsAsync<PackException.Cancelled>(() => content.Exam("sample-r1"));
    }
}
