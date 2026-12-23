using IELTSExpert.Core.Format;
using IELTSExpert.Core.Localization;
using IELTSExpert.Core.Model;
using IELTSExpert.Core.Practice;
using IELTSExpert.Core.Settings;
using IELTSExpert.Core.Text;

namespace IELTSExpert.Core.Tests.Practice;

[TestClass]
public class ExamRunTests
{
    [TestMethod]
    public async Task PracticeWithoutAnswersLeavesNoRecord()
    {
        using var fixture = await PracticeFixture.CreateAsync();
        using (var run = await ExamRun.PracticeAsync("r1", fixture.Context))
        {
            run.Start();
            fixture.Time.Advance(30);
            run.Session.GoTo(2);
        }
        Assert.IsEmpty(fixture.Store.Attempts());
    }

    [TestMethod]
    public async Task EveryAnswerIsSavedAtOnceAndContinued()
    {
        using var fixture = await PracticeFixture.CreateAsync();
        var run = await ExamRun.PracticeAsync("r1", fixture.Context);
        run.Start();
        fixture.Time.Advance(7);
        run.Session.Respond(1, "tea");
        // Even if the app crashed now, the answer is there.
        var saved = fixture.Store.UnfinishedPractice("r1")!;
        Assert.AreEqual(("tea", 7.0, 2), (saved.Responses[1], saved.Elapsed, saved.Total));
        run.Session.ToggleFlag(2);
        Assert.AreEqual(2, fixture.Store.UnfinishedPractice("r1")!.Flagged.Single());
        fixture.Time.Advance(12);
        Assert.AreEqual(17, fixture.Store.UnfinishedPractice("r1")!.Elapsed, "the time is saved every ten seconds");
        run.Dispose();
        Assert.AreEqual(19, fixture.Store.UnfinishedPractice("r1")!.Elapsed);

        using var continued = await ExamRun.PracticeAsync("r1", fixture.Context);
        Assert.AreEqual(("tea", 19.0), (continued.Session.Response(1), continued.Session.Elapsed));
        continued.Session.Respond(1, null);
        continued.Session.ToggleFlag(2);
        Assert.IsEmpty(fixture.Store.UnfinishedPractice("r1")!.Responses, "clearing the last answer is saved too");
        Assert.HasCount(1, fixture.Store.Attempts());
    }

    [TestMethod]
    public async Task SubmittedExerciseOpensAsReviewUntilItIsRetaken()
    {
        using var fixture = await PracticeFixture.CreateAsync();
        async Task Submit(string answer)
        {
            using var run = await ExamRun.PracticeAsync("r1", fixture.Context);
            run.Start();
            fixture.Time.Advance(5);
            run.Session.Respond(1, answer);
            run.Submit();
        }
        // Without a submitted attempt, the exercise starts.
        using (var first = await ExamRun.ExerciseAsync("r1", fixture.Context)) Assert.IsFalse(first.Session.IsReview);
        await Submit("tea");
        await Submit("milk");
        using (var review = await ExamRun.ExerciseAsync("r1", fixture.Context))
        {
            Assert.IsTrue(review.Session.IsReview);
            Assert.IsTrue(review.CanRetake);
            Assert.AreEqual("milk", review.Session.Response(1), "the last attempt counts");
        }
        Assert.HasCount(2, fixture.Store.Attempts());

        // Retaking starts again. Without an answer it leaves nothing, so the review comes back.
        using (var retake = await ExamRun.PracticeAsync("r1", fixture.Context)) Assert.AreEqual((false, ""), (retake.Session.IsReview, retake.Session.Response(1) ?? ""));
        using (var review = await ExamRun.ExerciseAsync("r1", fixture.Context)) Assert.IsTrue(review.Session.IsReview);
        // Nor does one whose only answer and flag were removed again.
        using (var retake = await ExamRun.PracticeAsync("r1", fixture.Context))
        {
            retake.Session.Respond(1, "w");
            retake.Session.Respond(1, null);
            retake.Session.ToggleFlag(1);
            Assert.HasCount(3, fixture.Store.Attempts());
            retake.Session.ToggleFlag(1);
        }
        using (var review = await ExamRun.ExerciseAsync("r1", fixture.Context)) Assert.IsTrue(review.Session.IsReview);
        Assert.HasCount(2, fixture.Store.Attempts());

        // A retake with an answer is continued.
        using (var retake = await ExamRun.PracticeAsync("r1", fixture.Context)) retake.Session.Respond(1, "wine");
        using var continued = await ExamRun.ExerciseAsync("r1", fixture.Context);
        Assert.AreEqual((false, "wine"), (continued.Session.IsReview, continued.Session.Response(1)));
    }

