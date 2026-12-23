using CommunityToolkit.Mvvm.ComponentModel;
using IELTSExpert.Core.Format;
using IELTSExpert.Core.Localization;
using IELTSExpert.Core.Settings;
using IELTSExpert.Core.Source;
using IELTSExpert.Core.Update;

namespace IELTSExpert.Core.Library;

public abstract record LibraryPhase
{
    private LibraryPhase() { }

    public sealed record Opening : LibraryPhase;

    /// <summary>Nothing has been chosen yet; only without a built-in pack.</summary>
    public sealed record Choosing : LibraryPhase;
    public sealed record Failed(string Message) : LibraryPhase;
    public sealed record Ready(LibraryContent Content) : LibraryPhase;
}

public abstract record FullDownload
{
    private FullDownload() { }

    public sealed record Idle : FullDownload;
    public sealed record Running(DownloadProgress Progress) : FullDownload;

    /// <param name="Message">Why it stopped; null when the user paused it.</param>
    public sealed record Paused(string? Message) : FullDownload;
}

/// <summary>Decides where the question pack is opened from and handles downloads.</summary>
/// <remarks>
/// The offline edition always uses its built-in pack. In the standard edition the user chooses a file on this computer or the online pack, whose address is part of the app.
/// All members are used on the thread of the interface.
/// </remarks>
public sealed partial class LibraryModel : ObservableObject, IDisposable
{
    /// <summary>Room that has to remain on the disk after downloading everything.</summary>
    private const long SpareSpace = 500L << 20;

    private readonly string? bundled;
    private readonly AppSettings settings;
    private readonly Func<string, long?> freeSpace;
    private CancellationTokenSource? opening;
    /// <summary>The number of the last request to open a pack, and of the one that decides which pack is shown.</summary>
    private int requests, current;
    private CancellationTokenSource? downloading;
    private Task downloadTask = Task.CompletedTask;

