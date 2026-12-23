using IELTSExpert.Core.Settings;
using IELTSExpert.Platform;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace IELTSExpert.Experiments;

/// <summary>Shows one of the test pages, for example with <c>-Page Text -Style 1</c>.</summary>
public sealed partial class ExperimentWindow : Window
{
    public ExperimentWindow(string page, LaunchOptions options)
    {
        Title = $"IELTS Expert: {page}";
        SystemBackdrop = new MicaBackdrop();
        var root = new Grid
        {
            Children =
            {
                page switch
                {
                    "Layout" => new LayoutExperiment(),
                    "Audio" => new AudioExperiment(),
                    _ => (UIElement)new TextExperiment(int.TryParse(options["Style"], out var style) ? style : 0),
                },
            },
        };
        Content = root;
        this.FollowTheme(root);
        WindowPlacement.Restore(this, null, 1280, 820);
    }
}
