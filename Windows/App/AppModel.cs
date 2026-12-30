using IELTSExpert.Audio;
using IELTSExpert.Core;
using IELTSExpert.Platform;
using IELTSExpert.Update;
using Microsoft.UI.Dispatching;

namespace IELTSExpert;

/// <summary>What the windows share.</summary>
public sealed partial class AppModel : IDisposable
{
    private readonly HttpFetcher fetcher = LibraryModel.CreateFetcher();
    private readonly RecordDatabase database;
    private readonly CreateAudioOutput audio;
    private PracticeContext? context;

    /// <exception cref="RecordException">The records can't be opened.</exception>
    public AppModel(LaunchOptions options, AppPaths paths, AppSettings settings, DispatcherQueue queue)
    {
        Options = options;
        Paths = paths;
        Settings = settings;
        Time = new InterfaceTime(queue);
        database = new RecordDatabase(paths.Records);
        database.Failed += message => RecordsFailed?.Invoke(message);
        Library = new LibraryModel(paths.Configuration, settings, fetcher);
        Updates = new UpdateModel(paths.Configuration, settings, fetcher, Library);
        Installer = new AppInstaller(this);
        // The machines that run the tests have no sound.
        audio = options.IsOn("SilentAudio") ? (_, format) => new SilentAudioOutput(format.Duration, Time) : (data, format) => new MediaPlayerOutput(data, format, queue);
    }

    public LaunchOptions Options { get; }
    public AppPaths Paths { get; }
    public AppSettings Settings { get; }
    public LibraryModel Library { get; }
    public UpdateModel Updates { get; }
    internal AppInstaller Installer { get; }
    public Navigator Navigator { get; } = new();
    public TimeProvider Time { get; }

    /// <summary>Records could not be saved or read. The message is in the interface language.</summary>
    public event Action<string>? RecordsFailed;

    /// <summary>What the exercises of an open question pack use, including its records.</summary>
    public PracticeContext Context(LibraryContent content)
    {
        if (context?.Content != content) context = new PracticeContext(content, new RecordStore(database, content.PackId()), audio, Time);
        return context;
    }

    /// <summary>Opens a question pack that the user chose.</summary>
    /// <returns>A message for the user when the file can't be used.</returns>
    public async Task<string?> OpenPackAsync(string file)
    {
        if (Navigator.Activity is not null) return L.T("Finish the current practice before opening another question pack.");
        var failure = await Library.OpenCustomPackAsync(file);
        // Updates are only offered for the online pack.
        if (Library.CustomPack is not null) Updates.PackInstalled();
        return failure;
    }

    /// <summary>Deletes what was downloaded of the online pack. An exercise needs it, and may have started since the user was asked.</summary>
    public async Task ClearDownloadsAsync()
    {
        if (Navigator.Activity is not null) return;
        await Library.ClearDownloadsAsync();
        // This opens the latest version.
        Updates.PackInstalled();
    }

    public void Dispose()
    {
        Installer.Dispose();
        Updates.Dispose();
        Library.Dispose();
        database.Dispose();
        fetcher.Dispose();
    }
}
