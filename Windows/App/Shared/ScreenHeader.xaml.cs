using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert.Shared;

public sealed partial class ScreenHeader : UserControl
{
    private readonly Action leave;

    public ScreenHeader(string title, Action leave)
    {
        this.leave = leave;
        InitializeComponent();
        TitleText.Text = title;
    }

    public string Subtitle
    {
        get => SubtitleText.Text;
        set { if (SubtitleText.Text != value) SubtitleText.Text = value; }
    }

    /// <summary>Replaces the controls on the right.</summary>
    public void Show(params IEnumerable<FrameworkElement> items)
    {
        ItemsPanel.Children.Clear();
        foreach (var item in items)
        {
            item.VerticalAlignment = VerticalAlignment.Center;
            ItemsPanel.Children.Add(item);
        }
    }

    private void GoBack(object sender, RoutedEventArgs args) => leave();
}
