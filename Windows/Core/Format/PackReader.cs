using IELTSExpert.Core.Model;
using IELTSExpert.Core.Source;

namespace IELTSExpert.Core.Format;

/// <summary>An open pack only holds the index and manifest; everything else is read on demand.</summary>
/// <remarks>Dispose it before its file is deleted or replaced: Windows keeps open files.</remarks>
public sealed class PackReader : IDisposable
{
    private PackReader(IPackSource source, PackHeader header, PackIndex index, PackManifest manifest)
    {
        Source = source;
        Header = header;
        Index = index;
        Manifest = manifest;
    }

    public IPackSource Source { get; }
    public PackHeader Header { get; }
    public PackIndex Index { get; }
    public PackManifest Manifest { get; }

    /// <summary>Takes over the source, and closes it if the pack can't be opened.</summary>
    public static async Task<PackReader> OpenAsync(IPackSource source, CancellationToken cancellation = default)
    {
        try
        {
            var header = PackHeader.Parse(await source.ReadAsync(0, PackHeader.Size, cancellation).ConfigureAwait(false));
            if (source.Length != header.FileLength) throw PackException.Corrupted("the file length is wrong, so the download may be incomplete");
            var index = PackIndex.Parse(await source.ReadAsync(header.IndexOffset, (int)header.IndexLength, cancellation).ConfigureAwait(false), header);
            var entry = index[PackPath.Manifest] ?? throw PackException.EntryNotFound(PackPath.Manifest);
            var manifest = Decode<PackManifest>(await source.LoadAsync(entry, cancellation).ConfigureAwait(false), entry.Path);
            return new PackReader(source, header, index, manifest);
        }
        catch
        {
            source.Dispose();
            throw;
        }
    }

    /// <remarks>Opening a file on a network drive that isn't connected takes a long time, so the calling thread doesn't do it.</remarks>
    public static async Task<PackReader> OpenAsync(string file, CancellationToken cancellation = default) => await OpenAsync(await Task.Run(() => new FilePackSource(file), cancellation).ConfigureAwait(false), cancellation).ConfigureAwait(false);

    public PackEntry Entry(string path) => Index[path] ?? throw PackException.EntryNotFound(path);

    /// <summary>Returns content that passed its CRC check.</summary>
    public async Task<byte[]> DataAsync(string path, CancellationToken cancellation = default) => await Source.LoadAsync(Entry(path), cancellation).ConfigureAwait(false);

    public async Task<T> DecodeAsync<T>(string path, CancellationToken cancellation = default) where T : class => Decode<T>(await DataAsync(path, cancellation).ConfigureAwait(false), path);

    public Task<Catalog> CatalogAsync(CancellationToken cancellation = default) => DecodeAsync<Catalog>(PackPath.Catalog, cancellation);
    public Task<ExamUnit> ExamAsync(string id, CancellationToken cancellation = default) => DecodeAsync<ExamUnit>(PackPath.Exam(id), cancellation);
    public Task<Transcript> TranscriptAsync(string id, CancellationToken cancellation = default) => DecodeAsync<Transcript>(PackPath.Transcript(id), cancellation);
    public Task<WritingTask> WritingAsync(string id, CancellationToken cancellation = default) => DecodeAsync<WritingTask>(PackPath.Writing(id), cancellation);
    public Task<SpellingSet> SpellingAsync(string id, CancellationToken cancellation = default) => DecodeAsync<SpellingSet>(PackPath.Spelling(id), cancellation);
    public Task<RecallDocument> RecallAsync(string id, CancellationToken cancellation = default) => DecodeAsync<RecallDocument>(PackPath.Recall(id), cancellation);

    public void Dispose() => Source.Dispose();

    private static T Decode<T>(byte[] data, string path) where T : class => CoreJson.Read<T>(data) ?? throw PackException.Corrupted($"can’t parse {path}");
}

/// <summary>Fixed paths inside the pack.</summary>
public static class PackPath
{
    public const string Manifest = "manifest.json";
    public const string Catalog = "catalog.json";

    public static string Exam(string id) => $"units/{id}.json";
    public static string Transcript(string id) => $"transcripts/{id}.json";
    public static string Writing(string id) => $"writing/{id}.json";
    public static string Spelling(string id) => $"spelling/{id}.json";
    public static string Recall(string id) => $"recall/{id}.json";
}