    [TestMethod]
    public async Task TimeAsleepDoesNotCount()
    {
        using var fixture = await PracticeFixture.CreateAsync();
        using var run = await ExamRun.PracticeAsync("r1", fixture.Context);
        run.Start();
        fixture.Time.Advance(3);
        fixture.Time.Jump(3600);
        Assert.AreEqual(8, run.Session.Elapsed);
    }

    [TestMethod]
    public async Task SubmittingSavesScoreAndMistakes()
    {
        using var fixture = await PracticeFixture.CreateAsync();
        using var run = await ExamRun.PracticeAsync("r1", fixture.Context);
        run.Start();
        run.Session.Respond(1, "tea");
        run.Session.Respond(2, "wine");
        var wasSaved = false;
        run.Session.PropertyChanged += (_, args) => wasSaved |= args.PropertyName == nameof(ExamSession.Grade) && fixture.Store.Attempts().Single().IsSubmitted;
        run.Submit();
        Assert.IsTrue(wasSaved, "the review reads the record");
        Assert.IsTrue(run.ShowsScore);
        fixture.Time.Advance(100);
        var attempt = fixture.Store.Attempts().Single();
        Assert.AreEqual((1, 2, true), (attempt.Correct, attempt.Total, attempt.IsSubmitted));
        Assert.AreEqual(2, fixture.Store.Mistakes().Single().Number);

        using var review = await ExamRun.ResumeAsync(attempt, fixture.Context);
        Assert.IsTrue(review.Session.IsReview && review.ShowsScore);
        Assert.AreEqual(1, review.Session.Grade!.Correct);
        using var next = await ExamRun.PracticeAsync("r1", fixture.Context);
        Assert.IsEmpty(next.Session.Responses, "a submitted attempt isn't continued");
    }

    [TestMethod]
    public async Task DiscardingRemovesTheRecordForGood()
    {
        using var fixture = await PracticeFixture.CreateAsync();
        var run = await ExamRun.PracticeAsync("r1", fixture.Context);
        run.Start();
        run.Session.Respond(1, "tea");
        run.Discard();
        run.Dispose();
        fixture.Time.Advance(60);
        Assert.IsEmpty(fixture.Store.Attempts());
    }

    [TestMethod]
    public async Task MistakeOpensAsReviewWithoutRecord()
    {
        using var fixture = await PracticeFixture.CreateAsync();
        using var run = await ExamRun.MistakeAsync("r2", 4, "city", fixture.Context);
        Assert.IsTrue(run.Session.IsReview && !run.ShowsScore);
        Assert.AreEqual((4, "city"), (run.Session.Current, run.Session.Response(4)));
        run.Start();
        run.Save(isForced: true);
        Assert.IsEmpty(fixture.Store.Attempts());
    }

    [TestMethod]
    public async Task ComputerStyleWaitsForPlay()
    {
        using var fixture = await PracticeFixture.CreateAsync();
        using var run = await ExamRun.PracticeAsync("l1", fixture.Context);
        Assert.IsTrue(run.IsWaiting(ExamAppearance.Computer));
        Assert.IsFalse(run.IsWaiting(ExamAppearance.Native));
        fixture.Time.Advance(10);
        Assert.AreEqual(0, run.Session.Elapsed);
        run.Play();
        Assert.IsFalse(run.IsWaiting(ExamAppearance.Computer));
        fixture.Time.Advance(2);
        Assert.IsTrue(run.Audio!.IsPlaying);
        Assert.AreEqual(2, run.Session.Elapsed);
        using var reading = await ExamRun.PracticeAsync("r1", fixture.Context);
        Assert.IsFalse(reading.IsWaiting(ExamAppearance.Computer));
    }

