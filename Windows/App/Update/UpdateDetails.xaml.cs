using IELTSExpert.Core.Format;
using IELTSExpert.Core.Library;
using IELTSExpert.Core.Localization;
using IELTSExpert.Core.Update;
using IELTSExpert.Shared;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Windows.System;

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
        // The question pack of the offline edition stays where it is, so both editions use the same installer.
        AppHint.Text = model.Paths.BundledPack is null
            ? L.T("The installer is downloaded in your browser. Close the app, then open the installer. Your records are kept.")
            : L.T("The installer is downloaded in your browser. Close the app, then open the installer. Your records and the built-in question pack are kept.");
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
            AppTitle.Text = $"IELTS Expert {app.Version}";
            Notes.Text = ReleaseNotes.Plain(app.Notes);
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

    private void ShowInstalling()
    {
        Ring.IsActive = model.Library.IsInstalling;
        PackButton.IsEnabled = !model.Library.IsInstalling;
    }

    private void Skip(object sender, RoutedEventArgs args)
    {
        if (model.Updates.AppUpdate is { } update) model.Updates.Skip(update);
        if (model.Updates.PackUpdate is null) close?.Invoke();
    }

    private void Later(object sender, RoutedEventArgs args) => close?.Invoke();

    private async void DownloadAsync(object sender, RoutedEventArgs args)
    {
        if (model.Updates.AppUpdate is { } update) await Launcher.LaunchUriAsync(update.Installer);
        close?.Invoke();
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
