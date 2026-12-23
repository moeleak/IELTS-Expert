using System.Runtime.InteropServices.WindowsRuntime;
using IELTSExpert.Core.Practice;
using Microsoft.UI.Dispatching;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Storage.Streams;

namespace IELTSExpert.Audio;

/// <summary>Plays one track with the media player of Windows, which keeps the pitch at other speeds.</summary>
public sealed partial class MediaPlayerOutput : IAudioOutput
{
    private readonly MediaPlayer player = new() { AudioCategory = MediaPlayerAudioCategory.Media, AutoPlay = false };
    private readonly InMemoryRandomAccessStream stream = new();
    private readonly DispatcherQueue queue = DispatcherQueue.GetForCurrentThread();
    private double rate = 1;
    private double? pendingPosition;
    private bool isOpened;

    /// <exception cref="InvalidDataException">The data is not sound in a known format.</exception>
    public MediaPlayerOutput(byte[] data)
    {
        var format = AudioFormat.Read(data) ?? throw new InvalidDataException("unknown audio format");
        Duration = format.Duration;
        // Media keys and headphone buttons must not pause a mock exam. This has to come before the source.
        player.CommandManager.IsEnabled = false;
        player.MediaOpened += (_, _) => queue.TryEnqueue(Opened);
        player.MediaEnded += (_, _) => queue.TryEnqueue(() => Ended?.Invoke());
        player.MediaFailed += (_, args) => queue.TryEnqueue(() => Failed?.Invoke(Describe(args)));
        // Without the tag in front the player seeks by the exact position in the file.
        stream.AsStreamForWrite().Write(data, format.Start, format.Length);
        stream.AsStreamForWrite().Flush();
        stream.Seek(0);
        player.Source = MediaSource.CreateFromStream(stream, format.ContentType);
    }

    public event Action? Ended;
    public event Action<string>? Failed;

    public double Duration { get; }

    public double Position
    {
        get => pendingPosition ?? player.PlaybackSession.Position.TotalSeconds;
        set
        {
            var position = Math.Clamp(value, 0, Duration);
            // The player ignores a position that it gets before it has opened the source.
            if (isOpened) player.PlaybackSession.Position = TimeSpan.FromSeconds(position);
            else pendingPosition = position;
        }
    }

    public double Rate
    {
        get => rate;
        set
        {
            rate = value;
            if (isOpened) player.PlaybackSession.PlaybackRate = value;
        }
    }

    public void Play() => player.Play();

    public void Pause() => player.Pause();

    public void Dispose()
    {
        player.Dispose();
        stream.Dispose();
    }

    /// <summary>Opening the source resets the speed.</summary>
    private void Opened()
    {
        isOpened = true;
        player.PlaybackSession.PlaybackRate = rate;
        if (pendingPosition is { } position) player.PlaybackSession.Position = TimeSpan.FromSeconds(position);
        pendingPosition = null;
    }

    private static string Describe(MediaPlayerFailedEventArgs args) => $"{args.Error} (0x{args.ExtendedErrorCode?.HResult ?? 0:X8})";
}
