using IELTSExpert.Core.Localization;
using IELTSExpert.Core.Source;
using IELTSExpert.Shared;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert.Shell;

public sealed partial class LoadingView : UserControl
{
    private readonly Action cancel;

    public LoadingView(Action cancel)
    {
        this.cancel = cancel;
        InitializeComponent();
    }

    public void Show(DownloadProgress progress)
    {
        if (progress.Total == 0) return;
        Ring.Visibility = Visibility.Collapsed;
        Download.Visibility = Visibility.Visible;
        Progress.Value = progress.Fraction;
        Amount.Text = $"{Labels.FileSize(progress.Received)} / {Labels.FileSize(progress.Total)}";
    }

    private void Cancel(object sender, RoutedEventArgs args) => cancel();
}
