using IELTSExpert.Core.Format;

namespace IELTSExpert.Core.Source;

/// <summary>Moving and deleting on Windows, where a virus scanner or the search index may hold a new file for a moment.</summary>
internal static class Files
{
    private const int Attempts = 10;

    public static void Move(string from, string to)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                File.Move(from, to, overwrite: true);
                return;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                if (attempt == Attempts || !File.Exists(from)) throw PackException.IO(error);
                Thread.Sleep(20 * attempt);
            }
        }
    }

    /// <summary>A file that can't be deleted now is deleted at the next cleanup.</summary>
    public static void TryDelete(string path)
    {
        try { File.Delete(path); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Replaces a small file in one step, so that a power failure leaves either the old or the new content.</summary>
    public static void WriteAtomically(string path, ReadOnlySpan<byte> data)
    {
        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
            {
                stream.Write(data);
                stream.Flush(flushToDisk: true);
            }
            Move(temporary, path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            TryDelete(temporary);
            throw PackException.IO(error);
        }
        catch (PackException)
        {
            TryDelete(temporary);
            throw;
        }
    }
}
