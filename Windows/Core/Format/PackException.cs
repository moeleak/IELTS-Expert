using IELTSExpert.Core.Localization;

namespace IELTSExpert.Core.Format;

public enum PackErrorKind
{
    NotAPack,
    UnsupportedVersion,
    Corrupted,
    ChecksumMismatch,
    EntryNotFound,
    InvalidPath,
    DuplicatePath,
    IO,

    /// <summary>The server ignored the Range request; carrying on would download the whole file.</summary>
    RangeNotSupported,
    RemoteChanged,
    Http,
    Network,
    AppUpdateRequired,

    /// <summary>The computer can't play sound at all.</summary>
    Audio,
}

/// <summary>An error of the pack library. Two errors are equal when they have the same kind and detail.</summary>
public sealed class PackException : Exception, IEquatable<PackException>
{
    private PackException(PackErrorKind kind, string detail = "", int status = 0, Exception? cause = null) : base(null, cause)
    {
        Kind = kind;
        Detail = detail;
        Status = status;
    }

    public PackErrorKind Kind { get; }

    /// <summary>The path, version or reason, in English.</summary>
    public string Detail { get; }

    /// <summary>The status of an HTTP error.</summary>
    public int Status { get; }

    public static PackException NotAPack() => new(PackErrorKind.NotAPack);
    public static PackException UnsupportedVersion(int major, int minor) => new(PackErrorKind.UnsupportedVersion, FormattableString.Invariant($"{major}.{minor}"));
    public static PackException Corrupted(string reason) => new(PackErrorKind.Corrupted, reason);
    public static PackException ChecksumMismatch(string path) => new(PackErrorKind.ChecksumMismatch, path);
    public static PackException EntryNotFound(string path) => new(PackErrorKind.EntryNotFound, path);
    public static PackException InvalidPath(string path) => new(PackErrorKind.InvalidPath, path);
    public static PackException DuplicatePath(string path) => new(PackErrorKind.DuplicatePath, path);
    public static PackException IO(Exception cause) => new(PackErrorKind.IO, cause.Message, cause: cause);
    public static PackException RangeNotSupported() => new(PackErrorKind.RangeNotSupported);
    public static PackException RemoteChanged() => new(PackErrorKind.RemoteChanged);
    public static PackException Http(int status) => new(PackErrorKind.Http, status: status);
    public static PackException Network(string reason, Exception? cause = null) => new(PackErrorKind.Network, reason, cause: cause);
    public static PackException Audio(Exception cause) => new(PackErrorKind.Audio, cause.Message, cause: cause);
    public static PackException AppUpdateRequired(string version) => new(PackErrorKind.AppUpdateRequired, version);

    /// <summary>In the interface language.</summary>
    public override string Message => Kind switch
    {
        PackErrorKind.NotAPack => L.Error("This is not a valid .ieltspack file."),
        PackErrorKind.UnsupportedVersion => L.Error("This question pack uses the newer format version %@. Update the app first.", Detail),
        PackErrorKind.Corrupted => L.Error("The question pack is damaged: %@", L.Error(Detail)),
        PackErrorKind.ChecksumMismatch => L.Error("The question pack failed its integrity check: %@", Detail),
        PackErrorKind.EntryNotFound => L.Error("Missing from the question pack: %@", Detail),
        PackErrorKind.InvalidPath => L.Error("The question pack contains an invalid path: %@", Detail),
        PackErrorKind.DuplicatePath => L.Error("The question pack contains a duplicate path: %@", Detail),
        PackErrorKind.IO => L.Error("Can’t read or write the file: %@", Detail),
        PackErrorKind.RangeNotSupported => L.Error("The question pack server doesn’t support partial downloads."),
        PackErrorKind.RemoteChanged => L.Error("The question pack on the server has changed. Check for updates again."),
        PackErrorKind.Http => L.Error("The question pack server returned an error (HTTP %@).", Status),
        PackErrorKind.Network => L.Error("The network connection failed: %@", L.Error(Detail)),
        PackErrorKind.Audio => L.T("Can’t play the audio: %@", Detail),
        _ => L.Error("This question pack needs version %@ of the app or later.", Detail),
    };

    public bool Equals(PackException? other) => other is not null && (Kind, Detail, Status) == (other.Kind, other.Detail, other.Status);
    public override bool Equals(object? obj) => Equals(obj as PackException);
    public override int GetHashCode() => HashCode.Combine(Kind, Detail, Status);
}