    [TestMethod]
    public async Task ListeningMockExamFollowsItsRecording()
    {
        using var fixture = await PracticeFixture.CreateAsync();
        using var run = await ExamRun.MockAsync(Subject.Listening, ["l1", "l2"], fixture.Context);
        Assert.AreEqual(4 + 10 + 20 + 6 + 120, run.Session.TimeLimit);
        run.Start();
        Assert.HasCount(1, fixture.Store.Attempts(), "a mock exam is saved from the start");
        run.Session.ShowUnit(1);
        fixture.Time.Advance(4.5);
        Assert.AreEqual(0, run.Session.UnitIndex, "the questions follow the recording");
        fixture.Time.Advance(10);
        Assert.AreEqual((1, 3), (run.Session.UnitIndex, run.Session.Current));
        run.Session.Respond(3, "road");
        // During the time to check the answers, every part can be opened.
        fixture.Time.Advance(30);
        Assert.IsFalse(run.Audio!.IsPlaying);
        run.Session.ShowUnit(0);
        Assert.AreEqual(0, run.Session.UnitIndex);
        fixture.Time.Advance(120);
        Assert.IsTrue(run.Session.IsReview, "time is up");
        var attempt = fixture.Store.Attempts().Single();
        Assert.AreEqual((1, 4, true, true), (attempt.Correct, attempt.Total, attempt.IsMock, attempt.IsSubmitted));
        // Reviewing plays one part at a time.
        Assert.AreEqual(0, run.Audio.CurrentUnit);
        run.Session.ShowUnit(1);
        Assert.AreEqual(1, run.Audio.CurrentUnit);
    }

    [TestMethod]
    public async Task MockExamContinuesAfterASoundError()
    {
        using var fixture = await PracticeFixture.CreateAsync();
        using var run = await ExamRun.MockAsync(Subject.Listening, ["l1", "l2"], fixture.Context);
        run.Play();
        fixture.Time.Advance(10);
        fixture.Outputs[1].Defect = "no device";
        fixture.Outputs[1].Fail("no device");
        Assert.IsTrue(run.IsWaiting(ExamAppearance.Computer), "the notice with Play appears again");
        fixture.Time.Advance(300);
        Assert.AreEqual(10, run.Session.Elapsed, "without sound no time passes");

        run.Play();
        fixture.Time.Advance(3);
        Assert.AreEqual((false, 10.0, "no device"), (run.HasStarted, run.Session.Elapsed, run.Audio!.Error));
        fixture.Outputs[1].Defect = null;
        run.Play();
        Assert.AreEqual((1, 6.0, true), (run.Audio.TrackIndex, run.Audio.CurrentTime, run.Audio.IsPlaying));
        // 30 seconds of the recording are left, and then the full time to check the answers.
        fixture.Time.Advance(30 + 119);
        Assert.IsFalse(run.Session.IsReview);
        fixture.Time.Advance(1);
        Assert.IsTrue(run.Session.IsReview);
    }

    [TestMethod]
    public async Task MissingSoundDeviceIsNoticedBeforeAMockExamStarts()
    {
        using var fixture = await PracticeFixture.CreateAsync();
        using var run = await ExamRun.MockAsync(Subject.Listening, ["l1", "l2"], fixture.Context);
        foreach (var output in fixture.Outputs) output.Defect = "no device";
        foreach (var output in fixture.Outputs) output.Fail("no device");
        run.Start();
        fixture.Time.Advance(60);
        Assert.AreEqual((false, false, 0.0), (run.HasStarted, run.IsListening, run.Session.Elapsed));
    }

    [TestMethod]
    public async Task SubmissionIsSavedOnceThereIsRoom()
    {
        using var fixture = await PracticeFixture.CreateAsync();
        var run = await ExamRun.PracticeAsync("r1", fixture.Context);
        run.Start();
        run.Session.Respond(1, "tea");
        fixture.BlockWrites();
        run.Submit();
        Assert.IsTrue(run.ShowsScore);
        fixture.Time.Advance(30);
        Assert.IsFalse(fixture.Store.Attempts().Single().IsSubmitted);
        fixture.AllowWrites();
        fixture.Time.Advance(10);
        Assert.IsTrue(fixture.Store.Attempts().Single().IsSubmitted);
        fixture.Time.Advance(60);
        Assert.AreEqual((2, 1), (fixture.Store.Mistakes().Single().Number, fixture.Store.Mistakes().Single().WrongCount));
        run.Dispose();

        // Leaving tries once more.
        run = await ExamRun.PracticeAsync("r2", fixture.Context);
        fixture.BlockWrites();
        run.Submit();
        fixture.AllowWrites();
        run.Dispose();
        Assert.IsTrue(fixture.Store.Attempts().All(attempt => attempt.IsSubmitted));
        Assert.HasCount(2, fixture.Store.Attempts());
    }

