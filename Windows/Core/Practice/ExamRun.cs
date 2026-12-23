using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using IELTSExpert.Core.Format;
using IELTSExpert.Core.Grading;
using IELTSExpert.Core.Localization;
using IELTSExpert.Core.Model;
using IELTSExpert.Core.Settings;
using IELTSExpert.Core.Storage;

namespace IELTSExpert.Core.Practice;

/// <summary>Connects the answers, audio and storage of a listening or reading exercise: timing, autosaving and submitting.</summary>
public sealed partial class ExamRun : ObservableObject, IDisposable
{
    private const double SaveInterval = 10;

    private readonly PracticeContext context;
    private readonly PracticeClock clock;
    private readonly PersistentWrite submission;
    /// <summary>Null for a mistake that was opened for viewing only; it creates no record.</summary>
    private Attempt? attempt;
    private bool isStored;
    private bool isDiscarded;
    private bool isDisposed;
    private double secondsSinceSave;

    private ExamRun(PracticeContext context, ExamSession session, Attempt? attempt, bool isStored, string title, IReadOnlyDictionary<string, Transcript> transcripts, AudioPlayer? audio)
    {
        this.context = context;
        this.attempt = attempt;
        this.isStored = isStored;
        Session = session;
        Title = title;
        Transcripts = transcripts;
        Audio = audio;
        clock = new PracticeClock(context.Time, Advance);
        submission = new PersistentWrite(context.Time);
        session.PropertyChanged += OnSessionChanged;
        if (audio is null) return;
        audio.StopsAfterTrack = !IsLiveMock;
        audio.PropertyChanged += OnAudioChanged;
    }

    public ExamSession Session { get; }
    public AudioPlayer? Audio { get; }

    /// <summary>By the id of the unit; empty for reading.</summary>
    public IReadOnlyDictionary<string, Transcript> Transcripts { get; }
    public string Title { get; }
    public string PackID => context.Content.PackID;
    public RecordStore Store => context.Store;

    /// <summary>The clock runs. In the exam style, listening starts with a click on Play. A mock exam whose recording failed has to be started again, and then continues where it stopped.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AsksBeforeLeaving))]
    public partial bool HasStarted { get; private set; }
    public bool IsLiveMock => Session.IsMock && !Session.IsReview;

    /// <summary>A single question opened from the mistakes list has no overall score.</summary>
    public bool ShowsScore => attempt is not null && Session.IsReview;
    public double? Band => Session.Grade is { } grade ? BandScale.Estimate(Session.Subject, grade.Correct, grade.Total) : null;

    /// <summary>A mock exam that has begun can be saved or discarded; everything else closes at once.</summary>
    public bool AsksBeforeLeaving => IsLiveMock && HasStarted;

    /// <summary>A mistake and a mock exam can't be done again from their review.</summary>
    public bool CanRetake => ShowsScore && !Session.IsMock;

    /// <summary>The recording of a mock exam is playing. The exam style then shows this instead of the time.</summary>
    public bool IsListening => IsLiveMock && Audio is { IsPlaying: true };

    /// <summary>The player that buttons and shortcuts may use: none while the notice waits for Play, nor in a mock exam.</summary>
    public AudioPlayer? ControllableAudio(ExamAppearance appearance) => IsWaiting(appearance) || IsLiveMock ? null : Audio;

    /// <summary>What the recording of a mock exam is doing, in the native appearance.</summary>
    public string RecordingStatus => !IsListening ? L.T("The recording has ended. Check your answers.")
        : Audio?.CurrentUnit is { } unit ? L.T("Playing Part %lld", unit + 1) : L.T("Playing the instructions");

    /// <summary>Progress, or the result in a review.</summary>
    public string Summary
    {
        get
        {
            if (!Session.IsReview) return L.T("%@ %lld, %lld / %lld answered", Session.Subject.PartName, Session.Unit.Part, Session.AnsweredCount, Session.Numbers.Count);
            if (!ShowsScore || Session.Grade is not { } grade) return L.T("Explanations");
            return L.T("%lld / %lld correct", grade.Correct, grade.Total) + (Band is { } band ? L.T(", estimated band %@", Labels.Band(band)) : "");
        }
    }

    // MARK: Creation

    /// <summary>Continues the unfinished attempt of a unit. Without one, reviews the last submitted attempt, or starts the first one.</summary>
    public static Task<ExamRun> ExerciseAsync(string unitID, PracticeContext context, CancellationToken cancellation = default) =>
        context.Store.UnfinishedPractice(unitID) is null && context.Store.SubmittedPractice(unitID) is { } submitted
            ? ResumeAsync(submitted, context, cancellation)
            : PracticeAsync(unitID, context, cancellation);

