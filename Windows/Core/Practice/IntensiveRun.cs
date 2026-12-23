using CommunityToolkit.Mvvm.ComponentModel;
using IELTSExpert.Core.Format;
using IELTSExpert.Core.Model;

namespace IELTSExpert.Core.Practice;

/// <summary>Listening to a recording sentence by sentence, with an optional dictation.</summary>
public sealed partial class IntensiveRun : ObservableObject, IDisposable
{
    private readonly Dictionary<int, string> inputs = [];
    private readonly Dictionary<int, IReadOnlyList<DictationWord>> results = [];
    private SentenceTracker? tracker;
    private int? current;

    public IntensiveRun(ExamUnit unit, Transcript transcript, AudioPlayer audio)
    {
        Unit = unit;
        Audio = audio;
        Sentences = [.. transcript.Sentences];
        Track();
    }

    public ExamUnit Unit { get; }
    public AudioPlayer Audio { get; }
    public IReadOnlyList<TranscriptSentence> Sentences { get; }

    /// <summary>The index of the current sentence. Recordings start with a few seconds of silence, which count towards the first sentence.</summary>
    public int? Current
    {
        get => current;
        private set
        {
            if (SetProperty(ref current, value ?? (Sentences.Count > 0 ? Sentences[0].Index : null))) OnPropertyChanged(nameof(CurrentSentence));
        }
    }

    public TranscriptSentence? CurrentSentence => Sentences.FirstOrDefault(sentence => sentence.Index == Current);

    [ObservableProperty]
    public partial bool IsLooping { get; set; }

    /// <summary>Dictation hides the text and plays one sentence at a time.</summary>
    [ObservableProperty]
    public partial bool IsDictating { get; set; }

    /// <summary>What has been typed for each sentence.</summary>
    public IDictionary<int, string> Inputs => inputs;

    /// <summary>The results of the sentences that were checked.</summary>
    public IReadOnlyDictionary<int, IReadOnlyList<DictationWord>> Results => results;

    public static async Task<IntensiveRun> OpenAsync(string unitID, PracticeContext context, CancellationToken cancellation = default)
    {
        var reader = context.Content.Reader;
        var unit = await reader.ExamAsync(unitID, cancellation);
        var transcript = await reader.TranscriptAsync(unitID, cancellation);
        var track = await context.Content.TrackAsync(unit.Audio ?? throw PackException.EntryNotFound($"{unit.Title} (audio)"), 0, cancellation);
        cancellation.ThrowIfCancellationRequested();
        return new IntensiveRun(unit, transcript, new AudioPlayer([track], context.Audio, context.Time));
    }

    /// <summary>Plays from a sentence, or from one of its words.</summary>
    /// <param name="start">The start of the word in milliseconds.</param>
    public void Play(TranscriptSentence sentence, int? start = null)
    {
        Audio.StopTime = null;
        Audio.Loop = null;
        Current = sentence.Index;
        Audio.Seek((start ?? sentence.Start) / 1000.0);
        UpdateLoop();
        if (IsDictating) Audio.StopTime = End(sentence);
        Audio.Play();
    }

    /// <summary>Playing in dictation repeats the current sentence.</summary>
    public void Toggle()
    {
        if (IsDictating && !Audio.IsPlaying && CurrentSentence is { } sentence) Play(sentence);
        else Audio.Toggle();
    }

    public void Repeat()
    {
        if (CurrentSentence is { } sentence) Play(sentence);
    }

    public void Move(int offset)
    {
        var position = Sentences.Index().Where(item => item.Item.Index == Current).Select(item => (int?)item.Index).FirstOrDefault() + offset;
        if (position >= 0 && position < Sentences.Count) Play(Sentences[position.Value]);
    }

    public void Check(TranscriptSentence sentence)
    {
        results[sentence.Index] = Dictation.Compare(inputs.GetValueOrDefault(sentence.Index) ?? "", sentence.Text);
        OnPropertyChanged(nameof(Results));
    }

    public void Retry(TranscriptSentence sentence)
    {
        results.Remove(sentence.Index);
        OnPropertyChanged(nameof(Results));
        Play(sentence);
    }

    public void Dispose()
    {
        tracker?.Dispose();
        Audio.Dispose();
    }

    partial void OnIsLoopingChanged(bool value)
    {
        UpdateLoop();
        Track();
    }

    partial void OnIsDictatingChanged(bool value)
    {
        Audio.Pause();
        Audio.StopTime = null;
        if (value) IsLooping = false;
        Track();
    }

    /// <summary>While looping or in dictation, the user decides which sentence is current. Otherwise it follows the recording.</summary>
    private void Track()
    {
        tracker?.Dispose();
        tracker = null;
        if (IsLooping || IsDictating) return;
        tracker = new SentenceTracker(Audio, Sentences);
        tracker.Changed += index => Current = index;
        Current = tracker.Current;
    }

    private void UpdateLoop() => Audio.Loop = IsLooping && CurrentSentence is { } sentence ? (sentence.Start / 1000.0, End(sentence)) : null;

    /// <summary>Leave a little extra at the end of a sentence so that the last sound isn't cut off.</summary>
    private static double End(TranscriptSentence sentence) => Math.Max(sentence.End, sentence.Start + 200) / 1000.0 + 0.15;
}
