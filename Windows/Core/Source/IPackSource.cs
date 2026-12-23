using IELTSExpert.Core.Format;

namespace IELTSExpert.Core.Source;

/// <summary>Where the bytes of a pack come from: a local file or the bucket.</summary>
public interface IPackSource : IDisposable
{
    long Length { get; }

    Task<byte[]> ReadAsync(long offset, int count, CancellationToken cancellation = default);

    /// <summary>Reads an entry and checks its CRC.</summary>
    Task<byte[]> LoadAsync(PackEntry entry, CancellationToken cancellation = default);
}
