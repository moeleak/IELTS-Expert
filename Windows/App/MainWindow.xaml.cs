using IELTSExpert.Core;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert;

public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));
        AppTitleBar.Subtitle = BuildInfo.IsPreview ? $"Preview {BuildInfo.Version}" : "";
#if PREVIEW
        AddPage("Text", "\uE8D2", () => new Experiments.TextExperiment());
        AddPage("Layout", "\uE8A1", () => new Experiments.LayoutExperiment());
        AddPage("Audio", "\uE767", () => new Experiments.AudioExperiment());
        var first = Program.Options["Page"] is { } name ? Navigation.MenuItems.OfType<NavigationViewItem>().First(item => (string)item.Content == name) : Navigation.MenuItems[0];
        Navigation.SelectedItem = first;
#endif
    }

    private void AddPage(string title, string glyph, Func<UIElement> create)
    {
        var item = new NavigationViewItem { Content = title, Icon = new FontIcon { Glyph = glyph }, Tag = create };
        AutomationProperties.SetAutomationId(item, $"page-{title}");
        Navigation.MenuItems.Add(item);
    }

    private void TogglePane(TitleBar sender, object args) => Navigation.IsPaneOpen = !Navigation.IsPaneOpen;

    private void ShowSelection(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is NavigationViewItem { Tag: Func<UIElement> create }) Navigation.Content = create();
    }
}
