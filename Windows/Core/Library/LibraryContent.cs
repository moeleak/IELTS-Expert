using IELTSExpert.Core.Format;
using IELTSExpert.Core.Model;
using IELTSExpert.Core.Practice;
using IELTSExpert.Core.Source;

namespace IELTSExpert.Core.Library;

/// <summary>An open question pack and its catalog.</summary>
/// <remarks>It closes when the library and all exercises are done with it. Used on the thread of the interface.</remarks>
public sealed class LibraryContent : IDisposable
{
    private int leases;
    private bool isReleased;

    private LibraryContent(PackReader reader, Catalog catalog)
    {
        Reader = reader;
        Catalog = catalog;
        Exams = catalog.Exams.ToDictionary(exam => exam.Id, StringComparer.Ordinal);
        Writing = catalog.Writing.ToDictionary(task => task.Id, StringComparer.Ordinal);
    }

    public PackReader Reader { get; }
    public Catalog Catalog { get; }
    public IReadOnlyDictionary<string, ExamSummary> Exams { get; }
    public IReadOnlyDictionary<string, WritingSummary> Writing { get; }
    public string PackID => Reader.Manifest.PackID;

    /// <summary>Null when the whole pack is on this computer.</summary>
    public RemotePackSource? Remote => Reader.Source as RemotePackSource;

    /// <summary>Takes over the reader, and closes it if the catalog can't be read.</summary>
    public static async Task<LibraryContent> OpenAsync(PackReader reader, CancellationToken cancellation = default)
    {
        try { return new LibraryContent(reader, await reader.CatalogAsync(cancellation).ConfigureAwait(false)); }
        catch
        {
            reader.Dispose();
            throw;
        }
    }

    /// <summary>What has to be downloaded before a listening or reading unit can be opened.</summary>
    public IReadOnlyList<string> Paths(string examID) => Exams.TryGetValue(examID, out var exam)
        ? [PackPath.Exam(examID), .. exam.Subject == Subject.Listening ? new[] { PackPath.Transcript(examID) } : [], .. exam.Media]
        : [];

    /// <summary>A listening mock exam also needs the opening and closing audio.</summary>
    public IReadOnlyList<string> GuidancePaths(Subject subject) => subject == Subject.Listening ? [.. new[] { Catalog.IntroAudio, Catalog.OutroAudio }.OfType<string>()] : [];

    public async Task<AudioTrack> TrackAsync(string path, int? unitIndex = null, CancellationToken cancellation = default) => new(await Reader.DataAsync(path, cancellation).ConfigureAwait(false), path, unitIndex);

    /// <summary>Keeps the pack open for an exercise, even when the library changes to another one in the meantime.</summary>
    /// <returns>Dispose it at the end of the exercise.</returns>
    public IDisposable Lease()
    {
        leases++;
        return new Use(this);
    }

    /// <summary>The library doesn't need the pack any more.</summary>
    public void Dispose()
    {
        isReleased = true;
        CloseIfUnused();
    }

    private void CloseIfUnused()
    {
        if (isReleased && leases == 0) Reader.Dispose();
    }

    private sealed class Use(LibraryContent content) : IDisposable
    {
        private bool isDisposed;

        public void Dispose()
        {
            if (isDisposed) return;
            isDisposed = true;
            content.leases--;
            content.CloseIfUnused();
        }
    }
}
