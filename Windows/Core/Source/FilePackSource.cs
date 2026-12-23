using IELTSExpert.Core.Format;

namespace IELTSExpert.Core.Source;

public sealed class FilePackSource : IPackSource
{
    private readonly PackFile file;

    public FilePackSource(string path)
    {
        Path = path;
        file = new PackFile(path, FileMode.Open, FileAccess.Read);
        Length = file.Length;
    }

    public string Path { get; }
    public long Length { get; }

    public Task<byte[]> ReadAsync(long offset, int count, CancellationToken cancellation = default)
    {
        if (offset + count > Length) throw Length < PackHeader.Size ? PackException.NotAPack() : PackException.Corrupted("the data is truncated");
        return Task.Run(() => file.Read(offset, count), cancellation);
    }

    public Task<byte[]> LoadAsync(PackEntry entry, CancellationToken cancellation = default) => Task.Run(() => entry.Verified(file.Read(entry.Offset, checked((int)entry.Length))), cancellation);

    public void Dispose() => file.Dispose();
}
