namespace IELTSExpert.Core.Practice;

/// <summary>Plays the sound of one track. Times are in seconds of the recording, independent of the speed.</summary>
public interface IAudioOutput : IDisposable
{
    double Duration { get; }

    double Position { get; set; }

    /// <summary>1 is the normal speed. The pitch stays the same.</summary>
    double Rate { get; set; }

    /// <summary>After a failure this loads the sound again, and then plays from the position or reports the failure once more.</summary>
    void Play();

    void Pause();

    /// <summary>The track has played to its end.</summary>
    event Action? Ended;

    /// <summary>The track can't be played, for example because the computer has no sound output. This may be reported before the first call of <see cref="Play"/>.</summary>
    event Action<string>? Failed;
}
