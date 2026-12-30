using IELTSExpert.Core;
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
        void ShowUpdates(string? name)
        {
            var installer = model.Installer;
            UpdateButton.Visibility = Controls.Visible(updates.AppUpdate is not null || updates.PackUpdate is not null);
            UpdateText.Text = updates.AppUpdate is null ? L.T("Pack Update Available")
                : installer.IsReady ? L.T("Restart to Update")
                : installer.IsBusy ? installer.Progress?.Amount ?? L.T("Preparing the app update…")
                : L.T("Update Available");
            AutomationProperties.SetName(UpdateButton, UpdateText.Text);
            ShowOrHide();
        }
        this.Follow(updates, ShowUpdates);
        this.Follow(model.Installer, ShowUpdates);
        UpdateFlyout.Opening += (_, _) => UpdateFlyout.Content = new UpdateDetails(model, UpdateFlyout.Hide) { Width = 392 };
    }

    private void Show(FullDownload download)
    {
        Running.Visibility = Controls.Visible(download is FullDownload.Running);
        Paused.Visibility = Controls.Visible(download is FullDownload.Paused);
        if (download is FullDownload.Running { Progress: var progress })
        {
            Progress.Value = progress.Fraction();
            Amount.Text = progress.Amount;
        }
        if (download is FullDownload.Paused { Message: var message }) Message.Text = message ?? L.T("Download paused");
        ShowOrHide();
    }

    /// <summary>Without anything to say, its margins would still take room from the sidebar.</summary>
    private void ShowOrHide() => Visibility = Controls.Visible(new UIElement[] { UpdateButton, Running, Paused }.Any(part => part.Visibility == Visibility.Visible));

    private void Pause(object sender, RoutedEventArgs args) => library.PauseFullDownload();

    private void Continue(object sender, RoutedEventArgs args) => library.StartFullDownload();
}
