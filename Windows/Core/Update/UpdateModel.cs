using CommunityToolkit.Mvvm.ComponentModel;
using IELTSExpert.Core.Format;
using IELTSExpert.Core.Localization;
using IELTSExpert.Core.Model;
using IELTSExpert.Core.Settings;
using IELTSExpert.Core.Source;

namespace IELTSExpert.Core.Update;

/// <param name="Installer">The same installer updates both editions; the offline edition keeps its question pack.</param>
public sealed record AppUpdate(string Version, string Notes, Uri Installer);

/// <param name="RequiresAppUpdate">The new pack needs a newer app, which has to be updated first.</param>
public sealed record PackUpdate(PackRelease Release, bool RequiresAppUpdate);

public sealed record UpdateConfiguration(string AppVersion, string? Repository, Uri? ReleaseEndpoint);

/// <summary>Checks GitHub for new versions of the app, and the bucket for new versions of the online pack.</summary>
public sealed partial class UpdateModel(UpdateConfiguration configuration, PackLibrary? packs, IHttpFetcher fetcher, AppSettings settings, TimeProvider? time = null) : ObservableObject
{
    private static readonly TimeSpan Interval = TimeSpan.FromDays(1);

    private readonly TimeProvider time = time ?? TimeProvider.System;

    [ObservableProperty]
    public partial AppUpdate? AppUpdate { get; private set; }

    [ObservableProperty]
    public partial PackUpdate? PackUpdate { get; private set; }

    [ObservableProperty]
    public partial bool IsChecking { get; private set; }

    /// <summary>Checks once at launch and then every 24 hours, until cancelled. Failures don't bother the user.</summary>
    /// <param name="installedPack">The version of the online pack in use; null when another pack is open.</param>
    public async Task RunAutomaticChecksAsync(Func<string?> installedPack, CancellationToken cancellation)
    {
        try
        {
            while (true)
            {
                if (settings.ChecksForUpdates) await CheckAsync(installedPack, includesSkipped: false, cancellation);
                await Task.Delay(Interval, time, cancellation);
            }
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>Returns why the check failed; null when it worked. The results are in <see cref="AppUpdate"/> and <see cref="PackUpdate"/>.</summary>
    /// <remarks>Does nothing while <see cref="IsChecking"/>, so disable the command then.</remarks>
    public Task<string?> CheckManuallyAsync(Func<string?> installedPack, CancellationToken cancellation = default) => CheckAsync(installedPack, includesSkipped: true, cancellation);

    /// <summary>Doesn't offer this version again, except when the user checks.</summary>
    public void Skip(AppUpdate update)
    {
        settings.SkippedVersion = update.Version;
        AppUpdate = null;
    }

    public void PackInstalled() => PackUpdate = null;

    private async Task<string?> CheckAsync(Func<string?> installedPack, bool includesSkipped, CancellationToken cancellation)
    {
        if (IsChecking) return null;
        IsChecking = true;
        try
        {
            var installed = installedPack();
            // The two checks are independent: if one fails, the result of the other still counts.
            string? failure = null;
            try
            {
                var update = await FindAppUpdateAsync(cancellation);
                AppUpdate = !includesSkipped && update?.Version == settings.SkippedVersion ? null : update;
            }
            catch (Exception error) when (error is PackException or UpdateException) { failure = error.Message; }
            try
            {
                var update = await FindPackUpdateAsync(installed, cancellation);
                // The user may have changed to another pack in the meantime.
                PackUpdate = installedPack() == installed ? update : null;
            }
            catch (PackException error) { failure ??= error.Message; }
            return failure;
        }
        finally { IsChecking = false; }
    }

    private async Task<AppUpdate?> FindAppUpdateAsync(CancellationToken cancellation)
    {
        if (configuration is not { Repository: { } repository, ReleaseEndpoint: { } endpoint }) return null;
        byte[] data;
        try { data = await fetcher.FetchAsync(endpoint, 1 << 20, cancellation); }
        // The repository has no published release yet.
        catch (PackException error) when (error is { Kind: PackErrorKind.Http, Status: 404 }) { return null; }
        catch (PackException error) when (error is { Kind: PackErrorKind.Http, Status: 403 or 429 }) { throw new UpdateException(L.T("GitHub is limiting requests right now. Try again later.")); }
        var release = CoreJson.Read<AppRelease>(data) ?? throw new UpdateException(L.T("GitHub returned an unexpected response."));
        if (!release.IsNewer(configuration.AppVersion) || SemanticVersion.Parse(release.Tag) is not { } version) return null;
        var installer = release.Installer(repository) ?? throw new UpdateException(L.T("Version %@ is available, but no matching installer was found.", version));
        return new AppUpdate(version.ToString(), release.Changes, installer);
    }

    private async Task<PackUpdate?> FindPackUpdateAsync(string? installed, CancellationToken cancellation)
    {
        if (packs is null || installed is null) return null;
        var release = await packs.LatestReleaseAsync(cancellation);
        return release.IsNewer(installed) ? new PackUpdate(release, !release.Supports(configuration.AppVersion)) : null;
    }

    private sealed class UpdateException(string message) : Exception(message);
}
