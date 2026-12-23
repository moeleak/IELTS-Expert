using System.ComponentModel;
using IELTSExpert.Core.Model;

namespace IELTSExpert.Core.Practice;

/// <summary>Reports when another sentence of a recording begins, so that a list isn't refreshed with every tick of the player.</summary>
public sealed class SentenceTracker : IDisposable
{
    private readonly AudioPlayer audio;
    private readonly IReadOnlyList<TranscriptSentence> sentences;

    public SentenceTracker(AudioPlayer audio, IReadOnlyList<TranscriptSentence> sentences)
    {
        this.audio = audio;
        this.sentences = sentences;
        Current = IndexAt(audio.CurrentTime);
        audio.PropertyChanged += Update;
    }

    public event Action<int?>? Changed;

    /// <summary>The index of the sentence that is playing. A pause belongs to the sentence before it; null before the first one.</summary>
    public int? Current { get; private set; }

    public void Dispose() => audio.PropertyChanged -= Update;

    /// <summary>The position of the word that is spoken at a time in seconds; null before the first one.</summary>
    public static int? WordAt(double time, TranscriptSentence sentence)
    {
        for (var index = sentence.Words.Count - 1; index >= 0; index--)
        {
            if (sentence.Words[index].Start <= Milliseconds(time)) return index;
        }
        return null;
    }

    /// <summary>2002 / 1000.0 * 1000 is a little less than 2002, which would belong to the sentence before.</summary>
    private static double Milliseconds(double time) => Math.Round(time * 1000);

    private int? IndexAt(double time)
    {
        for (var position = sentences.Count - 1; position >= 0; position--)
        {
            if (sentences[position].Start <= Milliseconds(time)) return sentences[position].Index;
        }
        return null;
    }

    private void Update(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName != nameof(AudioPlayer.CurrentTime)) return;
        var index = IndexAt(audio.CurrentTime);
        if (index == Current) return;
        Current = index;
        Changed?.Invoke(index);
    }
}
