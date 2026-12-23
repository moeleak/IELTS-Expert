namespace IELTSExpert.Core;

/// <summary>Where the app finds its question pack and keeps its data.</summary>
public sealed class AppPaths
{
    /// <param name="options">Tests replace addresses and folders. Release builds don't accept these options.</param>
    /// <param name="programDirectory">The folder of the app.</param>
    public AppPaths(LaunchOptions options, string programDirectory)
    {
        // Its own name keeps a preview away from the records and settings of the installed app.
        Support = options["SupportDirectory"] ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), BuildInfo.IsPreview ? "IELTSExpert-Preview" : "IELTSExpert");
        Configuration = new AppConfiguration(
            BuildInfo.Version, Support, CoreMethods.NewestPack(programDirectory), BuildInfo.PackBaseURL, BuildInfo.Repository, TestPackAddress: options["PackBaseURL"], TestReleaseAddress: options["ReleaseEndpoint"]);
    }

    /// <summary>Settings, records and downloads.</summary>
    public string Support { get; }
    public string Settings => Path.Combine(Support, AppSettings.FileName);
    public string Records => Configuration.Records();

    /// <summary>The app is the offline edition when a question pack is next to the program; otherwise it is the standard edition.</summary>
    public string? BundledPack => Configuration.BundledPack;

    /// <summary>What the library has to know about the app.</summary>
    public AppConfiguration Configuration { get; }
}
