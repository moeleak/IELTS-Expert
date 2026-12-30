using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace IELTSExpert.Core;

/// <summary>The settings, saved as a JSON file with every change. Both editions share them.</summary>
/// <remarks>They can be read and changed on any thread, because the library uses some of them. Changes are only reported on the thread of the interface.</remarks>
public sealed class AppSettings : INotifyPropertyChanged
{
    public const string FileName = "Settings.json";
    public const double StandardTextSize = 14;
    public const double SmallestTextSize = 11;
    public const double LargestTextSize = 22;

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private readonly string? path;
    private readonly JsonObject values;
    private readonly Lock access = new();

    /// <param name="path">Null keeps the settings in memory, for tests. A missing or damaged file gives the standard settings.</param>
    public AppSettings(string? path = null)
    {
        this.path = path;
        try { values = path is not null && JsonNode.Parse(Files.Read(path)) is JsonObject saved ? saved : []; }
        catch (Exception error) when (error is JsonException || Files.IsMissing(error)) { values = []; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Another program holds the file. Saving now would replace all settings with the standard ones.
            values = [];
            this.path = null;
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The path of the question pack chosen by the user; null when using the online pack.</summary>
    public string? CustomPack { get => Text(); set => Set(value); }
    public bool UsesOnlinePack { get => Flag(false); set => Set(value); }
    public bool ChecksForUpdates { get => Flag(true); set => Set(value); }
    public bool InstallUpdatesOnQuit { get => Flag(false); set => Set(value); }
    public string? SkippedVersion { get => Text(); set => Set(value); }

    /// <summary>The language chosen by the user; null follows Windows.</summary>
    public string? Language { get => Text(); set => Set(value); }
    public ExamAppearance ExamAppearance { get => Choice(ExamAppearance.Computer); set => Set(value.ToString()); }
    public ExamTextSize ExamTextSize { get => Choice(ExamTextSize.Regular); set => Set(value.ToString()); }
    public ExamContrast ExamContrast { get => Choice(ExamContrast.BlackOnWhite); set => Set(value.ToString()); }

    /// <summary>The text size of the native appearance.</summary>
    public double TextSize { get => Math.Clamp(Number(StandardTextSize), SmallestTextSize, LargestTextSize); set => Set(Math.Clamp(value, SmallestTextSize, LargestTextSize)); }

    /// <summary>Of the panel on the right of an exercise.</summary>
    public double SidePanelWidth { get => Math.Clamp(Number(320), 240, 480); set => Set(Math.Round(value)); }
    public bool ShowsSidebar { get => Flag(true); set => Set(value); }

    /// <summary>Position, size and state of the main window, in the form that the app uses.</summary>
    public string? WindowPlacement { get => Text(); set => Set(value); }

    /// <summary>The settings for the library.</summary>
    /// <param name="thread">Where the views hear about the changes that the library makes.</param>
    internal Preferences ForLibrary(InterfaceThread thread) => new LibraryPreferences(this, thread);

    /// <summary>Replaces settings with options of the command line, for tests.</summary>
    public void Apply(LaunchOptions options)
    {
        if (options["PackPath"] is { } pack) CustomPack = pack;
        if (Enum.TryParse(options["ExamAppearance"], ignoreCase: true, out ExamAppearance appearance)) ExamAppearance = appearance;
        if (options["UpdateChecks"] is not null) ChecksForUpdates = options.IsOn("UpdateChecks");
    }

    private T? Value<T>(string name)
    {
        lock (access) return values[name] is JsonValue value && value.TryGetValue(out T? result) ? result : default;
    }

    private string? Text([CallerMemberName] string name = "") => Value<string>(name);
    private bool Flag(bool standard, [CallerMemberName] string name = "") => Value<bool?>(name) ?? standard;
    private double Number(double standard, [CallerMemberName] string name = "") => Value<double?>(name) ?? standard;
    private T Choice<T>(T standard, [CallerMemberName] string name = "") where T : struct, Enum => Enum.TryParse(Text(name), out T value) && Enum.IsDefined(value) ? value : standard;

    private void Set(JsonNode? value, [CallerMemberName] string name = "")
    {
        if (Store(value, name)) Report(name);
    }

    private void Report(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    /// <summary>Returns whether the value is another one.</summary>
    private bool Store(JsonNode? value, string name)
    {
        lock (access)
        {
            if (JsonNode.DeepEquals(values[name], value)) return false;
            if (value is null) values.Remove(name);
            else values[name] = value;
            Save();
            return true;
        }
    }

    private void Save()
    {
        if (path is null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            Files.Replace(path, Encoding.UTF8.GetBytes(values.ToJsonString(Indented)));
        }
        // The setting still applies until the app is closed.
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>The library calls these on any thread, and may be busy until they return. A view that heard about a change right away could call it again.</summary>
    private sealed class LibraryPreferences(AppSettings settings, InterfaceThread thread) : Preferences
    {
        public string? CustomPack() => settings.CustomPack;
        public void SetCustomPack(string? path) => Set(path, nameof(AppSettings.CustomPack));
        public bool UsesOnlinePack() => settings.UsesOnlinePack;
        public void SetUsesOnlinePack(bool value) => Set(value, nameof(AppSettings.UsesOnlinePack));
        public bool ChecksForUpdates() => settings.ChecksForUpdates;
        public string? SkippedVersion() => settings.SkippedVersion;
        public void SetSkippedVersion(string? version) => Set(version, nameof(AppSettings.SkippedVersion));

        private void Set(JsonNode? value, string name)
        {
            if (settings.Store(value, name)) thread.Post(() => settings.Report(name));
        }
    }
}
