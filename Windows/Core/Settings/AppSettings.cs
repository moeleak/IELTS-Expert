using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using IELTSExpert.Core.Format;
using IELTSExpert.Core.Source;

namespace IELTSExpert.Core.Settings;

/// <summary>The settings, saved as a JSON file with every change. Both editions share them.</summary>
public sealed class AppSettings : INotifyPropertyChanged
{
    public const string FileName = "Settings.json";
    public const double StandardTextSize = 14;
    public const double SmallestTextSize = 11;
    public const double LargestTextSize = 22;

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private readonly string? path;
    private readonly JsonObject values;

    /// <param name="path">Null keeps the settings in memory, for tests. A missing or damaged file gives the standard settings.</param>
    public AppSettings(string? path = null)
    {
        this.path = path;
        try { values = path is not null && JsonNode.Parse(Files.Retry(() => File.ReadAllBytes(path))) is JsonObject saved ? saved : []; }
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

    /// <summary>Replaces settings with options of the command line, for tests.</summary>
    public void Apply(LaunchOptions options)
    {
        if (options["PackPath"] is { } pack) CustomPack = pack;
        if (Enum.TryParse(options["ExamAppearance"], ignoreCase: true, out ExamAppearance appearance)) ExamAppearance = appearance;
        if (options["UpdateChecks"] is not null) ChecksForUpdates = options.IsOn("UpdateChecks");
    }

    private T? Value<T>(string name) => values[name] is JsonValue value && value.TryGetValue(out T? result) ? result : default;
    private string? Text([CallerMemberName] string name = "") => Value<string>(name);
    private bool Flag(bool standard, [CallerMemberName] string name = "") => Value<bool?>(name) ?? standard;
    private double Number(double standard, [CallerMemberName] string name = "") => Value<double?>(name) ?? standard;
    private T Choice<T>(T standard, [CallerMemberName] string name = "") where T : struct, Enum => Enum.TryParse(Text(name), out T value) && Enum.IsDefined(value) ? value : standard;

    private void Set(JsonNode? value, [CallerMemberName] string name = "")
    {
        if (JsonNode.DeepEquals(values[name], value)) return;
        if (value is null) values.Remove(name);
        else values[name] = value;
        Save();
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    private void Save()
    {
        if (path is null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            Files.WriteAtomically(path, System.Text.Encoding.UTF8.GetBytes(values.ToJsonString(Indented)));
        }
        // The setting still applies until the app is closed.
        catch (Exception error) when (error is PackException or IOException or UnauthorizedAccessException) { }
    }
}
