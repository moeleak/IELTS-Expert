using IELTSExpert.Core.Library;
using IELTSExpert.Core.Localization;
using IELTSExpert.Platform;
using IELTSExpert.Shared;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert.Settings;

public sealed partial class PackSettings : UserControl
{
    private readonly AppModel model;
    private readonly WindowId window;

    /// <param name="window">The window that this page is in.</param>
    public PackSettings(AppModel model, WindowId window)
    {
        this.model = model;
        this.window = window;
        InitializeComponent();
        this.Follow(model.Library, _ => Show());
        this.Follow(model.Navigator, _ => Show());
    }

    private void Show()
    {
        var library = model.Library;
        var isBusy = model.Navigator.Activity is not null;
        if (library.Content?.Reader.Manifest is { } manifest)
        {
            var counts = manifest.Counts;
            PackRow.Header = manifest.Title;
            PackRow.Description = L.T("Listening %lld, Reading %lld, Writing %lld, Spelling %lld, Recall %lld", counts.Listening, counts.Reading, counts.Writing, counts.Spelling, counts.Recall);
            PackVersion.Text = manifest.ContentVersion;
        }
        else
        {
            PackRow.Header = L.T("No question pack is open.");
            PackRow.Description = PackVersion.Text = "";
        }

        OfflineText.Visibility = Controls.Visible(!library.CanChoosePack);
        Sources.Visibility = Controls.Visible(library.CanChoosePack);
        OnlineRow.Visibility = Controls.Visible(library.Online is not null);
        InUseText.Visibility = Controls.Visible(library.UsesOnlinePack);
        UseButton.Visibility = Controls.Visible(!library.UsesOnlinePack);
        FileRow.Description = library.CustomPack ?? "";
        UseButton.IsEnabled = ChooseButton.IsEnabled = !isBusy;
        BusyText.Visibility = Controls.Visible(isBusy);

        // A damaged download can only be removed here, so this is also visible when the pack can't be opened.
        Downloads.Visibility = Controls.Visible(library.UsesOnlinePack);
        DownloadRow.Visibility = Controls.Visible(library.Content is not null);
        DownloadRow.Description = library.IsStreaming ? Labels.FileSize(library.DownloadedBytes) : L.T("Everything, available offline");
        DownloadButton.Visibility = Controls.Visible(library.IsStreaming);
        var running = library.FullDownload as FullDownload.Running;
        var paused = library.FullDownload as FullDownload.Paused;
        DownloadButton.Content = running is not null ? L.T("Pause")
            : paused is not null ? L.T("Resume Download (%@ left)", Labels.FileSize(library.MissingBytes))
            : L.T("Download Everything (%@ left)", Labels.FileSize(library.MissingBytes));
        Progress.Visibility = Controls.Visible(running is not null);
        Progress.Value = running?.Progress.Fraction ?? 0;
        FailureText.Text = paused?.Message ?? "";
        FailureText.Visibility = Controls.Visible(FailureText.Text.Length > 0);
        DownloadButton.IsEnabled = !library.IsInstalling;
        ClearButton.IsEnabled = !isBusy && !library.IsInstalling;
    }

    private async void UseOnlinePack(object sender, RoutedEventArgs args) => await model.Library.OpenOnlinePackAsync();

    private async void ChooseFile(object sender, RoutedEventArgs args)
    {
        if (await model.ChoosePackAsync(window) is { } failure) await Dialogs.NoticeAsync(this, L.T("Notice"), failure);
    }

    private void ToggleDownload(object sender, RoutedEventArgs args)
    {
        if (model.Library.FullDownload is FullDownload.Running) model.Library.PauseFullDownload();
        else model.Library.StartFullDownload();
    }

    private async void Clear(object sender, RoutedEventArgs args)
    {
        if (await Dialogs.ConfirmAsync(this, L.T("Clear downloaded content?"), L.T("Your records, notes and essays are kept. Exercises will have to be downloaded again."), L.T("Clear"))) await model.ClearDownloadsAsync();
    }
}
