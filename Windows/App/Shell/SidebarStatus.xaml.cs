using IELTSExpert.Core.Library;
using IELTSExpert.Core.Localization;
using IELTSExpert.Shared;
using Microsoft.UI.Xaml;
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
