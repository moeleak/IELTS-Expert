namespace IELTSExpert.Core;

/// <summary>Connects the answers, audio and storage of a listening or reading exercise: timing, autosaving and submitting.</summary>
public sealed class ExamRun : CoreMirror<CoreExamRun, ExamRunState>, IDisposable
{
    private readonly ITimer clock;

    internal ExamRun(CoreExamRun core, RecordStore store, TimeProvider time) : base(store.Group, core, core => core.Revision(), core => core.State())
    {
        Session = new ExamSession(core.Session(), store.Group);
        Notes = new ExamNotes(core.Notes(), store.Group);
        Audio = core.Audio() is { } audio ? new AudioPlayer(audio, store.Group, time) : null;
        Store = store;
        Transcripts = core.Transcripts();
        Title = core.Title();
        PackId = core.PackId();
        CurrentSentence = core.CurrentSentence();
        // Also in a review, where a record may still wait for a disk with free space.
        clock = time.CreateTimer(_ => Call(core => core.Tick()), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
    }

    public ExamSession Session { get; }

    /// <summary>Null for reading.</summary>
    public AudioPlayer? Audio { get; }

    /// <summary>The notes panel of the exam style.</summary>
    public ExamNotes Notes { get; }
    public RecordStore Store { get; }

    /// <summary>By the id of the unit; empty for reading.</summary>
    public IReadOnlyDictionary<string, Transcript> Transcripts { get; }
    public string Title { get; }
    public string PackId { get; }

    /// <summary>The clock runs. In the exam style, listening starts with a click on Play. A mock exam whose recording failed has to be started again, and then continues where it stopped.</summary>
    public bool HasStarted => State.HasStarted;
    public bool IsLiveMock => State.IsLiveMock;

    /// <summary>A single question opened from the mistakes list has no overall score.</summary>
    public bool ShowsScore => State.ShowsScore;
    public double? Band => State.Band;

    /// <summary>A mock exam that has begun can be saved or discarded; everything else closes at once.</summary>
    public bool AsksBeforeLeaving => State.AsksBeforeLeaving;

    /// <summary>A mistake and a mock exam can't be done again from their review.</summary>
    public bool CanRetake => State.CanRetake;

    /// <summary>The recording of a mock exam is playing. The exam style then shows this instead of the time.</summary>
    public bool IsListening => State.IsListening;

    /// <summary>What the recording of a mock exam is doing, in the native appearance.</summary>
    public string RecordingStatus => State.RecordingStatus;

    /// <summary>Progress, or the result in a review.</summary>
    public string Summary => State.Summary;

    /// <summary>False while a submitted attempt waits for a disk with free space.</summary>
    public bool IsSaved => State.IsSaved;

    /// <summary>The index of the sentence in the transcript of the unit on the screen where the recording is now; null before the first one.</summary>
    public int? CurrentSentence { get; private set; }

    /// <summary>In the exam style a notice waits for a click on Play. Until then nothing below it reacts, and neither the clock nor the audio runs.</summary>
    public bool IsWaiting(ExamAppearance appearance) => Ask(core => core.IsWaiting(appearance), false);

    /// <summary>The player that buttons and shortcuts may use: none while the notice waits for Play, nor in a mock exam.</summary>
    public AudioPlayer? ControllableAudio(ExamAppearance appearance) => Ask(core => core.CanControlAudio(appearance), false) ? Audio : null;

    /// <summary>The click on Play.</summary>
    public void Play() => Call(core => core.Play());

    /// <summary>Plays from a sentence of the unit on the screen.</summary>
    public void Play(TranscriptSentence sentence) => Call(core => core.PlaySentence(sentence.Index));

    /// <summary>Starts the clock, and the audio of a mock exam from where it stopped the last time.</summary>
    public void Start() => Call(core => core.Start());

    /// <summary>A practice without answers leaves no record; a mock exam is saved from the start.</summary>
    public void Save() => Call(core => core.Save());

    /// <summary>Grades the answers and shows the review.</summary>
    public void Submit() => Call(core => core.Submit());

    /// <summary>Leaves without keeping anything.</summary>
    public void Discard() => Call(core => core.Discard());

    /// <summary>Highlights the sentence with the answer; listening also starts playing from it.</summary>
    public void Locate(Question question) => Call(core => core.Locate(question.Number));

    /// <summary>Saves and stops everything. Call it when the screen or the app closes.</summary>
    public void Dispose()
    {
        clock.Dispose();
        Close(core => core.Close());
        Session.Release();
        Notes.Release();
        Audio?.Release();
        // The lists show what was saved.
        Store.Group.Sync();
    }

    private protected override void OnRead(CoreExamRun core)
    {
        var sentence = core.CurrentSentence();
        if (sentence == CurrentSentence) return;
        CurrentSentence = sentence;
        Report(nameof(CurrentSentence));
    }
}
