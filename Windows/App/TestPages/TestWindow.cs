using IELTSExpert.Core.Settings;
using IELTSExpert.Platform;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace IELTSExpert.TestPages;

/// <summary>Shows a page that only exists for tests.</summary>
public sealed partial class TestWindow : Window
{
    public TestWindow(LaunchOptions options)
    {
        Title = "IELTS Expert: Text";
        SystemBackdrop = new MicaBackdrop();
        var root = new Grid { Children = { new TextPage(int.TryParse(options["Style"], out var style) ? style : 0) } };
        Content = root;
        this.FollowTheme(root);
        WindowPlacement.Restore(this, null, 1280, 820);
    }
}
