using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert.Shell;

/// <summary>Shown while the question pack is opened.</summary>
internal sealed partial class OpeningView : UserControl
{
    public OpeningView(string message) => Content = new StackPanel
    {
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        Spacing = 16,
        Children = { new ProgressRing { Width = 36, Height = 36 }, new TextBlock { Text = message } },
    };
}
