using IELTSExpert.Core;
using IELTSExpert.Shared;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert.Update;

public sealed partial class UpdateDetails : UserControl
{
    private readonly AppModel model;
    private readonly Action? close;

    /// <param name="close">Closes the flyout around this; null when it is part of a page.</param>
    public UpdateDetails(AppModel model, Action? close)
    {
        this.model = model;
        this.close = close;
        InitializeComponent();
        LaterButton.Visibility = Controls.Visible(close is not null);
        this.Follow(model.Installer, _ => ShowInstaller());
        this.Follow(model.Updates, _ => Show());
        this.Follow(model.Library, name =>
        {
            if (name is null or nameof(LibraryModel.IsInstalling)) ShowInstalling();
        });
    }

    private void Show()
    {
        var (app, pack) = (model.Updates.AppUpdate, model.Updates.PackUpdate);
        AppPart.Visibility = Controls.Visible(app is not null);
        PackPart.Visibility = Controls.Visible(pack is not null);
        Separator.Visibility = Controls.Visible(app is not null && pack is not null);
        if (app is not null)
        {
            Manual.NavigateUri = new Uri(app.Installer);
            AppTitle.Text = $"IELTS Expert {app.Version}";
            Notes.Text = CoreMethods.PlainReleaseNotes(app.Notes);
            AutomationProperties.SetName(NotesScroller, AppTitle.Text);
            NotesScroller.Visibility = Controls.Visible(Notes.Text.Length > 0);
        }
        if (pack is not null)
        {
            PackTitle.Text = L.T("Question Pack %@", pack.Release.Version);
            PackHint.Text = pack.RequiresAppUpdate
                ? L.T("This pack needs version %@ of the app or later. Update the app first.", pack.Release.MinimumAppVersion)
                : L.T("Only changed content is downloaded. You can keep using the current pack until the update is ready.");
            PackActions.Visibility = Controls.Visible(!pack.RequiresAppUpdate);
        }
    }

    private void ShowInstaller()
    {
        var installer = model.Installer;
        AppProgress.Visibility = Controls.Visible(installer.IsBusy);
        AppProgress.IsIndeterminate = installer.IsBusy && installer.Progress is null;
        AppProgress.Value = installer.Progress?.Fraction() ?? 0;
        AppFailure.Visibility = Controls.Visible(installer.Failure is not null);
        AppFailure.Text = installer.Failure ?? "";
        AppHint.Text = installer.IsBusy ? installer.Progress?.Amount ?? L.T("Preparing the app update…")
            : installer.IsReady ? installer.OnQuit ? L.T("The update will install when you quit.") : L.T("The update is ready. Restart the app to install it.")
            : BuildInfo.IsPreview ? L.T("In-app installation is only available in release builds.")
            : L.T("Update without leaving the app. Your question pack and records are kept.");
        InstallButton.Visibility = Controls.Visible(!BuildInfo.IsPreview);
        InstallButton.IsEnabled = installer.CanInstall || installer.IsBusy;
        InstallButton.Content = installer.IsBusy ? L.T("Cancel") : installer.IsReady ? L.T("Restart to Update") : L.T("Update Now");
        SkipButton.Visibility = Controls.Visible(!installer.IsBusy);
        Manual.Visibility = Controls.Visible(!installer.IsBusy && !installer.IsReady);
        ShowInstalling();
    }

    private void ShowInstalling()
    {
        Ring.IsActive = model.Library.IsInstalling;
        PackButton.IsEnabled = !model.Library.IsInstalling && !model.Installer.IsBusy;
    }

    private void Skip(object sender, RoutedEventArgs args)
    {
        if (model.Updates.AppUpdate is { } update) model.Updates.Skip(update);
        if (model.Updates.PackUpdate is null) close?.Invoke();
    }

    private void Later(object sender, RoutedEventArgs args) => close?.Invoke();

    private async void DownloadAsync(object sender, RoutedEventArgs args)
    {
        var installer = model.Installer;
        if (installer.IsBusy) installer.Cancel();
        else if (installer.IsReady) App.Current.RestartToUpdate(model);
        else await installer.DownloadAsync();
    }

    private async void InstallAsync(object sender, RoutedEventArgs args)
    {
        if (model.Updates.PackUpdate is not { } update) return;
        Failure.Visibility = Visibility.Collapsed;
        try
        {
            if (!await model.Library.InstallAsync(update.Release)) return;
            model.Updates.PackInstalled();
            close?.Invoke();
        }
        catch (PackException error)
        {
            Failure.Text = error.Message;
            Failure.Visibility = Visibility.Visible;
            PackButton.Announce(error.Message);
        }
    }
}
