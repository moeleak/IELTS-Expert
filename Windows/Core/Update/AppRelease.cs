using System.Text.Json.Serialization;

namespace IELTSExpert.Core.Update;

/// <summary>The fields used from the releases/latest endpoint of GitHub.</summary>
public sealed record AppRelease
{
    [JsonPropertyName("tag_name")]
    public required string Tag { get; init; }

    [JsonPropertyName("body")]
    public string? Notes { get; init; }

    [JsonPropertyName("draft")]
    public required bool IsDraft { get; init; }

    [JsonPropertyName("prerelease")]
    public required bool IsPrerelease { get; init; }
    public required IReadOnlyList<ReleaseAsset> Assets { get; init; }

    public static Uri Endpoint(string repository) => new($"https://api.github.com/repos/{repository}/releases/latest");

    public bool IsNewer(string current) => !IsDraft && !IsPrerelease && SemanticVersion.IsNewer(Tag, current);

    /// <summary>The first section of the notes, without its heading. The sections after it explain the download and installation.</summary>
    [JsonIgnore]
    public string Changes
    {
        get
        {
            var text = (Notes ?? "").Replace("\r\n", "\n", StringComparison.Ordinal).Trim();
            if (!text.StartsWith("## ", StringComparison.Ordinal)) return text;
            var start = text.IndexOf('\n', StringComparison.Ordinal);
            if (start < 0) return "";
            var end = text.IndexOf("\n## ", start, StringComparison.Ordinal);
            return (end < 0 ? text[start..] : text[start..end]).Trim();
        }
    }

    /// <summary>The installer is attached to the release; only addresses in the configured repository are accepted.</summary>
    public Uri? Installer(string repository)
    {
        if (SemanticVersion.Parse(Tag) is not { } version) return null;
        return Assets.FirstOrDefault(asset => asset.Name == $"IELTS-Expert-{version}-Setup.exe" && asset.DownloadURL is { Scheme: "https", Host: "github.com" } address
            && address.AbsolutePath.StartsWith($"/{repository}/releases/download/", StringComparison.OrdinalIgnoreCase))?.DownloadURL;
    }
}

public sealed record ReleaseAsset
{
    public required string Name { get; init; }

    [JsonPropertyName("browser_download_url")]
    public required Uri DownloadURL { get; init; }
    public required long Size { get; init; }
}
