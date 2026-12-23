using System.Runtime.InteropServices;
using IELTSExpert.Core.Format;
using Microsoft.Win32.SafeHandles;

namespace IELTSExpert.Core.Source;

/// <summary>An open file that is read and written at given positions, so several tasks can use it at the same time.</summary>
internal sealed partial class PackFile : IDisposable
{
    private readonly SafeFileHandle handle;

    /// <summary>Opens a file so that it can still be renamed and deleted, as on macOS.</summary>
    public PackFile(string path, FileMode mode, FileAccess access)
    {
        handle = Guard(() => File.OpenHandle(path, mode, access, FileShare.ReadWrite | FileShare.Delete, FileOptions.RandomAccess));
    }

    public long Length => Guard(() => RandomAccess.GetLength(handle));

    /// <summary>
    /// Makes an empty file as long as the pack. Only the parts that are written later take space on the disk.
    /// Windows needs to be told so; without it, writing the end of the file would first fill everything before it with zeros.
    /// </summary>
    public void Reserve(long length)
    {
        if (OperatingSystem.IsWindows()) SetSparse(handle);
        Guard(() =>
        {
            RandomAccess.SetLength(handle, length);
            return true;
        });
    }

    public byte[] Read(long offset, int count)
    {
        var data = new byte[count];
        Guard(() =>
        {
            for (var done = 0; done < count;)
            {
                var read = RandomAccess.Read(handle, data.AsSpan(done), offset + done);
                if (read == 0) throw PackException.Corrupted("the data is truncated");
                done += read;
            }
            return true;
        });
        return data;
    }

    public void Write(ReadOnlySpan<byte> data, long offset)
    {
        try { RandomAccess.Write(handle, data, offset); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw PackException.IO(error); }
        catch (ObjectDisposedException) { throw new OperationCanceledException(); }
    }

    public void Dispose() => handle.Dispose();

    private static T Guard<T>(Func<T> action)
    {
        try { return action(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { throw PackException.IO(error); }
        // The pack was closed while something was still reading from it.
        catch (ObjectDisposedException) { throw new OperationCanceledException(); }
    }

    /// <summary>Disks with another file system than NTFS don't support this. The pack still works there, but takes its full size from the start.</summary>
    private static void SetSparse(SafeFileHandle handle)
    {
        const uint setSparse = 0x000900C4;
        DeviceIoControl(handle, setSparse, 0, 0, 0, 0, out _, 0);
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeviceIoControl(SafeFileHandle device, uint code, nint input, uint inputSize, nint output, uint outputSize, out uint returned, nint overlapped);
}
