using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using IELTSExpert.Core;
using IELTSExpert.Core.Localization;
using IELTSExpert.Core.Settings;
using IELTSExpert.Platform;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.Globalization;

namespace IELTSExpert;

public static partial class Program
{
    private const int AnyProcess = -1;
    private const uint LanguageNames = 8;

    [STAThread]
    private static void Main(string[] arguments)
    {
        var options = new LaunchOptions(arguments, acceptsOptions: BuildInfo.IsPreview);
        var paths = new AppPaths(options, AppContext.BaseDirectory);
        CrashLog.Start(paths.Support);
        if (options.Predecessor is { } process) WaitForEnd(process);
        using var instance = SingleInstance.Claim(paths.Support);
        if (instance is null)
        {
            // Without this Windows only lets the other window blink in the taskbar.
            AllowSetForegroundWindow(AnyProcess);
            SingleInstance.HandOver(paths.Support, options.File);
            return;
        }
        var settings = new AppSettings(paths.Settings);
        settings.Apply(options);
        ChooseLanguage(options["Language"] ?? settings.Language);

        WinRT.ComWrappersSupport.InitializeComWrappers();
        Application.Start(_ =>
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
            new App(options, paths, settings, instance);
        });
    }

    /// <summary>The language can't change while the app runs, because the controls of Windows only read theirs once.</summary>
    /// <param name="chosen">Null follows the language of Windows.</param>
    private static void ChooseLanguage(string? chosen)
    {
        L.Language = chosen is L.English or L.Chinese ? chosen : L.ClosestLanguage([CultureInfo.CurrentUICulture.Name]);
        var name = L.Culture.Name;
        ApplicationLanguages.PrimaryLanguageOverride = name;
        // Two zeros end the list.
        SetProcessPreferredUILanguages(LanguageNames, name + "\0", out _);
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.CurrentUICulture = L.Culture;
    }

    private static void WaitForEnd(int process)
    {
        try
        {
            using var old = Process.GetProcessById(process);
            old.WaitForExit(TimeSpan.FromSeconds(10));
        }
        // It has already ended.
        catch (Exception error) when (error is ArgumentException or InvalidOperationException) { }
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AllowSetForegroundWindow(int process);

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetProcessPreferredUILanguages(uint flags, string languages, out uint count);
}