    [TestMethod]
    public async Task MockExamIsSavedAfterAFailedStart()
    {
        using var fixture = await PracticeFixture.CreateAsync();
        using var run = await ExamRun.MockAsync(Subject.Reading, ["r1", "r2"], fixture.Context);
        fixture.BlockWrites();
        run.Start();
        fixture.AllowWrites();
        fixture.Time.Advance(10);
        Assert.AreEqual(10, fixture.Store.Attempts().Single().Elapsed);
    }

    [TestMethod]
    public async Task HalfAnEmojiIsJustAWrongAnswer()
    {
        using var fixture = await PracticeFixture.CreateAsync();
        using var run = await ExamRun.PracticeAsync("r1", fixture.Context);
        run.Start();
        run.Session.Respond(1, "tea \uD83D");
        run.Submit();
        Assert.AreEqual(0, run.Session.Grade!.Correct);
        Assert.HasCount(2, fixture.Store.Mistakes());
    }

    [TestMethod]
    public async Task InterruptedMockExamContinuesWhereItStopped()
    {
        using var fixture = await PracticeFixture.CreateAsync();
        using (var run = await ExamRun.MockAsync(Subject.Listening, ["l1", "l2"], fixture.Context))
        {
            run.Start();
            fixture.Time.Advance(17);
        }
        fixture.Time.Advance(500);
        var attempt = fixture.Store.Attempts().Single();
        CollectionAssert.AreEqual(new[] { "media/intro.mp3", "media/outro.mp3" }, ExamRun.Paths(attempt, fixture.Content).TakeLast(2).ToList());
        using var continued = await ExamRun.ResumeAsync(attempt, fixture.Context);
        Assert.IsTrue(continued.IsWaiting(ExamAppearance.Computer));
        continued.Play();
        Assert.AreEqual((2, 3.0, true, 1), (continued.Audio!.TrackIndex, continued.Audio.CurrentTime, continued.Audio.IsPlaying, continued.Session.UnitIndex));
    }

    [TestMethod]
    public async Task LocatingPlaysTheSentence()
    {
        using var fixture = await PracticeFixture.CreateAsync();
        using var run = await ExamRun.MockAsync(Subject.Listening, ["l1", "l2"], fixture.Context);
        run.Start();
        run.Submit();
        run.Session.ShowUnit(1);
        run.Locate(run.Session.Question(3)!);
        Assert.AreEqual((5, 5), (run.Session.Evidence!.First, run.Session.Evidence.Last));
        Assert.AreEqual((12.0, true, 1), (run.Audio!.CurrentTime, run.Audio.IsPlaying, run.Audio.CurrentUnit));
        // A question without a known sentence changes nothing.
        run.Locate(run.Session.Question(4)!);
        Assert.AreEqual(1, run.Session.Evidence.Serial);
    }

    [TestMethod]
    public async Task ReadingMockExamLastsAnHour()
    {
        using var fixture = await PracticeFixture.CreateAsync();
        using var run = await ExamRun.MockAsync(Subject.Reading, ["r1", "r2"], fixture.Context);
        run.Start();
        fixture.Time.Advance(3599);
        Assert.IsFalse(run.Session.IsReview);
        fixture.Time.Advance(1);
        Assert.IsTrue(run.Session.IsReview);
        Assert.AreEqual("r1 r2", string.Join(' ', fixture.Store.Attempts().Single().UnitIDs));
    }
}

