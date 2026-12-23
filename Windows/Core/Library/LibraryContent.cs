using IELTSExpert.Core.Format;
using IELTSExpert.Core.Model;
using IELTSExpert.Core.Practice;
using IELTSExpert.Core.Source;

namespace IELTSExpert.Core.Library;

/// <summary>An open question pack and its catalog.</summary>
public sealed class LibraryContent : IDisposable
{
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

    public void Dispose() => Reader.Dispose();
}
