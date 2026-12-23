using IELTSExpert.Core.Format;

namespace IELTSExpert.Core.Update;

/// <summary>The latest.json in the bucket, which names the newest pack.</summary>
public sealed record PackRelease
{
    public const string FileName = "latest.json";

    public required string PackID { get; init; }
    public required string Version { get; init; }
    public required string File { get; init; }
    public required long Size { get; init; }
    public required string MinimumAppVersion { get; init; }

    /// <summary>The file can only give a name; downloads always come from the built-in bucket.</summary>
    public Uri AddressIn(Uri folder)
    {
        var isName = File.EndsWith(".ieltspack", StringComparison.Ordinal) && !File.StartsWith('.') && File.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.');
        return isName ? folder.Append(File) : throw PackException.InvalidPath(File);
    }

    public bool IsNewer(string installed) => SemanticVersion.IsNewer(Version, installed);

    public bool Supports(string appVersion) => SemanticVersion.Parse(MinimumAppVersion) is { } required && SemanticVersion.Parse(appVersion) is { } current && current.CompareTo(required) >= 0;
}

internal static class UriExtensions
{
    /// <summary>Adds a file name to the address of a folder, with or without a slash at its end.</summary>
    public static Uri Append(this Uri folder, string name) => new(folder.AbsoluteUri.TrimEnd('/') + "/" + name);
}