[TestClass]
public class IntensiveRunTests
{
    [TestMethod]
    public async Task CurrentSentenceFollowsTheRecording()
    {
        using var fixture = await PracticeFixture.CreateAsync();
        using var run = await IntensiveRun.OpenAsync("l1", fixture.Context);
        Assert.AreEqual(0, run.Current, "the silence before the first sentence counts towards it");
        var log = new ChangeLog(run);
        run.Audio.Play();
        fixture.Time.Advance(2.5);
        Assert.AreEqual("", log.Take());
        fixture.Time.Advance(1);
        Assert.AreEqual((1, "Current CurrentSentence"), (run.Current, log.Take()));
        run.Audio.Seek(5.5);
        Assert.AreEqual(2, run.Current);
        run.Move(-1);
        Assert.AreEqual((1, 3.0), (run.Current, run.Audio.CurrentTime));
        run.Move(-1);
        run.Move(-1);
        Assert.AreEqual(0, run.Current);
        Assert.IsEmpty(fixture.Store.Attempts());
    }

    /// <summary>2002 ms are 2.002 s, and this times 1000 is a little less than 2002.</summary>
    [TestMethod]
    public void SentenceStartsExactlyAtItsTime()
    {
        var time = new ManualTime();
        var player = new AudioPlayer([new AudioTrack(Make.Sound(10), "a", 0)], (_, format) => new SilentAudioOutput(format.Duration, time), time);
        using var run = new IntensiveRun(Make.Unit("u"), Make.Transcript((0, 0, 900), (1, 1001, 1900), (2, 2002, 3000), (3, 3500, 4000)), player);
        run.Play(run.Sentences[3]);
        run.Move(-1);
        Assert.AreEqual(2, run.Current);
        run.Move(1);
        Assert.AreEqual(3, run.Current);
        Assert.AreEqual(1, SentenceTracker.WordAt(2.502, run.Sentences[2]));
    }

    [TestMethod]
    public void WordsAreFoundInTheSentence()
    {
        static SentenceWords Words(string text, params IEnumerable<string> words) => new(new TranscriptSentence { Index = 0, Text = text, Start = 0, End = 1, Words = [.. words.Select(word => new TranscriptWord(word, 0, 1))] });
        var same = Words("The tea, the milk.", "The", "tea,", "the", "milk.");
        Assert.AreEqual((new TextSpan(0, 3), new TextSpan(9, 3), new TextSpan(13, 5)), (same.RangeOf(0), same.RangeOf(2), same.RangeOf(3)));
        // Between two characters, a click belongs to the word before or after.
        Assert.AreEqual((0, 0, 1, 3, 3), (same.WordAt(0), same.WordAt(3), same.WordAt(4), same.WordAt(13), same.WordAt(18)));
        Assert.IsNull(same.RangeOf(4));

        var different = Words("“Ten” pounds", "10", "pounds");
        Assert.IsNull(different.RangeOf(0));
        Assert.AreEqual(new TextSpan(6, 6), different.RangeOf(1));
        Assert.AreEqual((null, 1), (different.WordAt(2), different.WordAt(7)));
        Assert.IsNull(Words("").WordAt(0));
    }

    [TestMethod]
    public async Task LoopStaysInTheSentence()
    {
        using var fixture = await PracticeFixture.CreateAsync();
        using var run = await IntensiveRun.OpenAsync("l1", fixture.Context);
        run.Play(run.Sentences[1]);
        run.IsLooping = true;
        Assert.AreEqual((3.0, 4.15), run.Audio.Loop);
        fixture.Time.Advance(10);
        Assert.AreEqual(1, run.Current);
        Assert.IsTrue(run.Audio.CurrentTime is >= 3 and <= 4.2);
        run.Move(1);
        Assert.AreEqual((2, (5.0, 6.15)), (run.Current, run.Audio.Loop));
        run.IsLooping = false;
        Assert.IsNull(run.Audio.Loop);
        run.Audio.Seek(3.1);
        Assert.AreEqual(1, run.Current);
    }

    [TestMethod]
    public async Task DictationPlaysOneSentence()
    {
        using var fixture = await PracticeFixture.CreateAsync();
        using var run = await IntensiveRun.OpenAsync("l1", fixture.Context);
        run.IsLooping = true;
        run.Audio.Play();
        run.IsDictating = true;
        Assert.IsFalse(run.IsLooping || run.Audio.IsPlaying);
        run.Move(1);
        fixture.Time.Advance(5);
        Assert.IsFalse(run.Audio.IsPlaying);
        Assert.AreEqual(4.15, run.Audio.CurrentTime, 0.02);
        run.Toggle();
        Assert.AreEqual(3, run.Audio.CurrentTime, "playing repeats the sentence");

        run.Inputs[1] = "sentence one";
        run.Check(run.Sentences[1]);
        CollectionAssert.AreEqual(new[] { DictationState.Correct, DictationState.Missed, DictationState.Extra }, run.Results[1].Select(word => word.State).ToList());
        run.Retry(run.Sentences[1]);
        Assert.IsEmpty(run.Results);
        Assert.AreEqual("sentence one", run.Inputs[1]);
        run.IsDictating = false;
        Assert.IsNull(run.Audio.StopTime);
    }

