using IELTSExpert.Core.Localization;
using IELTSExpert.Platform;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert.Settings;

public enum SettingsPage
{
    General,
    Appearance,
    QuestionPack,
}

public sealed partial class SettingsWindow : Window
{
    private const int Width = 680, Height = 640;

    private readonly AppModel model;

    public SettingsWindow(AppModel model)
    {
        this.model = model;
        InitializeComponent();
        Title = AppTitleBar.Title = L.T("Settings");
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        TitleBarLayout.Follow(this, AppTitleBar, new FontIcon { Glyph = "\uE713", FontSize = 16 });
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));
        this.FollowTheme(Root);
        Root.Language = L.Culture.Name;
        if (AppWindow.Presenter is OverlappedPresenter presenter) presenter.IsMaximizable = false;
        WindowPlacement.Restore(this, null, Width, Height);
        Add(SettingsPage.General, L.T("General"), "\uE713");
        Add(SettingsPage.Appearance, L.T("Appearance"), "\uE790");
        Add(SettingsPage.QuestionPack, L.T("Question Pack"), "\uE7B8");
        Show(SettingsPage.General);
    }

    public void Show(SettingsPage page) => Navigation.SelectedItem = Navigation.MenuItems.OfType<NavigationViewItem>().First(item => (SettingsPage)item.Tag == page);

    private void Add(SettingsPage page, string title, string glyph)
    {
        var item = new NavigationViewItem { Content = title, Icon = new FontIcon { Glyph = glyph }, Tag = page };
        AutomationProperties.SetAutomationId(item, $"settings-{page.ToString().ToLowerInvariant()}");
        Navigation.MenuItems.Add(item);
    }

    private void ShowSelection(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is not NavigationViewItem { Tag: SettingsPage page }) return;
        Navigation.Content = page switch
        {
            SettingsPage.Appearance => new AppearanceSettings(model.Settings),
            SettingsPage.QuestionPack => new PackSettings(model, AppWindow.Id),
            _ => new GeneralSettings(model),
        };
    }
}
