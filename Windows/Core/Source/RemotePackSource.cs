using IELTSExpert.Core.Format;

namespace IELTSExpert.Core.Source;

public readonly record struct DownloadProgress(long Received, long Total)
{
    public double Fraction => Total == 0 ? 1 : Math.Min(1, (double)Received / Total);
}

/// <summary>Reads from the bucket on demand. Downloaded entries go into a sparse file as large as the pack, which becomes a complete pack once everything is there.</summary>
public sealed class RemotePackSource : IPackSource
{
    private const long ChunkSize = 8 << 20;
    private const int ParallelDownloads = 3;

    private readonly string path;
    private readonly IHttpFetcher fetcher;
    private readonly TimeSpan retryDelay;
    private readonly PackHeader header;
    private readonly PackIndex index;
    private readonly PackFile file;
    private readonly PackFile? ledger;

    /// <summary>Guards <see cref="present"/> and writing the ledger, because several downloads finish at the same time.</summary>
    private readonly Lock guard = new();
    private readonly bool[] present;
    private bool isDisposed;

    private RemotePackSource(Uri address, string path, IHttpFetcher fetcher, TimeSpan retryDelay, PackHeader header, PackIndex index, PackFile file, PackFile? ledger, bool[] present)
    {
        Address = address;
        this.path = path;
        this.fetcher = fetcher;
        this.retryDelay = retryDelay;
        this.header = header;
        this.index = index;
        this.file = file;
        this.ledger = ledger;
        this.present = present;
    }

    public Uri Address { get; }
    public long Length => header.FileLength;

    /// <summary>Opens without the network when there is a cache; otherwise downloads the header and tail.</summary>
    public static async Task<RemotePackSource> OpenAsync(Uri address, string directory, IHttpFetcher fetcher, TimeSpan? retryDelay = null, CancellationToken cancellation = default)
    {
        var delay = retryDelay ?? TimeSpan.FromMilliseconds(500);
        var name = address.Segments[^1];
        var path = Path.Combine(directory, name);
        if (LocalCache.Open(directory, name) is { } cache) return new RemotePackSource(address, path, fetcher, delay, cache.Header, cache.Index, cache.File, cache.Ledger, cache.Present);

        var head = await RetryAsync(delay, () => fetcher.FetchAsync(address, 0, PackHeader.Size, null, null, cancellation), cancellation).ConfigureAwait(false);
        var header = PackHeader.Parse(head);
        var tailLength = checked((int)(header.FileLength - header.TailOffset));
        var tail = await RetryAsync(delay, () => fetcher.FetchAsync(address, header.TailOffset, tailLength, header.FileLength, null, cancellation), cancellation).ConfigureAwait(false);
        var index = PackIndex.Parse(tail.AsSpan(tailLength - (int)header.IndexLength), header);
        var present = index.Entries.Select(entry => entry.Offset >= header.TailOffset).ToArray();

        PackFile? file = null, ledger = null;
        try
        {
            CreateDirectory(directory);
            file = new PackFile(path + LocalCache.PartialSuffix, FileMode.Create, FileAccess.ReadWrite);
            file.Reserve(header.FileLength);
            file.Write(head, 0);
            file.Write(tail, header.TailOffset);
            ledger = new PackFile(path + LocalCache.LedgerSuffix, FileMode.Create, FileAccess.ReadWrite);
            ledger.Write([.. head, .. present.Select(value => value ? (byte)1 : (byte)0)], 0);
            return new RemotePackSource(address, path, fetcher, delay, header, index, file, ledger, present);
        }
        catch
        {
            file?.Dispose();
            ledger?.Dispose();
            throw;
        }
    }

    // MARK: Reading

    public async Task<byte[]> ReadAsync(long offset, int count, CancellationToken cancellation = default)
    {
        if (offset + count > PackHeader.Size && offset < header.TailOffset) return await fetcher.FetchAsync(Address, offset, count, header.FileLength, null, cancellation).ConfigureAwait(false);
        if (offset + count > header.FileLength) throw PackException.Corrupted("the data is truncated");
        return await Task.Run(() => file.Read(offset, count), cancellation).ConfigureAwait(false);
    }