    /// <summary>Continues the unfinished attempt of a unit, or starts a new one.</summary>
    public static async Task<ExamRun> PracticeAsync(string unitID, PracticeContext context, CancellationToken cancellation = default)
    {
        if (context.Store.UnfinishedPractice(unitID) is { } unfinished) return await ResumeAsync(unfinished, context, cancellation);
        var unit = await context.Content.Reader.ExamAsync(unitID, cancellation);
        return await CreateAsync(new ExamSession([unit]), NewAttempt([unit], isMock: false, unit.Title, context), isStored: false, unit.Title, context, cancellation);
    }

    public static async Task<ExamRun> MockAsync(Subject subject, IReadOnlyList<string> unitIDs, PracticeContext context, CancellationToken cancellation = default)
    {
        var units = await UnitsAsync(unitIDs, context, cancellation);
        var title = subject.MockTitle;
        return await CreateAsync(new ExamSession(units, isMock: true), NewAttempt(units, isMock: true, title, context), isStored: false, title, context, cancellation);
    }

    /// <summary>Continues an unsubmitted attempt or reviews a submitted one.</summary>
    public static async Task<ExamRun> ResumeAsync(Attempt attempt, PracticeContext context, CancellationToken cancellation = default)
    {
        var units = await UnitsAsync(attempt.UnitIDs, context, cancellation);
        var session = new ExamSession(units, attempt.IsMock, null, attempt.Responses, attempt.Flagged, attempt.Elapsed, attempt.IsSubmitted);
        return await CreateAsync(session, attempt, isStored: true, attempt.IsMock ? attempt.Subject.MockTitle : attempt.Title, context, cancellation);
    }

    /// <summary>Shows a mistake with its explanation.</summary>
    public static async Task<ExamRun> MistakeAsync(string unitID, int number, string response, PracticeContext context, CancellationToken cancellation = default)
    {
        var unit = await context.Content.Reader.ExamAsync(unitID, cancellation);
        var session = new ExamSession([unit], responses: response.Length == 0 ? null : new Dictionary<int, string> { [number] = response }, isSubmitted: true);
        session.GoTo(number);
        return await CreateAsync(session, null, isStored: false, unit.Title, context, cancellation);
    }

    /// <summary>What has to be downloaded before an attempt can be opened.</summary>
    public static IReadOnlyList<string> Paths(Attempt attempt, Library.LibraryContent content) =>
        [.. attempt.UnitIDs.SelectMany(content.Paths), .. attempt.IsMock && !attempt.IsSubmitted ? content.GuidancePaths(attempt.Subject) : []];

    private static Attempt NewAttempt(IReadOnlyList<ExamUnit> units, bool isMock, string title, PracticeContext context)
    {
        var now = context.Time.GetUtcNow();
        return new Attempt
        {
            PackID = context.Content.PackID,
            Subject = units[0].Subject,
            IsMock = isMock,
            Title = title,
            UnitIDs = [.. units.Select(unit => unit.Id)],
            StartedAt = now,
            UpdatedAt = now,
            Total = units.Sum(unit => unit.Questions.Count()),
        };
    }

    private static async Task<IReadOnlyList<ExamUnit>> UnitsAsync(IReadOnlyList<string> ids, PracticeContext context, CancellationToken cancellation)
    {
        var units = new List<ExamUnit>();
        foreach (var id in ids) units.Add(await context.Content.Reader.ExamAsync(id, cancellation));
        return units;
    }

    private static async Task<ExamRun> CreateAsync(ExamSession session, Attempt? attempt, bool isStored, string title, PracticeContext context, CancellationToken cancellation)
    {
        var content = context.Content;
        var isLiveMock = session.IsMock && !session.IsReview;
        var transcripts = new Dictionary<string, Transcript>(StringComparer.Ordinal);
        AudioPlayer? audio = null;
        if (session.Subject == Subject.Listening)
        {
            var tracks = new List<AudioTrack>();
            if (isLiveMock && content.Catalog.IntroAudio is { } intro) tracks.Add(await content.TrackAsync(intro, cancellation: cancellation));
            foreach (var (index, unit) in session.Units.Index())
            {
                transcripts[unit.Id] = await content.Reader.TranscriptAsync(unit.Id, cancellation);
                tracks.Add(await content.TrackAsync(unit.Audio ?? throw PackException.EntryNotFound($"{unit.Title} (audio)"), index, cancellation));
            }
            if (isLiveMock && content.Catalog.OutroAudio is { } outro) tracks.Add(await content.TrackAsync(outro, cancellation: cancellation));
            cancellation.ThrowIfCancellationRequested();
            audio = new AudioPlayer(tracks, context.Audio, context.Time);
        }
        if (isLiveMock) session.TimeLimit = audio is null ? MockPaper.Minutes * 60 : audio.TotalDuration + MockPaper.ListeningReview;
        return new ExamRun(context, session, attempt, isStored, title, transcripts, audio);
    }

    // MARK: Progress

    /// <summary>In the exam style a notice waits for a click on Play. Until then nothing below it reacts, and neither the clock nor the audio runs.</summary>
    public bool IsWaiting(ExamAppearance appearance) => appearance == ExamAppearance.Computer && !Session.IsReview && Audio is not null && !HasStarted;

