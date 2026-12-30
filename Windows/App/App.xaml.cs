using System.Diagnostics;
using IELTSExpert.Core;
using IELTSExpert.Platform;
using IELTSExpert.Settings;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace IELTSExpert;

public partial class App : Application
{
    private readonly LaunchOptions options;
    private readonly AppPaths paths;
    private readonly AppSettings settings;
    private readonly SingleInstance instance;
    private MainWindow? window;
    private bool relaunching;
    private SettingsWindow? settingsWindow;

    public App(LaunchOptions options, AppPaths paths, AppSettings settings, SingleInstance instance)
    {
        this.options = options;
        this.paths = paths;
        this.settings = settings;
        this.instance = instance;
        InitializeComponent();
        UnhandledException += (_, args) => CrashLog.Write(paths.Support, args.Exception);
    }

    public static new App Current => (App)Application.Current;

    /// <summary>Light or dark for tests; otherwise the app follows Windows.</summary>
    public ElementTheme Theme => Enum.TryParse(options["Theme"], ignoreCase: true, out ElementTheme theme) ? theme : ElementTheme.Default;

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
#if PREVIEW
        if (options["Page"] is not null)
        {
            new TestPages.TestWindow(options).Activate();
            return;
        }
#endif
        AppModel? model = null;
        var failure = "";
        try { model = new AppModel(options, paths, settings, DispatcherQueue.GetForCurrentThread()); }
        // The records are never replaced automatically, so that they aren't lost.
        catch (Exception error) when (error is RecordException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            CrashLog.Write(paths.Support, error);
            failure = L.T("%@\nYour records are in %@", error.Message, paths.Support);
        }
        window = model is null ? new MainWindow(settings, failure) : new MainWindow(model);
        window.Closed += (_, _) =>
        {
            settingsWindow?.Close();
            if (!relaunching && !window.SessionEnding) model?.Installer.Start(restart: false);
            model?.Dispose();
        };
        window.Activate();
        _ = instance.ListenAsync(file => window.DispatcherQueue.TryEnqueue(() => window.Call(file)));
    }

    /// <summary>Opens the settings, or brings their window to the front.</summary>
    public void ShowSettings(AppModel model, SettingsPage? page = null)
    {
        if (settingsWindow is null)
        {
            settingsWindow = new SettingsWindow(model);
            settingsWindow.Closed += (_, _) => settingsWindow = null;
        }
        if (page is { } chosen) settingsWindow.Show(chosen);
        settingsWindow.Activate();
    }

    internal void RestartToUpdate(AppModel model)
    {
        if (model.Installer.Start(restart: true)) window?.Close();
    }

    /// <summary>Starts the app again, for example in another language. The new copy waits until this one has ended.</summary>
    public void Relaunch()
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!, options.Relaunch(Environment.ProcessId)) { UseShellExecute = false };
        using var _ = Process.Start(start);
        relaunching = true;
        window?.Close();
    }
}
