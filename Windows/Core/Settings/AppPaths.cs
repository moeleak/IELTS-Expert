namespace IELTSExpert.Core.Settings;

/// <summary>Where the app finds its question pack and keeps its data.</summary>
public sealed class AppPaths
{
    public const string BundledPackName = "IELTS-Expert.ieltspack";

    /// <param name="options">Tests replace addresses and folders. Release builds don't accept these options.</param>
    /// <param name="programDirectory">The folder of the app.</param>
    public AppPaths(LaunchOptions options, string programDirectory)
    {
        // Its own name keeps a preview away from the records and settings of the installed app.
        Support = options["SupportDirectory"] ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), BuildInfo.IsPreview ? "IELTSExpert-Preview" : "IELTSExpert");
        var bundled = Path.Combine(programDirectory, BundledPackName);
        BundledPack = File.Exists(bundled) ? bundled : null;
        PackFolder = Address(options["PackBaseURL"]) ?? (Address(BuildInfo.PackBaseURL) is { Scheme: "https" } address ? address : null);
        ReleaseEndpoint = Address(options["ReleaseEndpoint"]) ?? (Repository is { } repository ? Update.AppRelease.Endpoint(repository) : null);
    }

    /// <summary>Settings, records and downloads.</summary>
    public string Support { get; }
    public string Packs => Path.Combine(Support, "Packs");
    public string Records => Path.Combine(Support, Storage.RecordDatabase.FileName);
    public string Settings => Path.Combine(Support, AppSettings.FileName);

    /// <summary>The app is the offline edition when it contains a question pack; otherwise it is the standard edition. The program itself is identical.</summary>
    public string? BundledPack { get; }

    /// <summary>The bucket of the online pack. Only HTTPS is accepted.</summary>
    public Uri? PackFolder { get; }

    /// <summary>Where GitHub reports the latest release.</summary>
    public Uri? ReleaseEndpoint { get; }
    public static string? Repository => BuildInfo.Repository.Length > 0 ? BuildInfo.Repository : null;

    private static Uri? Address(string? text) => Uri.TryCreate(text, UriKind.Absolute, out var address) ? address : null;
}
