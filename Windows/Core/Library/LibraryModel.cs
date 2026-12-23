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
    [NotifyPropertyChangedFor(nameof(Content), nameof(IsStreaming))]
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

    /// <summary>A message for the user; set it to null once it was shown.</summary>
    [ObservableProperty]
    public partial string? Alert { get; set; }

    /// <summary>Null in the offline edition, and when the app was built without the address of a bucket.</summary>
    public PackLibrary? Online { get; }

    /// <summary>The file chosen by the user; null when using the online pack.</summary>
    public string? CustomPack { get; private set; }
    public bool UsesOnlinePack { get; private set; }
    public bool CanChoosePack => bundled is null;
    public LibraryContent? Content => (Phase as LibraryPhase.Ready)?.Content;

    /// <summary>The version to compare with the bucket; null unless the online pack is open.</summary>
    public string? OnlinePackVersion => UsesOnlinePack ? Content?.Reader.Manifest.ContentVersion : null;

    /// <summary>True only while reading from the bucket with content still missing.</summary>
    public bool IsStreaming => Content?.Remote is not null && MissingBytes > 0;

    // MARK: Opening

    public async Task OpenAsync()
    {
        await PauseFullDownloadAsync();
        Close();
        try
        {
            if (bundled is not null) await ShowAsync(await PackReader.OpenAsync(bundled));
            else if (CustomPack is { } custom)
            {
                if (File.Exists(custom)) await ShowAsync(await PackReader.OpenAsync(custom));
                else Phase = new LibraryPhase.Failed(L.T("“%@” was moved or deleted, or its disk is not connected.", Path.GetFileName(custom)));
            }
            else if (Online is not null && UsesOnlinePack) await ShowAsync(await Online.OpenAsync());
            else Phase = new LibraryPhase.Choosing();
        }
        catch (PackException error) { Phase = new LibraryPhase.Failed(error.Message); }
    }

    public async Task OpenCustomPackAsync(string file)
    {
        if (!CanChoosePack)
        {
            Alert = L.T("The offline edition always uses its built-in question pack.");
            return;
        }
        PackReader? reader = null;
        try
        {
            reader = await PackReader.OpenAsync(file);
            // Its catalog may be damaged too, so read it before the pack in use is closed.
            await reader.CatalogAsync();
            await PauseFullDownloadAsync();
            await ShowAsync(reader);
        }
        catch (PackException error)
        {
            reader?.Dispose();
            // The pack in use is not affected.
            Alert = L.T("Can’t open “%@”: %@", Path.GetFileName(file), error.Message);
            return;
        }
        CustomPack = file;
        UsesOnlinePack = false;
        settings.CustomPack = file;
        settings.UsesOnlinePack = false;
    }

    public async Task OpenOnlinePackAsync()
    {
        if (Online is null) return;
        CustomPack = null;
        UsesOnlinePack = true;
        settings.CustomPack = null;
        settings.UsesOnlinePack = true;
        await OpenAsync();
    }

    /// <summary>Changes to a new version of the online pack. The version in use stays open if this fails.</summary>
    /// <exception cref="PackException">The new version can't be installed.</exception>
    public async Task InstallAsync(PackRelease release)
    {
        if (Online is null) return;
        await PauseFullDownloadAsync();
        await ShowAsync(await Online.InstallAsync(release));
        // The files of the old version could not be deleted while they were open.
        Online.RemoveUnused();
    }

    private async Task ShowAsync(PackReader reader)
    {
        var content = await LibraryContent.OpenAsync(reader);
        var previous = Content;
        Phase = new LibraryPhase.Ready(content);
        previous?.Dispose();
        FullDownload = new FullDownload.Idle();
        RefreshDownloads();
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
        RefreshDownloads();
    }

    /// <summary>Downloads the rest of the pack in the background.</summary>
    public void StartFullDownload()
    {
        if (Content?.Remote is not { } remote || downloading is not null) return;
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
        if (Online is null) return;
        await PauseFullDownloadAsync();
        Close();
        Online.Clear();
        await OpenAsync();
    }

    public void Dispose()
    {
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
        RefreshDownloads();
    }

    private void RefreshDownloads()
    {
        if (Content is not { Remote: { } remote } content)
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