    [TestMethod]
    public void WordsAreFoundByTime()
    {
        var sentence = Make.Transcript((1, 3000, 4000)).Sentences.Single();
        CollectionAssert.AreEqual(new int?[] { null, 0, 0, 1, 1 }, new[] { 2.9, 3.0, 3.49, 3.5, 9.0 }.Select(time => SentenceTracker.WordAt(time, sentence)).ToList());
    }
}

[TestClass]
public class WritingRunTests
{
    private static async Task<WritingRun> OpenAsync(PracticeFixture fixture, bool isMock, params string[] ids)
    {
        var tasks = new List<WritingTask>();
        foreach (var id in ids) tasks.Add(await fixture.Content.Reader.WritingAsync(id));
        return new WritingRun(tasks, isMock, fixture.Context);
    }

    [TestMethod]
    public async Task DraftIsSavedAfterTypingAndContinued()
    {
        using var fixture = await PracticeFixture.CreateAsync();
        using (var run = await OpenAsync(fixture, false, "w1"))
        {
            Assert.AreEqual(1200, run.Limit);
            fixture.Time.Advance(5);
            Assert.IsEmpty(fixture.Store.Essays());
            run.Write("One", 0);
            fixture.Time.Advance(0.8);
            run.Write("One two", 0);
            fixture.Time.Advance(0.8);
            Assert.IsEmpty(fixture.Store.Essays(), "still typing");
            fixture.Time.Advance(0.3);
            Assert.AreEqual("One two", fixture.Store.Draft("w1")!.Text);
            Assert.AreEqual((2, 2 / 150.0), (run.WordCount(0), run.Progress));
            run.Write("One two three", 0);
        }
        Assert.AreEqual("One two three", fixture.Store.Draft("w1")!.Text, "closing saves at once");
        using var continued = await OpenAsync(fixture, false, "w1");
        Assert.AreEqual(("One two three", 6.0), (continued.Texts[0], continued.Elapsed));
    }

    [TestMethod]
    public async Task PracticeMayGoOverTimeButTheMockExamEnds()
    {
        using var fixture = await PracticeFixture.CreateAsync();
        using var practice = await OpenAsync(fixture, false, "w2");
        practice.Write("Text", 0);
        fixture.Time.Advance(2500);
        Assert.AreEqual((-100.0, false), (practice.Remaining, practice.IsSubmitted));
        practice.Submit();

        using var mock = await OpenAsync(fixture, true, "w1", "w2");
        Assert.AreEqual(3600, mock.Limit);
        Assert.AreEqual("", mock.Texts[1], "a mock exam doesn't continue the draft of a practice");
        mock.Write("Chart", 0);
        fixture.Time.Advance(3600);
        Assert.IsTrue(mock.IsSubmitted);
        var essay = fixture.Store.Essays().Single(essay => essay.IsMock);
        Assert.AreEqual(("w1", "Chart", true, 3600.0), (essay.UnitID, essay.Text, essay.IsSubmitted, essay.Elapsed), "a task without text leaves no record");
        mock.Write("late", 0);
        Assert.AreEqual("Chart", mock.Texts[0]);
    }

    [TestMethod]
    public async Task FinishedVersionIsSavedOnceThereIsRoom()
    {
        using var fixture = await PracticeFixture.CreateAsync();
        using var run = await OpenAsync(fixture, false, "w1");
        var log = new ChangeLog(run);
        run.Write("First", 0);
        Assert.AreEqual("Texts CanSubmit Progress", log.Take());
        Assert.IsTrue(run.CanSubmit);
        fixture.BlockWrites();
        run.Submit();
        Assert.IsTrue(run.IsSubmitted && !run.IsSaved);
        // The next draft doesn't replace the version that still waits.
        run.StartNewDraft(keepsText: false);
        fixture.AllowWrites();
        log.Take();
        fixture.Time.Advance(10);
        Assert.IsTrue(run.IsSaved);
        Assert.Contains("IsSaved", log.Take());
        Assert.AreEqual(("First", true), (fixture.Store.Essays().Single().Text, fixture.Store.Essays().Single().IsSubmitted));
    }