    /// <summary>The click on Play.</summary>
    public void Play()
    {
        Start();
        // Starting a mock exam also starts its audio; a practice starts here.
        if (!IsLiveMock) Audio?.Play();
    }

    /// <summary>Starts the clock, and the audio of a mock exam from where it stopped the last time.</summary>
    public void Start()
    {
        if (HasStarted || Session.IsReview || isDisposed) return;
        HasStarted = true;
        if (Session.IsMock)
        {
            Save(isForced: true);
            Audio?.SeekOverall(Session.Elapsed);
            if (Session.Elapsed < Audio?.TotalDuration) Audio.Play();
        }
        clock.Start();
    }

    /// <summary>A practice without answers leaves no record; a mock exam is saved from the start.</summary>
    public void Save(bool isForced = false)
    {
        if (attempt is null || Session.IsReview || isDiscarded) return;
        secondsSinceSave = 0;
        if (!isStored && !isForced && IsEmpty && !(Session.IsMock && HasStarted)) return;
        attempt = Current(attempt);
        isStored |= Store.Save(attempt);
    }

    public void Submit()
    {
        if (Session.IsReview) return;
        clock.Dispose();
        Audio?.Pause();
        Audio?.StopsAfterTrack = true;
        // The record has to be complete before the screen changes to the review.
        var units = Session.Units;
        var grade = Grader.Grade(units.SelectMany(unit => unit.Groups), Session.Responses);
        if (attempt is not null)
        {
            attempt = Current(attempt) with { SubmittedAt = context.Time.GetUtcNow(), Correct = grade.Correct, Total = grade.Total };
            var submitted = attempt;
            submission.Run(() => Store.Submit(submitted, units, grade));
        }
        Session.Submit();
        Audio?.Select(Session.UnitIndex);
    }

    /// <summary>Leaves without keeping anything.</summary>
    public void Discard()
    {
        clock.Dispose();
        Audio?.Pause();
        if (attempt is not null && isStored) Store.DeleteAttempt(attempt.Id);
        isDiscarded = true;
    }

    /// <summary>Saves and stops everything. Call it when the screen or the app closes.</summary>
    public void Dispose()
    {
        if (isDisposed) return;
        Save();
        // The last answer was removed again. The empty record would hide the review of the attempt before it.
        if (attempt is not null && isStored && !isDiscarded && !Session.IsReview && !Session.IsMock && IsEmpty) Store.DeleteAttempt(attempt.Id);
        submission.Dispose();
        isDisposed = true;
        clock.Dispose();
        Session.PropertyChanged -= OnSessionChanged;
        Audio?.PropertyChanged -= OnAudioChanged;
        Audio?.Dispose();
    }

    private bool IsEmpty => Session.Responses.Count == 0 && Session.Flagged.Count == 0;

    private Attempt Current(Attempt attempt) => attempt with
    {
        Responses = Session.Responses.ToDictionary(),
        Flagged = [.. Session.Flagged],
        Elapsed = Session.Elapsed,
        UpdatedAt = context.Time.GetUtcNow(),
    };

    private void Advance(double seconds)
    {
        if (Session.Advance(seconds))
        {
            Submit();
            return;
        }
        secondsSinceSave += seconds;
        if (secondsSinceSave >= SaveInterval) Save();
    }

    private void OnSessionChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(ExamSession.Responses) or nameof(ExamSession.Flagged)) Save();
        if (args.PropertyName == nameof(ExamSession.UnitIndex) && Session.IsReview) Audio?.Select(Session.UnitIndex);
    }

    /// <summary>The questions follow the recording of a mock exam.</summary>
    private void OnAudioChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (!IsLiveMock || Audio is null) return;
        if (args.PropertyName == nameof(AudioPlayer.TrackIndex) && Audio.CurrentUnit is { } unit) Session.ShowUnit(unit);
        // Without the clock, the time stays the same as the position in the recording. Nothing is lost when it goes on.
        if (args.PropertyName == nameof(AudioPlayer.Error) && Audio.Error is not null && HasStarted && Session.Elapsed < Audio.TotalDuration)
        {
            clock.Dispose();
            Save();
            HasStarted = false;
        }
    }

    // MARK: Review

    /// <summary>Highlights the sentence with the answer; listening also starts playing from it.</summary>
    public void Locate(Question question)
    {
        Session.Locate(question);
        if (question.EvidenceRange is not var (first, _) || !Transcripts.TryGetValue(Session.Unit.Id, out var transcript)) return;
        foreach (var sentence in transcript.Sentences.Where(sentence => sentence.Index == first).Take(1)) Play(sentence);
    }

    /// <summary>Plays from a sentence of the current unit.</summary>
    public void Play(TranscriptSentence sentence)
    {
        if (Audio is null) return;
        Audio.Select(Session.UnitIndex);
        Audio.Seek(sentence.Start / 1000.0);
        Audio.Play();
    }
}
