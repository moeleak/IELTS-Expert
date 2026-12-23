namespace IELTSExpert.Core;

/// <summary>Plays the sound of one track. Times are in seconds of the recording, independent of the speed.</summary>
public interface IAudioOutput : IDisposable
{
    /// <summary>The track has played to its end. Then <see cref="Position"/> is <see cref="Duration"/>.</summary>
    event Action? Ended;

    /// <summary>The track can't be played. The argument says why.</summary>
    event Action<string>? Failed;

    double Duration { get; }
    double Position { get; set; }

    /// <summary>1 is the normal speed. The pitch stays the same.</summary>
    double Rate { set; }

    /// <summary>After a failure this loads the sound again, and then plays from the position or reports the failure once more.</summary>
    void Play();

    void Pause();
}

/// <summary>Creates the output for one track, whose format is already known. The library calls this on one of its threads. Afterwards the output is only used on the thread of the interface.</summary>
public delegate IAudioOutput CreateAudioOutput(byte[] data, AudioFormat format);

/// <summary>Gives the outputs of the app to the library, and their reports as well.</summary>
internal sealed class AudioOutputs(CreateAudioOutput create, SyncGroup group) : AudioOutputFactory
{
    public AudioOutput Create(byte[] data, AudioFormat format, AudioEvents events)
    {
        try { return new Output(create(data, format), events, group); }
        // Some editions of Windows have no media player.
        catch (Exception error) { throw new AudioException.Failed(error.Message); }
    }

    private sealed class Output : AudioOutput
    {
        private readonly IAudioOutput output;
        private readonly AudioEvents events;
        private readonly SyncGroup group;
        private volatile bool isClosed;

        public Output(IAudioOutput output, AudioEvents events, SyncGroup group)
        {
            this.output = output;
            this.events = events;
            this.group = group;
            output.Ended += () => Tell(events => events.Ended());
            output.Failed += reason => Tell(events => events.Failed(reason));
        }

        public double Duration() => output.Duration;
        public double Position() => output.Position;
        public void SetPosition(double seconds) => output.Position = seconds;
        public void SetRate(double rate) => output.Rate = rate;
        public void Play() => output.Play();
        public void Pause() => output.Pause();

        public void Close()
        {
            isClosed = true;
            output.Dispose();
        }

        /// <summary>Later, because the library may be waiting for this output at the moment.</summary>
        private void Tell(Action<AudioEvents> report) => group.Thread.Post(() =>
        {
            if (isClosed) return;
            report(events);
            group.Sync();
        });
    }
}
