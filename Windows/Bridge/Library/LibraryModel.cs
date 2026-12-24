namespace IELTSExpert.Core;

/// <summary>Decides where the question pack is opened from and handles downloads.</summary>
/// <remarks>The offline edition always uses its built-in pack. In the standard edition the user chooses a file on this computer or the online pack.</remarks>
public sealed class LibraryModel : CoreMirror<CoreLibraryModel, LibraryState>, IDisposable
{
    private ulong contentRevision;

    /// <param name="settings">Keeps which pack the user has chosen.</param>
    /// <param name="fetcher">The connection to the Internet. One is enough for the app.</param>
    public LibraryModel(AppConfiguration configuration, AppSettings settings, HttpFetcher fetcher) : this(configuration, settings, fetcher, new SyncGroup(InterfaceThread.Current)) { }

    private LibraryModel(AppConfiguration configuration, AppSettings settings, HttpFetcher fetcher, SyncGroup group)
        : base(group, new CoreLibraryModel(configuration, fetcher, settings.ForLibrary(group.Thread), new SystemDisk(), new LibraryNotices(group)), core => core.Revision(), core => core.State())
    {
        Group = group;
        CanChoosePack = Core.CanChoosePack();
        HasOnlinePack = Core.HasOnlinePack();
    }

    /// <summary>The library and what looks for updates of its pack.</summary>
    internal SyncGroup Group { get; }

    /// <summary>For the only <see cref="HttpFetcher"/> of the app.</summary>
    public static HttpFetcher CreateFetcher() => new(BuildInfo.Version, new SystemProxies());

    /// <summary>The offline edition has its own pack.</summary>
    public bool CanChoosePack { get; }

    /// <summary>Whether this app was built with the address of an online pack.</summary>
    public bool HasOnlinePack { get; }

    public LibraryPhase Phase => State.Phase;

    /// <summary>The open question pack; the same object until another one is opened.</summary>
    public LibraryContent? Content { get; private set; }
    public FullDownload FullDownload => State.FullDownload;
    public long DownloadedBytes => (long)State.DownloadedBytes;
    public long MissingBytes => (long)State.MissingBytes;

    /// <summary>True only while reading from the bucket with content still missing.</summary>
    public bool IsStreaming => State.IsStreaming;

    /// <summary>The file chosen by the user; null when using the online pack.</summary>
    public string? CustomPack => State.CustomPack;
    public bool UsesOnlinePack => State.UsesOnlinePack;

    /// <summary>The version to compare with the bucket; null unless the online pack is open.</summary>
    public string? OnlinePackVersion => State.OnlinePackVersion;

    /// <summary>A new version of the online pack is being prepared. Downloads have to wait until it is open.</summary>
    public bool IsInstalling => State.IsInstalling;

    /// <summary>Changes when other units are entirely on this computer.</summary>
    public ulong DownloadsRevision => State.DownloadsRevision;

    /// <summary>Opens what the user has chosen, for the first time or again.</summary>
    public Task OpenAsync() => WaitAsync(core => core.Open());

    /// <summary>Returns a message for the user when the file can't be used; the pack in use stays open then.</summary>
    public async Task<string?> OpenCustomPackAsync(string file)
    {
        string? failure = null;
        await WaitAsync(async core => failure = await core.OpenCustomPack(file));
        return failure;
    }

    public Task OpenOnlinePackAsync() => WaitAsync(core => core.OpenOnlinePack());

    /// <summary>Switches to a new version of the online pack. Returns whether it is in use now.</summary>
    /// <exception cref="PackException">The version in use stays open.</exception>
    public async Task<bool> InstallAsync(PackRelease release)
    {
        var isInUse = false;
        await WaitAsync(async core => isInUse = await core.Install(release));
        return isInUse;
    }

    /// <summary>Fetches the content of the online pack first; returns immediately for a pack on this computer.</summary>
    /// <param name="progress">Hears about it on the thread of the interface.</param>
    /// <exception cref="PackException">Something couldn't be downloaded.</exception>
    public Task PrepareAsync(IEnumerable<string> paths, IProgress<DownloadProgress>? progress = null, CancellationToken cancellation = default)
    {
        var observer = progress is null ? null : new ProgressNotices(progress, Group.Thread);
        return WaitAsync(core => Cancelling.RunAsync(
            async stop =>
            {
                await core.Prepare([.. paths], observer, stop);
                return true;
            },
            cancellation));
    }

    public void StartFullDownload() => Call(core => core.StartFullDownload());

    public void PauseFullDownload() => Call(core => core.PauseFullDownload());

    /// <summary>Deletes what was downloaded and opens the latest version. Records are kept.</summary>
    public Task ClearDownloadsAsync() => WaitAsync(core => core.ClearDownloads());

    /// <summary>The units of a section with their records, as they are now.</summary>
    public LibraryList List(SidebarSection section, PracticeContext context) =>
        new(context.Store.Call(records => Ask(core => core.Rows(section, context.Content, records), null)) ?? throw new ObjectDisposedException(nameof(LibraryModel)));

    /// <summary>Stops everything and closes the pack. Call it when the app closes.</summary>
    public void Dispose() => Close(core => core.Close());

    private protected override string PropertyOf(string part) => part == nameof(LibraryState.ContentRevision) ? nameof(Content) : part;

    private protected override void OnRead(CoreLibraryModel core)
    {
        if (State.ContentRevision == contentRevision) return;
        contentRevision = State.ContentRevision;
        Content = core.Content();
    }

    private async Task WaitAsync(Func<CoreLibraryModel, Task> call)
    {
        try { await Ask(call, Task.CompletedTask); }
        finally { Group.Sync(); }
    }
}
