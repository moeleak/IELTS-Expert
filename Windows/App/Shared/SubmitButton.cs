using IELTSExpert.Core.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace IELTSExpert.Shared;

/// <summary>Submits an exercise. A ring shows how much of it is done.</summary>
internal sealed partial class SubmitButton : UserControl
{
    private readonly ProgressRing ring = new() { Width = 16, Height = 16, MinWidth = 0, MinHeight = 0, IsIndeterminate = false, Maximum = 1, IsHitTestVisible = false };
    private readonly FontIcon check = new() { Glyph = "\uE73E", FontSize = 14 };

    public SubmitButton(string title, Action clicked)
    {
        IsTabStop = false;
        var button = new Button
        {
            Style = Styles.Find("AccentButtonStyle"),
            Height = 32,
            AllowFocusOnInteraction = false,
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { new Grid { Width = 16, Children = { ring, check } }, new TextBlock { Text = title } } },
        };
        // On the button, the ring needs the colour of the text.
        ring.SetBinding(ForegroundProperty, new Microsoft.UI.Xaml.Data.Binding { Source = button, Path = new PropertyPath("Foreground") });
        ring.Background = new SolidColorBrush(Microsoft.UI.ColorHelper.FromArgb(70, 128, 128, 128));
        button.Click += (_, _) => clicked();
        AutomationProperties.SetAutomationId(button, "submit");
        AutomationProperties.SetName(button, title);
        ToolTipService.SetToolTip(button, L.T("%@ (Ctrl+Enter)", title));
        Content = button;
    }

    public void Show(double progress)
    {
        ring.Value = progress;
        ring.Visibility = Controls.Visible(progress < 1);
        check.Visibility = Controls.Visible(progress >= 1);
    }
}
