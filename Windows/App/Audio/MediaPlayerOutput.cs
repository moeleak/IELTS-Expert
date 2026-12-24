using System.Diagnostics;
using System.Runtime.InteropServices.WindowsRuntime;
using IELTSExpert.Core;
using Microsoft.UI.Dispatching;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Storage.Streams;

namespace IELTSExpert.Audio;

/// <summary>Plays one track with the media player of Windows, which keeps the pitch at other speeds.</summary>
/// <remarks>The library creates it on one of its own threads, and may already move it to a position or close it there. Everything after that happens on the thread of the interface.</remarks>
public sealed partial class MediaPlayerOutput : IAudioOutput
{
    /// <summary>MF_E_NO_AUDIO_PLAYBACK_DEVICE and MF_E_AUDIO_PLAYBACK_DEVICE_IN_USE.</summary>
    private const int NoDevice = unchecked((int)0xC00D36FA), DeviceInUse = unchecked((int)0xC00D36FB);

    /// <summary>A seek may end this far from its target, in seconds.</summary>
    private const double Tolerance = 0.1;

    /// <summary>Longer than any seek.</summary>
    private static readonly TimeSpan SeekTimeout = TimeSpan.FromSeconds(1);

    private enum State
    {
        Opening,
        Opened,
        Failed,
    }

    private readonly byte[] data;
    private readonly AudioFormat format;
    private readonly DispatcherQueue queue;
    private readonly Lock access = new();

    /// <summary>Null after <see cref="Dispose"/>. A failed player is replaced, because it never recovers.</summary>
    private MediaPlayer? player;
    private InMemoryRandomAccessStream? stream;
    private State state;
    private double rate = 1;

    /// <summary>The player ignores commands before it has opened the sound, or would play the beginning before it jumps.</summary>
    private bool wantsToPlay;

    /// <summary>Where the last seek goes. The player reports the old position until the seek is done.</summary>
    private double target;
    private bool isSeeking;
    private long seekStart;

    /// <summary>The player and the file don't always agree on the duration, so the end counts as the duration of the file.</summary>
    private bool isAtEnd;

    /// <param name="queue">Of the interface, where <see cref="Ended"/> and <see cref="Failed"/> are reported.</param>
    public MediaPlayerOutput(byte[] data, AudioFormat format, DispatcherQueue queue)
    {
        this.data = data;
        this.format = format;
        this.queue = queue;
        lock (access) Load();
    }

    public event Action? Ended;
    public event Action<string>? Failed;

    public double Duration => format.Duration;

    public double Position
    {
        get
        {
            lock (access)
            {
                if (isAtEnd) return Duration;
                if (state != State.Opened || player is null) return target;
                var position = player.PlaybackSession.Position.TotalSeconds;
                if (!isSeeking) return position;
                var elapsed = Stopwatch.GetElapsedTime(seekStart);
                var distance = position - target;
                // The event at the end of a seek may belong to an earlier one, so compare the positions instead.
                isSeeking = (distance < 0 || distance > elapsed.TotalSeconds * rate + Tolerance) && (distance is < 0 and > -Tolerance || elapsed < SeekTimeout);
                return isSeeking ? target : position;
            }
        }
        set
        {
            lock (access)
            {
                isAtEnd = false;
                target = Math.Clamp(value, 0, Duration);
                if (state == State.Opened) Seek();
            }
        }
    }

    public double Rate
    {
        set
        {
            lock (access)
            {
                rate = value;
                if (state == State.Opened) player?.PlaybackSession.PlaybackRate = value;
            }
        }
    }

    public void Play()
    {
        lock (access)
        {
            if (player is null) return;
            isAtEnd = false;
            wantsToPlay = true;
            if (state == State.Opened) player.Play();
            else if (state == State.Failed) Load();
        }
    }

    public void Pause()
    {
        lock (access)
        {
            wantsToPlay = false;
            if (state == State.Opened) player?.Pause();
        }
    }

    public void Dispose()
    {
        lock (access)
        {
            var player = this.player;
            this.player = null;
            player?.Dispose();
            stream?.Dispose();
        }
    }

    private void Load()
    {
        Dispose();
        state = State.Opening;
        var player = this.player = new MediaPlayer { AudioCategory = MediaPlayerAudioCategory.Media, AutoPlay = false };
        // The player reports from another thread. When it is the turn of a report, the player may already be closed.
        void Post(Action action) => queue.TryEnqueue(() =>
        {
            lock (access)
            {
                if (player == this.player) action();
            }
        });
        // Media keys and headphone buttons must not pause a mock exam. This has to come before the source.
        player.CommandManager.IsEnabled = false;
        player.MediaOpened += (_, _) => Post(Open);
        player.MediaEnded += (_, _) => Post(() =>
        {
            isAtEnd = true;
            Ended?.Invoke();
        });
        player.MediaFailed += (_, args) => Post(() =>
        {
            state = State.Failed;
            wantsToPlay = false;
            Failed?.Invoke(Describe(args));
        });
        // Without the tag in front the player seeks by the exact position in the file.
        stream = new InMemoryRandomAccessStream();
        stream.AsStreamForWrite().Write(data, format.Start, format.Length);
        stream.AsStreamForWrite().Flush();
        stream.Seek(0);
        player.Source = MediaSource.CreateFromStream(stream, format.ContentType);
    }

    private void Open()
    {
        state = State.Opened;
        // Opening the source resets the speed.
        player!.PlaybackSession.PlaybackRate = rate;
        if (target > 0) Seek();
        if (wantsToPlay) player.Play();
    }

    private void Seek()
    {
        isSeeking = true;
        seekStart = Stopwatch.GetTimestamp();
        player!.PlaybackSession.Position = TimeSpan.FromSeconds(target);
    }

    private static string Describe(MediaPlayerFailedEventArgs args) => args.ExtendedErrorCode?.HResult switch
    {
        NoDevice => L.T("no speakers or headphones were found"),
        DeviceInUse => L.T("another app is using the speakers or headphones"),
        var code => $"{args.Error} (0x{code ?? 0:X8})",
    };
}
