using IELTSExpert.Core.Format;

namespace IELTSExpert.Core.Source;

/// <summary>A cache on disk, holding a complete or a partially downloaded pack.</summary>
internal sealed class LocalCache : IDisposable
{
    public const string PartialSuffix = ".partial";

    /// <summary>A copy of the header, followed by one byte per entry: 1 means written.</summary>
    public const string LedgerSuffix = ".have";

    private LocalCache(PackFile file, PackFile? ledger, PackHeader header, PackIndex index, bool[] present)
    {
        File = file;
        Ledger = ledger;
        Header = header;
        Index = index;
        Present = present;
    }

    public PackFile File { get; }

    /// <summary>Null when the pack is complete.</summary>
    public PackFile? Ledger { get; }
    public PackHeader Header { get; }
    public PackIndex Index { get; }
    public bool[] Present { get; }

    /// <summary>Null when there is no cache, or a damaged one.</summary>
    /// <exception cref="PackException">There is a cache, but it can't be read now. Downloading everything again would replace it.</exception>
    public static LocalCache? Open(string directory, string name)
    {
        var path = Path.Combine(directory, name);
        PackFile? file = null, ledger = null;
        try
        {
            var isComplete = System.IO.File.Exists(path);
            if (!isComplete && !(System.IO.File.Exists(path + PartialSuffix) && System.IO.File.Exists(path + LedgerSuffix))) return null;
            file = Files.Retry(() => isComplete ? new PackFile(path, FileMode.Open, FileAccess.Read) : new PackFile(path + PartialSuffix, FileMode.Open, FileAccess.ReadWrite));
            var header = PackHeader.Parse(file.Read(0, PackHeader.Size));
            if (file.Length != header.FileLength) throw PackException.Corrupted("the cache has the wrong length");
            var index = PackIndex.Parse(file.Read(header.IndexOffset, (int)header.IndexLength), header);
            var present = new bool[index.Entries.Count];
            if (isComplete)
            {
                Array.Fill(present, true);
            }
            else
            {
                ledger = Files.Retry(() => new PackFile(path + LedgerSuffix, FileMode.Open, FileAccess.ReadWrite));
                if (!ledger.Read(0, PackHeader.Size).AsSpan().SequenceEqual(header.Encode())) throw PackException.Corrupted("the cache doesn’t belong to this question pack");
                present = [.. ledger.Read(PackHeader.Size, present.Length).Select(value => value == 1)];
            }
            return new LocalCache(file, ledger, header, index, present);
        }
        catch (PackException error)
        {
            file?.Dispose();
            ledger?.Dispose();
            if (error.Kind == PackErrorKind.IO) throw;
            return null;
        }
    }

    public void Dispose()
    {
        File.Dispose();
        Ledger?.Dispose();
    }
}
