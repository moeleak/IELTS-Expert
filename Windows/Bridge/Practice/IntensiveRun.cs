namespace IELTSExpert.Core;

/// <summary>Listening to a recording sentence by sentence, with an optional dictation.</summary>
public sealed class IntensiveRun : CoreMirror<CoreIntensiveRun, IntensiveRunState>, IDisposable
{
    private readonly HalfTexts<int> halves = new();
    private readonly SyncGroup group;

    internal IntensiveRun(CoreIntensiveRun core, SyncGroup group, TimeProvider time) : base(group, core, core => core.Revision(), core => core.State())
    {
        this.group = group;
        Unit = core.Unit();
        Audio = new AudioPlayer(core.Audio(), group, time);
        Sentences = core.Sentences();
    }

    public ExamUnit Unit { get; }
    public AudioPlayer Audio { get; }
    public IReadOnlyList<TranscriptSentence> Sentences { get; }

    /// <summary>The index of the current sentence. Recordings start with a few seconds of silence, which count towards the first sentence.</summary>
    public int? Current => State.Current;
    public TranscriptSentence? CurrentSentence => Sentences.FirstOrDefault(sentence => sentence.Index == Current);
    public bool IsLooping { get => State.IsLooping; set => Call(core => core.SetLooping(value)); }

    /// <summary>Dictation hides the text and plays one sentence at a time.</summary>
    public bool IsDictating { get => State.IsDictating; set => Call(core => core.SetDictating(value)); }

    /// <summary>The results of the sentences that were checked, by the index of the sentence.</summary>
    public IReadOnlyDictionary<int, DictationWord[]> Results => State.Results;

    /// <summary>What has been typed for a sentence. Nobody hears about changes, because only the field of the sentence shows it.</summary>
    public string Input(TranscriptSentence sentence) => halves.Typed(sentence.Index, Ask(core => core.Input(sentence.Index), ""));

    public void Type(string text, TranscriptSentence sentence)
    {
        halves.Remember(sentence.Index, text);
        Call(core => core.SetInput(sentence.Index, text));
    }

    /// <summary>Plays from a sentence, or from one of its words.</summary>
    /// <param name="start">The start of the word in milliseconds.</param>
    public void Play(TranscriptSentence sentence, int? start = null) => Call(core => core.Play(sentence.Index, start));

    /// <summary>Playing in dictation repeats the current sentence.</summary>
    public void Toggle() => Call(core => core.Toggle());

    public void Repeat() => Call(core => core.Repeat());

    /// <summary>Plays the sentence that is <paramref name="offset"/> sentences after the current one.</summary>
    public void Move(int offset) => Call(core => core.MoveBy(offset));

    public void Check(TranscriptSentence sentence) => Call(core => core.Check(sentence.Index));

    public void Retry(TranscriptSentence sentence) => Call(core => core.Retry(sentence.Index));

    /// <summary>Stops everything. Call it when the screen or the app closes.</summary>
    public void Dispose()
    {
        Close(core => core.Close());
        Audio.Release();
        group.Sync();
    }
}
