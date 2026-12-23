using IELTSExpert.Core.Library;
using IELTSExpert.Core.Localization;
using IELTSExpert.Shared;
using IELTSExpert.Update;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert.Shell;

public sealed partial class SidebarStatus : UserControl
{
    private readonly LibraryModel library;

    public SidebarStatus(AppModel model)
    {
        library = model.Library;
        InitializeComponent();
        this.Follow(library, name =>
        {
            if (name is null or nameof(LibraryModel.FullDownload)) Show(library.FullDownload);
            if (name is null or nameof(LibraryModel.IsInstalling)) ContinueButton.IsEnabled = !library.IsInstalling;
        });
        var updates = model.Updates;
        this.Follow(updates, _ =>
        {
            UpdateButton.Visibility = Controls.Visible(updates.AppUpdate is not null || updates.PackUpdate is not null);
            UpdateText.Text = updates.AppUpdate is null ? L.T("Pack Update Available") : L.T("Update Available");
            AutomationProperties.SetName(UpdateButton, UpdateText.Text);
        });
        UpdateFlyout.Opening += (_, _) => UpdateFlyout.Content = new UpdateDetails(model, UpdateFlyout.Hide) { Width = 360 };
    }

    private void Show(FullDownload download)
    {
        Running.Visibility = Controls.Visible(download is FullDownload.Running);
        Paused.Visibility = Controls.Visible(download is FullDownload.Paused);
        if (download is FullDownload.Running { Progress: var progress })
        {
            Progress.Value = progress.Fraction;
            Amount.Text = $"{Labels.FileSize(progress.Received)} / {Labels.FileSize(progress.Total)}";
        }
        if (download is FullDownload.Paused { Message: var message }) Message.Text = message ?? L.T("Download paused");
    }

    private void Pause(object sender, RoutedEventArgs args) => library.PauseFullDownload();

    private void Continue(object sender, RoutedEventArgs args) => library.StartFullDownload();
}
