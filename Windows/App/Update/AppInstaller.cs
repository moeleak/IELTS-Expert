using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using IELTSExpert.Core;

namespace IELTSExpert.Update;

/// <summary>One download shared by the sidebar, settings and the screen without a pack.</summary>
internal sealed class AppInstaller : INotifyPropertyChanged, IDisposable
{
    private readonly AppModel model;
    private CancellationTokenSource? download;
    private WindowsInstaller? ready;
    private string? offered;
    private bool automatic;
    private bool tried;
    private bool started;
    private bool disposed;

    public AppInstaller(AppModel model)
    {
        this.model = model;
        model.Updates.PropertyChanged += Changed;
        model.Settings.PropertyChanged += Changed;
        model.Navigator.PropertyChanged += Changed;
        model.Library.PropertyChanged += Changed;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public DownloadProgress? Progress { get; private set; }
    public string? Failure { get; private set; }
    public bool IsBusy => download is not null;
    public bool IsReady => ready is not null;
    public bool OnQuit => model.Settings.ChecksForUpdates && model.Settings.InstallUpdatesOnQuit && offered != model.Settings.SkippedVersion;
    private bool IsIdle => model.Navigator.Activity is null && !model.Library.IsInstalling;
    public bool CanInstall => !disposed && !started && !BuildInfo.IsPreview && IsIdle && !IsBusy && model.Updates.AppUpdate is not null;

    private void Notify() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));

    private void Changed(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName is not (nameof(UpdateModel.AppUpdate) or nameof(UpdateModel.IsChecking) or nameof(AppSettings.ChecksForUpdates)
            or nameof(AppSettings.InstallUpdatesOnQuit) or nameof(Navigator.Activity) or nameof(LibraryModel.IsInstalling))) return;

        Refresh();
    }

    private void Refresh()
    {
        var version = model.Updates.AppUpdate?.Version;
        if (offered != version)
        {
            offered = version;
            download?.Cancel();
            ready?.Dispose();
            ready = null;
            Failure = null;
            tried = false;
        }
        if (!OnQuit)
        {
            if (automatic) download?.Cancel();
            tried = false;
        }
        Notify();
        if (OnQuit && CanInstall && !tried && !IsReady && !model.Updates.IsChecking) _ = DownloadAsync(inBackground: true);
    }

    public async Task DownloadAsync(bool inBackground = false)
    {
        if (!CanInstall || IsReady || model.Updates.AppUpdate is not { } update) return;
        using var source = new CancellationTokenSource();
        download = source;
        tried = true;
        automatic = inBackground;
        Failure = null;
        Progress = null;
        Notify();
        var progress = new Progress<DownloadProgress>(value =>
        {
            if (download != source || source.IsCancellationRequested) return;
            Progress = value;
            Notify();
        });
        try
        {
            var result = await model.Updates.DownloadInstallerAsync(update, progress, source.Token);
            if (disposed || source.IsCancellationRequested || offered != update.Version) result.Dispose();
            else ready = result;
        }
        catch (OperationCanceledException) { }
        catch (PackException error) { if (!source.IsCancellationRequested) Failure = error.Message; }
        finally
        {
            download = null;
            Progress = null;
            if (!disposed) Refresh();
        }
    }

    public void Cancel()
    {
        download?.Cancel();
        ready?.Dispose();
        ready = null;
        Failure = null;
        Notify();
    }

    /// <summary>Setup waits for this process to exit. It never forces the app or the computer to restart.</summary>
    public bool Start(bool restart)
    {
        if (!CanInstall || ready is null || offered != model.Updates.AppUpdate?.Version || (!restart && !OnQuit)) return false;
        try
        {
            var start = new ProcessStartInfo(ready.Path()) { UseShellExecute = false, WorkingDirectory = AppContext.BaseDirectory };
            foreach (var option in new[] { "/SP-", "/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/NOCLOSEAPPLICATIONS", "/NORESTARTAPPLICATIONS" })
                start.ArgumentList.Add(option);
            start.ArgumentList.Add("/DIR=" + Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory));
            start.ArgumentList.Add("/IELTSUPDATE=" + Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
            if (restart) start.ArgumentList.Add("/IELTSRESTART=1");
            using var setup = Process.Start(start);
            started = setup is not null;
            if (!started) Failure = L.T("Couldn’t start the installer. Try again or download it manually.");
        }
        catch (Exception error) when (error is Win32Exception or IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            Failure = error.Message;
        }
        Notify();
        return started;
    }

    public void Dispose()
    {
        disposed = true;
        model.Updates.PropertyChanged -= Changed;
        model.Settings.PropertyChanged -= Changed;
        model.Navigator.PropertyChanged -= Changed;
        model.Library.PropertyChanged -= Changed;
        download?.Cancel();
        ready?.Dispose();
    }
}
