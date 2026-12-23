using CommunityToolkit.Mvvm.ComponentModel;
using IELTSExpert.Core.Format;

namespace IELTSExpert.Core.Practice;

/// <param name="Path">Path inside the pack, for error messages.</param>
/// <param name="UnitIndex">The matching unit; null for the opening and ending of a mock exam.</param>
public sealed record AudioTrack(byte[] Data, string Path, int? UnitIndex = null);

/// <summary>Creates the output for one track, whose format is already known.</summary>
public delegate IAudioOutput AudioOutputFactory(byte[] data, AudioFormat format);

/// <summary>Plays one or more tracks in order. A practice has one; a mock exam has an opening, its parts and an ending. All times are in seconds.</summary>
public sealed partial class AudioPlayer : ObservableObject, IDisposable
{
    /// <summary>Windows reports the position only a few times per second, which is too coarse to stop after a sentence.</summary>
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(10);

    /// <summary>The speeds to choose from. The voice keeps its pitch.</summary>
    public static IReadOnlyList<double> Rates { get; } = [0.5, 0.75, 0.9, 1, 1.1, 1.25, 1.5, 2];

    private readonly TimeProvider time;
    private readonly IReadOnlyList<int?> unitIndices;
    private readonly IReadOnlyList<IAudioOutput> outputs;
    private ITimer? ticker;
    private double rate = 1;
    private bool isDisposed;

    public AudioPlayer(IReadOnlyList<AudioTrack> tracks, AudioOutputFactory create, TimeProvider? time = null)
    {
        this.time = time ?? TimeProvider.System;
        unitIndices = [.. tracks.Select(track => track.UnitIndex)];
        var outputs = new List<IAudioOutput>();
        try
        {
            foreach (var track in tracks)
            {
                var format = AudioFormat.Read(track.Data) ?? throw PackException.Corrupted($"can’t parse {track.Path}");
                var output = Create(create, track.Data, format);
                outputs.Add(output);
                output.Ended += () => { if (output == Output && IsPlaying) FinishTrack(); };
                // A track that isn't current reports its failure again when its turn comes.
                output.Failed += reason => { if (output == Output) Fail(reason); };
            }
        }
        catch
        {
            outputs.ForEach(output => output.Dispose());
            throw;
        }
        this.outputs = outputs;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Duration), nameof(CurrentUnit))]
    public partial int TrackIndex { get; private set; }

    [ObservableProperty]
    public partial double CurrentTime { get; private set; }

    [ObservableProperty]
    public partial bool IsPlaying { get; private set; }

    /// <summary>Why nothing can be heard; null when everything is fine.</summary>
    [ObservableProperty]
    public partial string? Error { get; private set; }

    /// <summary>1 is the normal speed.</summary>
    public double Rate
    {
        get => rate;
        set
        {
            if (!SetProperty(ref rate, value)) return;
            foreach (var output in outputs) output.Rate = value;
        }
    }

    /// <summary>The range to repeat when looping a sentence.</summary>
    public (double Start, double End)? Loop { get; set; }

    /// <summary>Pauses here automatically, to play a single sentence in dictation.</summary>
    public double? StopTime { get; set; }

    /// <summary>When reviewing a mock exam, stop after each part instead of moving on.</summary>
    public bool StopsAfterTrack { get; set; }

    public double Duration => Output.Duration;
    public double TotalDuration => outputs.Sum(output => output.Duration);
    public int? CurrentUnit => unitIndices[TrackIndex];

    private IAudioOutput Output => outputs[TrackIndex];

    public void Play()
    {
        if (IsPlaying || isDisposed) return;
        if (CurrentTime >= Duration - 0.05) Seek(0);
        // The output may have lost its position together with the sound.
        else if (Error is not null) Seek(CurrentTime);
        Error = null;
        IsPlaying = true;
        ticker ??= time.CreateTimer(_ => Tick(), null, Interval, Interval);
        Output.Play();
    }

    public void Pause()
    {
        if (isDisposed) return;
        if (IsPlaying) CurrentTime = Math.Min(Output.Position, Duration);
        Stop();
    }

    public void Toggle()
    {
        if (IsPlaying) Pause();
        else Play();
    }

    public void Seek(double position)
    {
        if (isDisposed) return;
        var target = Math.Clamp(position, 0, Duration);
        Output.Position = target;
        CurrentTime = target;
    }

    public void Skip(double seconds) => Seek(CurrentTime + seconds);

    /// <summary>Switches to the audio of a unit; does nothing if it is already current.</summary>
    public void Select(int unit)
    {
        var track = unitIndices.ToList().IndexOf(unit);
        if (track < 0 || track == TrackIndex) return;
        Pause();
        Loop = null;
        TrackIndex = track;
        Seek(0);
    }

    /// <summary>Seeks by the position in the whole sequence, to resume an interrupted mock exam.</summary>
    public void SeekOverall(double offset)
    {
        var rest = offset;
        for (var index = 0; index < outputs.Count; index++)
        {
            if (rest < outputs[index].Duration || index == outputs.Count - 1)
            {
                TrackIndex = index;
                Seek(rest);
                return;
            }
            rest -= outputs[index].Duration;
        }
    }

    public void Dispose()
    {
        isDisposed = true;
        ticker?.Dispose();
        ticker = null;
        IsPlaying = false;
        foreach (var output in outputs) output.Dispose();
    }

    private static IAudioOutput Create(AudioOutputFactory create, byte[] data, AudioFormat format)
    {
        try { return create(data, format); }
        // Some editions of Windows have no media player.
        catch (Exception error) when (error is not (PackException or OperationCanceledException)) { throw PackException.Audio(error); }
    }

    private void Stop()
    {
        ticker?.Dispose();
        ticker = null;
        Output.Pause();
        IsPlaying = false;
    }

    private void Tick()
    {
        // The timer may already have scheduled a tick when it was stopped.
        if (ticker is null || !IsPlaying) return;
        CurrentTime = Math.Min(Output.Position, Duration);
        if (StopTime is { } stop && CurrentTime >= stop)
        {
            StopTime = null;
            Stop();
        }
        else if (Loop is var (start, end) && CurrentTime >= end)
        {
            Seek(start);
        }
    }

    private void FinishTrack()
    {
        if (Loop is var (start, _))
        {
            Seek(start);
            Output.Play();
            return;
        }
        Stop();
        if (TrackIndex + 1 >= outputs.Count || StopsAfterTrack)
        {
            CurrentTime = Duration;
            return;
        }
        TrackIndex++;
        Seek(0);
        Play();
    }

    private void Fail(string reason)
    {
        if (isDisposed) return;
        Stop();
        Error = reason;
    }
}
