namespace IELTSExpert.Core;

/// <summary>Checks GitHub for new versions of the app, and the bucket for new versions of the online pack.</summary>
public sealed class UpdateModel : CoreMirror<CoreUpdateModel, UpdateState>, IDisposable
{
    private readonly SyncGroup group;
    private readonly AppConfiguration configuration;
    private readonly HttpFetcher fetcher;

    /// <param name="library">Knows the version of the online pack.</param>
    public UpdateModel(AppConfiguration configuration, AppSettings settings, HttpFetcher fetcher, LibraryModel library)
        : base(library.Group, new CoreUpdateModel(configuration, library.Core, fetcher, settings.ForLibrary(library.Group.Thread), new LibraryNotices(library.Group)), core => core.Revision(), core => core.State())
    {
        group = library.Group;
        this.configuration = configuration;
        this.fetcher = fetcher;
    }

    public AppUpdate? AppUpdate => State.AppUpdate;
    public PackUpdate? PackUpdate => State.PackUpdate;
    public bool IsChecking => State.IsChecking;

    /// <summary>Checks now and then every 24 hours, unless the user has turned it off. Call this once the question pack is open, because its version is only known then.</summary>
    public void StartAutomaticChecks() => Call(core => core.StartAutomaticChecks());

    public void StopAutomaticChecks() => Call(core => core.StopAutomaticChecks());

    /// <summary>Checks because the user asked for it, and also finds a version that was skipped before. Disable the command while <see cref="IsChecking"/>.</summary>
    public async Task<UpdateCheck> CheckAsync()
    {
        var check = Ask(core => core.Check(), Task.FromResult<UpdateCheck>(new UpdateCheck.UpToDate()));
        group.Sync();
        var result = await check;
        group.Sync();
        return result;
    }

    /// <summary>Downloads the selected version and holds the verified installer open until disposed.</summary>
    public Task<WindowsInstaller> DownloadInstallerAsync(AppUpdate update, IProgress<DownloadProgress> progress, CancellationToken cancellation) =>
        Cancelling.RunAsync(stop => CoreMethods.DownloadWindowsInstaller(configuration, update, fetcher, new ProgressNotices(progress, group.Thread), stop), cancellation);

    /// <summary>Doesn't offer this version again, except when the user checks.</summary>
    public void Skip(AppUpdate update) => Call(core => core.Skip(update.Version));

    /// <summary>The new version is in use now, or the user has chosen another pack. Updates are only offered for the online pack.</summary>
    public void PackInstalled() => Call(core => core.PackInstalled());

    /// <summary>Dispose of it before the library.</summary>
    public void Dispose() => Close(core => core.StopAutomaticChecks());
}