    [TestMethod]
    public async Task NewDraftKeepsTheOldVersion()
    {
        using var fixture = await PracticeFixture.CreateAsync();
        using var run = await OpenAsync(fixture, false, "w1");
        run.Write("First", 0);
        run.Submit();
        Assert.IsNull(fixture.Store.Draft("w1"));
        run.StartNewDraft(keepsText: true);
        Assert.AreEqual(("First", 0.0, false), (run.Texts[0], run.Elapsed, run.IsSubmitted));
        run.Write("Second", 0);
        run.Save();
        CollectionAssert.AreEquivalent(new[] { "First", "Second" }, fixture.Store.Essays().Select(essay => essay.Text).ToList());
        run.Discard();
        fixture.Time.Advance(60);
        Assert.AreEqual("First", fixture.Store.Essays().Single().Text);
    }
}

[TestClass]
public class SpellingRunTests
{
    [TestMethod]
    public async Task ReturnChecksAndMovesOn()
    {
        using var fixture = await PracticeFixture.CreateAsync();
        using var run = await SpellingRun.OpenAsync("s1", fixture.Context);
        CollectionAssert.AreEqual(new[] { "media/word.mp3" }, run.AudioPaths.ToList());
        run.Input = "  ";
        run.Confirm();
        Assert.IsNull(run.Drill.Feedback, "nothing was typed");
        run.Reveal();
        Assert.IsFalse(run.Drill.Feedback);
        run.Reveal();
        run.Confirm();
        Assert.AreEqual(("director", ""), (run.Drill.Current!.Id, run.Input));
        run.Input = "director";
        run.Confirm();
        Assert.IsTrue(run.Drill.Feedback);
        Assert.AreEqual((1, 0), (fixture.Store.Spelling().Single(item => item.ItemID == "France").Mistakes, fixture.Store.Spelling().Single(item => item.ItemID == "director").Mistakes));

        using var mistakes = await SpellingRun.MistakesAsync(fixture.Context);
        Assert.AreEqual("France", mistakes.Drill.Queue.Single().Id);
    }

    [TestMethod]
    public async Task SoundsReplaceEachOther()
    {
        using var fixture = await PracticeFixture.CreateAsync();
        using var run = await SpellingRun.OpenAsync("s1", fixture.Context);
        await run.PlayAsync("media/word.mp3");
        await run.PlayAsync("media/word.mp3");
        CollectionAssert.AreEqual(new[] { false, true }, fixture.Outputs.Select(output => output.IsPlaying).ToList());
        await run.PlayAsync(null);
        Assert.IsFalse(fixture.Outputs[1].IsPlaying);
        await run.PlayAsync("media/missing.mp3");
        Assert.Contains("media/missing.mp3", run.AudioError!);
        await run.PlayAsync("media/word.mp3");
        Assert.IsNull(run.AudioError);
        fixture.Outputs[2].Fail("no device");
        Assert.Contains("no device", run.AudioError!);
        run.Dispose();
        await run.PlayAsync("media/word.mp3");
        Assert.HasCount(3, fixture.Outputs);
    }

    /// <summary>Some editions of Windows come without a media player.</summary>
    [TestMethod]
    public async Task MissingMediaPlayerIsReported()
    {
        using var fixture = await PracticeFixture.CreateAsync();
        var context = fixture.Context with { Audio = (_, _) => throw new System.Runtime.InteropServices.COMException("Class not registered") };
        using var run = await SpellingRun.OpenAsync("s1", context);
        await run.PlayAsync("media/word.mp3");
        Assert.AreEqual(L.T("Can’t play the audio: %@", "Class not registered"), run.AudioError);
        var error = await Assert.ThrowsExactlyAsync<PackException>(() => IntensiveRun.OpenAsync("l1", context));
        Assert.AreEqual(run.AudioError, error.Message);
    }
}
