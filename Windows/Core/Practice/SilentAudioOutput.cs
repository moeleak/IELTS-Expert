namespace IELTSExpert.Core.Practice;

/// <summary>Keeps time like a real output without making a sound, for tests on computers that have no sound device.</summary>
public sealed class SilentAudioOutput(double duration, TimeProvider time) : IAudioOutput
{
    private ITimer? end;
    private double position;
    private double rate = 1;
    private long start;

    public event Action? Ended;

    /// <summary>Tests raise it with <see cref="Fail"/>.</summary>
    public event Action<string>? Failed;

    public double Duration => duration;
    public bool IsPlaying => end is not null;

    public double Position
    {
        get => IsPlaying ? Math.Min(position + time.GetElapsedTime(start).TotalSeconds * rate, duration) : position;
        set
        {
            position = Math.Clamp(value, 0, duration);
            if (IsPlaying) Play();
        }
    }

    public double Rate
    {
        get => rate;
        set
        {
            position = Position;
            rate = value;
            if (IsPlaying) Play();
        }
    }

    public void Play()
    {
        end?.Dispose();
        start = time.GetTimestamp();
        ITimer? timer = null;
        timer = time.CreateTimer(_ => { if (timer == end) Finish(); }, null, TimeSpan.FromSeconds((duration - position) / rate), Timeout.InfiniteTimeSpan);
        end = timer;
    }

    public void Pause()
    {
        position = Position;
        end?.Dispose();
        end = null;
    }

    public void Fail(string reason)
    {
        Pause();
        Failed?.Invoke(reason);
    }

    public void Dispose() => Pause();

    private void Finish()
    {
        Pause();
        position = duration;
        Ended?.Invoke();
    }
}