    public async Task<byte[]> LoadAsync(PackEntry entry, CancellationToken cancellation = default)
    {
        var position = index.PositionOf(entry.Path) ?? throw PackException.EntryNotFound(entry.Path);
        var length = checked((int)entry.Length);
        if (IsPresent(position))
        {
            // A power failure may save the ledger before the data; an entry with a wrong CRC counts as not downloaded.
            try { return await Task.Run(() => entry.Verified(file.Read(entry.Offset, length)), cancellation).ConfigureAwait(false); }
            catch (PackException) { Mark(position, false); }
        }
        await DownloadAsync(new Chunk([position], entry.Offset, entry.End), null, cancellation).ConfigureAwait(false);
        return await Task.Run(() => file.Read(entry.Offset, length), cancellation).ConfigureAwait(false);
    }

    // MARK: Downloading

    public long DownloadedBytes => Sum(isPresent: true);
    public long MissingBytes => Sum(isPresent: false);

    public bool IsAvailable(IEnumerable<string> paths)
    {
        lock (guard) return paths.All(path => index.PositionOf(path) is { } position && present[position]);
    }

    /// <summary>Checks several groups of paths at once and returns those fully downloaded, for the library list.</summary>
    public IReadOnlySet<string> Available(IEnumerable<KeyValuePair<string, IReadOnlyList<string>>> groups) => groups.Where(group => IsAvailable(group.Value)).Select(group => group.Key).ToHashSet(StringComparer.Ordinal);

    /// <summary>Downloads the given entries in advance, such as the JSON and audio of a unit.</summary>
    public Task PrepareAsync(IEnumerable<string> paths, Action<DownloadProgress>? progress = null, CancellationToken cancellation = default) =>
        DownloadAsync([.. paths.Select(path => index.PositionOf(path) ?? throw PackException.EntryNotFound(path))], progress, cancellation);

    /// <summary>Downloads everything else. Cancelling pauses it; calling again resumes.</summary>
    public Task DownloadAllAsync(Action<DownloadProgress>? progress = null, CancellationToken cancellation = default) => DownloadAsync([.. Enumerable.Range(0, present.Length)], progress, cancellation);

    /// <summary>Copies unchanged entries from the cache of an older version.</summary>
    internal async Task ReuseAsync(LocalCache old, CancellationToken cancellation)
    {
        await Task.Run(() =>
        {
            for (var position = 0; position < index.Entries.Count; position++)
            {
                cancellation.ThrowIfCancellationRequested();
                var entry = index.Entries[position];
                if (IsPresent(position) || old.Index.PositionOf(entry.Path) is not { } other || !old.Present[other]) continue;
                var candidate = old.Index.Entries[other];
                if (candidate.Crc != entry.Crc || candidate.Length != entry.Length) continue;
                byte[] data;
                try { data = entry.Verified(old.File.Read(candidate.Offset, checked((int)candidate.Length))); }
                catch (PackException) { continue; }
                Store(data, position);
            }
        }, cancellation).ConfigureAwait(false);
        PromoteIfComplete();
    }

    /// <summary>Closes the files. Downloads that are still running fail quietly afterwards.</summary>
    public void Dispose()
    {
        lock (guard) isDisposed = true;
        file.Dispose();
        ledger?.Dispose();
    }

    private readonly record struct Chunk(IReadOnlyList<int> Positions, long Start, long End);

    /// <summary>Neighbouring small files are merged into one request.</summary>
    private List<Chunk> Chunks(IEnumerable<int> positions)
    {
        var result = new List<Chunk>();
        foreach (var position in positions.OrderBy(position => index.Entries[position].Offset))
        {
            var entry = index.Entries[position];
            if (result.Count > 0 && result[^1] is var last && entry.Offset - last.End < 16 && entry.End - last.Start <= ChunkSize) result[^1] = new Chunk([.. last.Positions, position], last.Start, entry.End);
            else result.Add(new Chunk([position], entry.Offset, entry.End));
        }
        return result;
    }