    /// <param name="bundled">The question pack of the offline edition.</param>
    /// <param name="online">Null when the app was built without the address of a bucket.</param>
    /// <param name="freeSpace">The free space on the disk of a folder; tests replace it.</param>
    public LibraryModel(string? bundled, PackLibrary? online, AppSettings settings, Func<string, long?>? freeSpace = null)
    {
        this.bundled = bundled;
        this.settings = settings;
        this.freeSpace = freeSpace ?? FreeSpace;
        // Both editions share their settings, so ignore what was chosen in the other one.
        Online = bundled is null ? online : null;
        CustomPack = bundled is null ? settings.CustomPack : null;
        UsesOnlinePack = bundled is null && CustomPack is null && online is not null && settings.UsesOnlinePack;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Content), nameof(IsStreaming), nameof(OnlinePackVersion))]
    public partial LibraryPhase Phase { get; private set; } = new LibraryPhase.Opening();

    [ObservableProperty]
    public partial FullDownload FullDownload { get; private set; } = new FullDownload.Idle();

    /// <summary>Units of the online pack whose content is entirely on this computer.</summary>
    [ObservableProperty]
    public partial IReadOnlySet<string> DownloadedUnits { get; private set; } = new HashSet<string>();

    [ObservableProperty]
    public partial long DownloadedBytes { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStreaming))]
    public partial long MissingBytes { get; private set; }

    /// <summary>Null in the offline edition, and when the app was built without the address of a bucket.</summary>
    public PackLibrary? Online { get; }

    /// <summary>The file chosen by the user; null when using the online pack.</summary>
    [ObservableProperty]
    public partial string? CustomPack { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OnlinePackVersion))]
    public partial bool UsesOnlinePack { get; private set; }

    /// <summary>A new version of the online pack is being prepared. Downloads have to wait until it is open.</summary>
    [ObservableProperty]
    public partial bool IsInstalling { get; private set; }

    public bool CanChoosePack => bundled is null;
    public LibraryContent? Content => (Phase as LibraryPhase.Ready)?.Content;

    /// <summary>The version to compare with the bucket; null unless the online pack is open.</summary>
    public string? OnlinePackVersion => UsesOnlinePack ? Content?.Reader.Manifest.ContentVersion : null;

    /// <summary>True only while reading from the bucket with content still missing.</summary>
    public bool IsStreaming => Content?.Remote is not null && MissingBytes > 0;

    // MARK: Opening

    public async Task OpenAsync()
    {
        var cancellation = Begin(++requests);
        await PauseFullDownloadAsync();
        if (cancellation.IsCancellationRequested) return;
        Close();
        try
        {
            if (bundled is not null) await ShowAsync(await PackReader.OpenAsync(bundled, cancellation), cancellation);
            else if (CustomPack is { } custom)
            {
                // The disk may be on a network that isn't connected, where this takes a long time.
                if (await Task.Run(() => File.Exists(custom), cancellation)) await ShowAsync(await PackReader.OpenAsync(custom, cancellation), cancellation);
                else if (!cancellation.IsCancellationRequested) Phase = new LibraryPhase.Failed(L.T("“%@” was moved or deleted, or its disk is not connected.", Path.GetFileName(custom)));
            }
            else if (Online is not null && UsesOnlinePack) await ShowAsync(await Online.OpenAsync(cancellation), cancellation);
            else Phase = new LibraryPhase.Choosing();
        }
        catch (OperationCanceledException) { }
        catch (PackException error) when (!cancellation.IsCancellationRequested) { Phase = new LibraryPhase.Failed(error.Message); }
        catch (PackException) { }
    }

    /// <returns>A message for the user when the file can't be used; the pack in use stays open then.</returns>
    public async Task<string?> OpenCustomPackAsync(string file)
    {
        if (!CanChoosePack) return L.T("The offline edition always uses its built-in question pack.");
        // A file given on the command line is relative to a folder that is another one at the next start.
        file = Path.GetFullPath(file);
        var request = ++requests;
        LibraryContent content;
        try
        {
            // This reads the catalog too, which may be damaged. The pack in use is not affected.
            content = await LibraryContent.OpenAsync(await PackReader.OpenAsync(file));
        }
        catch (PackException error)
        {
            return request >= current ? L.T("Can’t open “%@”: %@", Path.GetFileName(file), error.Message) : null;
        }
        // Another pack was chosen while this one was opening.
        if (request < current)
        {
            content.Dispose();
            return null;
        }
        var cancellation = Begin(request);
        await PauseFullDownloadAsync();
        if (cancellation.IsCancellationRequested)
        {
            content.Dispose();
            return null;
        }
        CustomPack = settings.CustomPack = file;
        UsesOnlinePack = settings.UsesOnlinePack = false;
        Show(content);
        return null;
    }

    public async Task OpenOnlinePackAsync()
    {
        if (Online is null) return;
        CustomPack = settings.CustomPack = null;
        UsesOnlinePack = settings.UsesOnlinePack = true;
        await OpenAsync();
    }

    /// <summary>Changes to a new version of the online pack. The version in use stays open meanwhile, and also if this fails. Choosing another pack cancels it.</summary>
    /// <returns>Whether the new version is in use now.</returns>
    /// <exception cref="PackException">The new version can't be installed.</exception>
    public async Task<bool> InstallAsync(PackRelease release)
    {
        if (Online is null || IsInstalling) return false;
        var cancellation = Begin(++requests);
        var wasDownloading = downloading is not null;
        IsInstalling = true;
        try
        {
            await PauseFullDownloadAsync();
            await ShowAsync(await Online.InstallAsync(release, cancellation), cancellation);
            // The files of the old version could not be deleted while they were open.
            Online.RemoveUnused();
            return !cancellation.IsCancellationRequested;
        }
        catch (OperationCanceledException) { return false; }
        catch (PackException) when (cancellation.IsCancellationRequested) { return false; }
        finally
        {
            IsInstalling = false;
            if (wasDownloading) StartFullDownload();
        }
    }

    /// <summary>Only the latest request may change the pack, so this cancels the one before.</summary>
    private CancellationToken Begin(int request)
    {
        current = request;
        opening?.Cancel();
        opening = new CancellationTokenSource();
        return opening.Token;
    }

    private async Task ShowAsync(PackReader reader, CancellationToken cancellation)
    {
        var content = await LibraryContent.OpenAsync(reader, cancellation);
        if (cancellation.IsCancellationRequested) content.Dispose();
        else Show(content);
    }

    private void Show(LibraryContent content)
    {
        var previous = Content;
        // The views for the new pack are created at once, and need to know what is already on this computer.
        ReadDownloads(content);
        Phase = new LibraryPhase.Ready(content);
        previous?.Dispose();
        FullDownload = new FullDownload.Idle();
    }

    private void Close()
    {
        var previous = Content;
        Phase = new LibraryPhase.Opening();
        previous?.Dispose();
    }

    // MARK: Downloading

    /// <summary>Fetches the content of the online pack first; returns immediately for a pack on this computer.</summary>
    /// <exception cref="PackException">The content can't be downloaded.</exception>
    public async Task PrepareAsync(IEnumerable<string> paths, IProgress<DownloadProgress>? progress = null, CancellationToken cancellation = default)
    {
        if (Content?.Remote is not { } remote) return;
        await remote.PrepareAsync(paths, progress is null ? null : progress.Report, cancellation);
        ReadDownloads(Content);
    }

    /// <summary>Downloads the rest of the pack in the background.</summary>
    public void StartFullDownload()
    {
        if (Content?.Remote is not { } remote || downloading is not null || IsInstalling) return;
        if (freeSpace(Online!.Directory) is { } free && free < MissingBytes + SpareSpace)
        {
            FullDownload = new FullDownload.Paused(L.T("Not enough disk space: %@ left to download, %@ available.", Labels.FileSize(MissingBytes), Labels.FileSize(free)));
            return;
        }
        FullDownload = new FullDownload.Running(new DownloadProgress(0, MissingBytes));
        downloading = new CancellationTokenSource();
        downloadTask = DownloadAsync(remote, downloading.Token);
    }

    public void PauseFullDownload() => downloading?.Cancel();

    /// <summary>Deletes everything that was downloaded and opens the online pack again.</summary>
    public async Task ClearDownloadsAsync()
    {
        if (Online is null || IsInstalling) return;
        var cancellation = Begin(++requests);
        await PauseFullDownloadAsync();
        if (cancellation.IsCancellationRequested) return;
        Close();
        Online.Clear();
        await OpenAsync();
    }

    public void Dispose()
    {
        opening?.Cancel();
        PauseFullDownload();
        Close();
    }

    private async Task PauseFullDownloadAsync()
    {
        PauseFullDownload();
        await downloadTask;
    }

    private async Task DownloadAsync(RemotePackSource remote, CancellationToken cancellation)
    {
        // Reports arrive on this thread, possibly after the end of the download and in another order.
        var progress = new Progress<DownloadProgress>(value =>
        {
            if (FullDownload is FullDownload.Running { Progress: var shown } && value.Received > shown.Received) FullDownload = new FullDownload.Running(value);
        });
        FullDownload result;
        try
        {
            await remote.DownloadAllAsync(((IProgress<DownloadProgress>)progress).Report, cancellation);
            result = new FullDownload.Idle();
        }
        catch (OperationCanceledException) { result = new FullDownload.Paused(null); }
        catch (PackException error) { result = new FullDownload.Paused(error.Message); }
        FullDownload = result;
        downloading = null;
        ReadDownloads(Content);
    }

    private void ReadDownloads(LibraryContent? content)
    {
        if (content is not { Remote: { } remote })
        {
            DownloadedUnits = new HashSet<string>();
            DownloadedBytes = 0;
            MissingBytes = 0;
            return;
        }
        DownloadedUnits = remote.Available(content.Catalog.Exams.Select(exam => KeyValuePair.Create(exam.Id, content.Paths(exam.Id))));
        DownloadedBytes = remote.DownloadedBytes;
        MissingBytes = remote.MissingBytes;
    }

    private static long? FreeSpace(string directory)
    {
        try { return Path.GetPathRoot(Path.GetFullPath(directory)) is { Length: > 0 } root ? new DriveInfo(root).AvailableFreeSpace : null; }
        // A folder on the network has no drive.
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }
}
