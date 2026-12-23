namespace IELTSExpert.Core;

/// <summary>Reads and replaces small files on Windows, where a virus scanner or the search index may hold a file for a moment.</summary>
internal static class Files
{
    private const int Attempts = 10;

    public static bool IsMissing(Exception error) => error is FileNotFoundException or DirectoryNotFoundException;

    /// <summary>A missing file is reported at once.</summary>
    public static byte[] Read(string path) => Retry(() => File.ReadAllBytes(path));

    /// <summary>Replaces a file in one step, so that a power failure leaves either the old or the new content.</summary>
    public static void Replace(string path, ReadOnlySpan<byte> data)
    {
        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
            {
                stream.Write(data);
                stream.Flush(flushToDisk: true);
            }
            Retry(() =>
            {
                File.Move(temporary, path, overwrite: true);
                return true;
            });
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            TryDelete(temporary);
            throw;
        }
    }

    private static T Retry<T>(Func<T> action)
    {
        for (var attempt = 1; ; attempt++)
        {
            try { return action(); }
            catch (Exception error) when (attempt < Attempts && error is IOException or UnauthorizedAccessException && !IsMissing(error)) { Thread.Sleep(20 * attempt); }
        }
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }
}