    private async Task DownloadAsync(IReadOnlyList<int> positions, Action<DownloadProgress>? progress, CancellationToken cancellation)
    {
        var chunks = Chunks(positions.Distinct().Where(position => !IsPresent(position)));
        var meter = new Meter(chunks.Sum(chunk => chunk.End - chunk.Start), progress);
        meter.Start();
        await Parallel.ForEachAsync(chunks, new ParallelOptions { MaxDegreeOfParallelism = ParallelDownloads, CancellationToken = cancellation }, async (chunk, token) =>
            await DownloadAsync(chunk, meter, token).ConfigureAwait(false)).ConfigureAwait(false);
    }

    private async Task DownloadAsync(Chunk chunk, Meter? meter, CancellationToken cancellation)
    {
        var length = checked((int)(chunk.End - chunk.Start));
        if (chunk.Positions.All(IsPresent))
        {
            meter?.Update(chunk.Start, length);
            return;
        }
        var pieces = await RetryAsync(retryDelay, async () =>
        {
            var data = await fetcher.FetchAsync(Address, chunk.Start, length, header.FileLength, bytes => meter?.Update(chunk.Start, bytes), cancellation).ConfigureAwait(false);
            return chunk.Positions.Select(position => index.Entries[position]).Select(entry => entry.Verified(data[(int)(entry.Offset - chunk.Start)..(int)(entry.End - chunk.Start)])).ToList();
        }, cancellation).ConfigureAwait(false);
        foreach (var (position, piece) in chunk.Positions.Zip(pieces)) Store(piece, position);
        PromoteIfComplete();
    }

    private void Store(byte[] data, int position)
    {
        lock (guard)
        {
            if (isDisposed) throw new OperationCanceledException();
            file.Write(data, index.Entries[position].Offset);
            Mark(position, true);
        }
    }

    private void Mark(int position, bool value)
    {
        lock (guard)
        {
            ledger?.Write([value ? (byte)1 : (byte)0], PackHeader.Size + position);
            present[position] = value;
        }
    }

    private bool IsPresent(int position)
    {
        lock (guard) return present[position];
    }

    private long Sum(bool isPresent)
    {
        lock (guard) return index.Entries.Zip(present).Where(item => item.Second == isPresent).Sum(item => item.First.Length);
    }

    /// <summary>Gives the finished file its final name. It stays open and readable. With concurrent downloads several tasks can get here.</summary>
    private void PromoteIfComplete()
    {
        lock (guard)
        {
            if (!present.All(value => value) || !File.Exists(path + LocalCache.PartialSuffix)) return;
            Files.Move(path + LocalCache.PartialSuffix, path);
            Files.TryDelete(path + LocalCache.LedgerSuffix);
        }
    }

    private static void CreateDirectory(string directory)
    {
        try { Directory.CreateDirectory(directory); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw PackException.IO(error); }
    }

    /// <summary>Retries brief network problems and corrupted transfers up to three times.</summary>
    private static async Task<T> RetryAsync<T>(TimeSpan delay, Func<Task<T>> operation, CancellationToken cancellation)
    {
        for (var attempt = 0; ; attempt++)
        {
            try { return await operation().ConfigureAwait(false); }
            catch (PackException error) when (attempt < 3 && (error.Kind is PackErrorKind.Network or PackErrorKind.ChecksumMismatch || error is { Kind: PackErrorKind.Http, Status: 429 or (>= 500 and <= 599) }))
            {
                await Task.Delay(delay * (1 << attempt), cancellation).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Adds up the progress of parallel requests.</summary>
    private sealed class Meter(long total, Action<DownloadProgress>? report)
    {
        private readonly Lock guard = new();
        private readonly Dictionary<long, int> received = [];
        private long sum;

        public void Start() => report?.Invoke(new DownloadProgress(0, total));

        public void Update(long id, int bytes)
        {
            long value;
            lock (guard)
            {
                sum += bytes - received.GetValueOrDefault(id);
                received[id] = bytes;
                value = Math.Max(0, sum);
            }
            report?.Invoke(new DownloadProgress(value, total));
        }
    }
}
