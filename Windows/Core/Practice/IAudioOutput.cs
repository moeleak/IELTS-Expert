namespace IELTSExpert.Core.Practice;

/// <summary>Plays the sound of one track. Times are in seconds of the recording, independent of the speed.</summary>
public interface IAudioOutput : IDisposable
{
    double Duration { get; }

    double Position { get; set; }

    /// <summary>1 is the normal speed. The pitch stays the same.</summary>
    double Rate { get; set; }

    void Play();

    void Pause();

    /// <summary>The track has played to its end.</summary>
    event Action? Ended;

    /// <summary>The track can't be played, for example because the computer has no sound output.</summary>
    event Action<string>? Failed;
}
