namespace IELTSExpert.Core;

/// <summary>Plays one or more tracks in order. A practice has one; a mock exam has an opening, its parts and an ending. All times are in seconds.</summary>
public sealed class AudioPlayer : CoreMirror<CoreAudioPlayer, AudioPlayerState>
{
    /// <summary>Windows reports the position only a few times per second, which is too coarse to stop after a sentence.</summary>
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(10);

    private readonly TimeProvider time;
    private ITimer? ticker;

    internal AudioPlayer(CoreAudioPlayer core, SyncGroup group, TimeProvider time) : base(group, core, core => core.Revision(), core => core.State()) => this.time = time;

    /// <summary>The speeds to choose from. The voice keeps its pitch.</summary>
    public static IReadOnlyList<double> Rates { get; } = CoreMethods.AudioRates();

    public int TrackIndex => State.TrackIndex;

    /// <summary>The unit of the current track; null for the opening and ending of a mock exam.</summary>
    public int? CurrentUnit => State.CurrentUnit;
    public double CurrentTime => State.CurrentTime;
    public double Duration => State.Duration;
    public bool IsPlaying => State.IsPlaying;

    /// <summary>Why nothing can be heard; null when everything is fine.</summary>
    public string? Error => State.Error;

    /// <summary>1 is the normal speed.</summary>
    public double Rate { get => State.Rate; set => Call(core => core.SetRate(value)); }

    public void Play() => Call(core => core.Play());

    public void Pause() => Call(core => core.Pause());

    public void Toggle() => Call(core => core.Toggle());

    public void Seek(double position) => Call(core => core.Seek(position));

    public void Skip(double seconds) => Call(core => core.Skip(seconds));

    /// <summary>The run closes the player in the library.</summary>
    internal void Release()
    {
        Close();
        StopTicking();
    }

    private protected override void OnRead(CoreAudioPlayer core)
    {
        if (!IsPlaying) StopTicking();
        else ticker ??= time.CreateTimer(_ => Tick(), null, Interval, Interval);
    }

    private void Tick()
    {
        // The timer may already have scheduled a tick when it was stopped.
        if (ticker is not null) Call(core => core.Tick());
    }

    private void StopTicking()
    {
        ticker?.Dispose();
        ticker = null;
    }
}
