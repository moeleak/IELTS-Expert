using System.Reflection;

namespace IELTSExpert.Core;

/// <summary>Values that the build takes from Shared/Config.xcconfig.</summary>
public static class BuildInfo
{
    private static readonly Dictionary<string, string> Metadata = typeof(BuildInfo).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>().ToDictionary(item => item.Key, item => item.Value ?? "", StringComparer.Ordinal);

    public static string Version { get; } =
        typeof(BuildInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";

    /// <summary>Address of the online pack; empty when the build has none.</summary>
    public static string PackBaseURL => Metadata["PackBaseURL"];

    /// <summary>The repository whose releases are checked for updates, such as owner/repo.</summary>
    public static string Repository => Metadata["GitHubRepository"];

    /// <summary>Preview builds accept options on the command line and use their own data folder.</summary>
    public static bool IsPreview => Metadata["IsPreview"] == "true";
}
