using IELTSExpert.Core.Format;
using IELTSExpert.Core.Model;
using IELTSExpert.Core.Update;

namespace IELTSExpert.Core.Source;

/// <summary>Manages the online pack: which version to open, checking for updates, and removing old caches.</summary>
public sealed class PackLibrary(Uri folder, string directory, string appVersion, IHttpFetcher fetcher)
{
    private const string ActiveFile = "active.json";

    public string Directory => directory;

    /// <summary>Null before the first use.</summary>
    /// <exception cref="PackException">The file can't be read now.</exception>
    public PackRelease? ActiveRelease()
    {
        try { return CoreJson.Read<PackRelease>(Files.Retry(() => File.ReadAllBytes(Path.Combine(directory, ActiveFile)))); }
        catch (Exception error) when (Files.IsMissing(error)) { return null; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw PackException.IO(error); }
    }

    public async Task<PackRelease> LatestReleaseAsync(CancellationToken cancellation = default)
    {
        var data = await fetcher.FetchAsync(folder.Append(PackRelease.FileName), 64 << 10, cancellation).ConfigureAwait(false);
        var release = CoreJson.Read<PackRelease>(data) ?? throw PackException.Corrupted($"can’t parse {PackRelease.FileName}");
        release.AddressIn(folder);
        return release;
    }

    /// <summary>Needs no network when there is a cache; the first use opens the latest version.</summary>
    public async Task<PackReader> OpenAsync(CancellationToken cancellation = default) =>
        ActiveRelease() is { } active ? await OpenAsync(active, cancellation).ConfigureAwait(false) : await InstallAsync(await LatestReleaseAsync(cancellation).ConfigureAwait(false), cancellation).ConfigureAwait(false);

    /// <summary>
    /// Switches to a new version, copying unchanged content from the old cache. The old version stays usable if this fails or is cancelled.
    /// Dispose readers of the old version afterwards; <see cref="RemoveUnused"/> can delete their files only then.
    /// </summary>
    public async Task<PackReader> InstallAsync(PackRelease release, CancellationToken cancellation = default)
    {
        if (!release.Supports(appVersion)) throw PackException.AppUpdateRequired(release.MinimumAppVersion);
        var previous = ActiveRelease();
        var reader = await OpenAsync(release, cancellation).ConfigureAwait(false);
        try
        {
            // This version of the app may not understand the new catalog. The pack can't be opened then, so keep the old one.
            await reader.CatalogAsync(cancellation).ConfigureAwait(false);
            if (previous is not null && previous.File != release.File && reader.Source is RemotePackSource remote)
            {
                using var old = LocalCache.Open(directory, previous.File);
                if (old is not null) await remote.ReuseAsync(old, cancellation).ConfigureAwait(false);
            }
            cancellation.ThrowIfCancellationRequested();
            Files.WriteAtomically(Path.Combine(directory, ActiveFile), CoreJson.Write(release));
        }
        catch
        {
            reader.Dispose();
            throw;
        }
        RemoveUnused();
        return reader;
    }

    /// <summary>Deletes everything that was downloaded.</summary>
    public void Clear()
    {
        Remove(except: null);
        Files.TryDelete(Path.Combine(directory, ActiveFile));
    }

    /// <summary>Deletes the files of older versions.</summary>
    public void RemoveUnused()
    {
        try
        {
            if (ActiveRelease() is { } active) Remove(active.File);
        }
        // They are deleted after the next update.
        catch (PackException) { }
    }

    private async Task<PackReader> OpenAsync(PackRelease release, CancellationToken cancellation)
    {
        var address = release.AddressIn(folder);
        var complete = Path.Combine(directory, release.File);
        if (File.Exists(complete)) return await PackReader.OpenAsync(complete, cancellation).ConfigureAwait(false);
        return await PackReader.OpenAsync(await RemotePackSource.OpenAsync(address, directory, fetcher, cancellation: cancellation).ConfigureAwait(false), cancellation).ConfigureAwait(false);
    }

    private void Remove(string? except)
    {
        if (!System.IO.Directory.Exists(directory)) return;
        foreach (var path in System.IO.Directory.EnumerateFiles(directory, "*.ieltspack*").ToList())
        {
            var name = Path.GetFileName(path);
            if (except is null || name != except && name != except + LocalCache.PartialSuffix && name != except + LocalCache.LedgerSuffix) Files.TryDelete(path);
        }
    }
}
