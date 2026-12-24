namespace IELTSExpert.Core;

/// <summary>Asks the system for the free space.</summary>
internal sealed class SystemDisk : DiskSpace
{
    public ulong? Available(string folder)
    {
        try { return Path.GetPathRoot(Path.GetFullPath(folder)) is { Length: > 0 } root ? (ulong)new DriveInfo(root).AvailableFreeSpace : null; }
        // A folder in the network has no drive.
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }
}
