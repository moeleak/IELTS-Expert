using System.ComponentModel;
using IELTSExpert.Core;
using IELTSExpert.Core.Library;
using IELTSExpert.Core.Localization;
using IELTSExpert.Core.Navigation;
using IELTSExpert.Core.Settings;
using IELTSExpert.Platform;
using IELTSExpert.Shared;
using IELTSExpert.Shell;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.System;

namespace IELTSExpert;

/// <summary>Shows the library or an exercise, or the way to a question pack when there is none.</summary>
public sealed partial class MainWindow : Window
{
    private const int MinimumWidth = 900, MinimumHeight = 600, StandardWidth = 1280, StandardHeight = 820;

    private readonly AppSettings settings;
    private readonly AppModel? model;
    private readonly CancellationTokenSource closing = new();

    /// <summary>Stays behind an exercise, so that the list is as before when the user comes back.</summary>
    private MainView? main;
    private ActivityView? activity;

    public MainWindow(AppModel model)
        : this(model.Settings)
    {
        this.model = model;
        model.Library.PropertyChanged += OnLibraryChanged;
        model.Navigator.PropertyChanged += OnNavigated;
        model.RecordsFailed += message =>
        {
            SaveFailure.Message = message;
            SaveFailure.IsOpen = true;
        };
        AddShortcuts(model);
        ShowContent();
        Root.Loaded += StartAsync;
    }

    /// <summary>For records that can't be opened. Nothing else works then.</summary>
    public MainWindow(AppSettings settings, string failure)
        : this(settings)
    {
        SettingsButton.Visibility = Visibility.Collapsed;
        Body.Children.Add(new MessageView("\uE783", L.T("Can’t Open Your Records"), failure));
    }

    private MainWindow(AppSettings settings)
    {
        this.settings = settings;
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        TitleBarLayout.Follow(this, AppTitleBar, new Image { Source = new BitmapImage(new Uri("ms-appx:///Assets/AppIcon.ico")), Width = 16, Height = 16 });
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));
        this.FollowTheme(Root);
        // Chinese characters need the right font also when they stand in an English text.
        Root.Language = L.Culture.Name;
        AppTitleBar.Subtitle = BuildInfo.IsPreview ? $"Preview {BuildInfo.Version}" : "";
        WindowPlacement.Restore(this, settings.WindowPlacement, StandardWidth, StandardHeight);
        Root.Loaded += (_, _) =>
        {
            SetMinimumSize();
            Root.XamlRoot.Changed += (_, _) => SetMinimumSize();
        };
        Closed += (_, _) =>
        {
            closing.Cancel();
            if (AppWindow.Presenter.Kind != AppWindowPresenterKind.FullScreen) settings.WindowPlacement = WindowPlacement.Read(this);
            activity?.Dispose();
        };
    }

    private async void StartAsync(object sender, RoutedEventArgs args)
    {
        Root.Loaded -= StartAsync;
        if (model is null) return;
        // The version of the online pack is only known once it is open.
        await model.Library.OpenAsync();
        if (model.Options.File is { } file) await OpenPackAsync(file);
        await model.Updates.RunAutomaticChecksAsync(() => model.Library.OnlinePackVersion, closing.Token);
    }

    /// <summary>Another copy of the app was started, possibly with a question pack.</summary>
    public async void Call(string? file)
    {
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter) presenter.Restore();
        Activate();
        AppWindow.MoveInZOrderAtTop();
        if (file is not null) await OpenPackAsync(file);
    }

    // MARK: Contents

    private void OnLibraryChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(LibraryModel.Phase)) ShowContent();
    }

    private void OnNavigated(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(Navigator.Activity)) ShowContent();
        if (args.PropertyName != nameof(Navigator.Section)) return;
        // Every section starts with its whole list.
        SearchBox.Text = "";
        ShowSearch();
    }

    private void ShowContent()
    {
        if (model is null) return;
        var library = model.Library;
        // A new version of the pack doesn't interrupt an exercise, which goes on with the old one.
        if (activity is not null && (library.Content is null || activity.Activity != model.Navigator.Activity))
        {
            Body.Children.Remove(activity);
            activity.Dispose();
            activity = null;
        }
        foreach (var other in Body.Children.Where(child => child != main && child != activity).ToList()) Body.Children.Remove(other);
        if (main is not null && main.Pack != library.Content)
        {
            Body.Children.Remove(main);
            main = null;
        }
        if (library.Content is { } content)
        {
            if (main is null)
            {
                main = new MainView(model, model.Context(content));
                SearchBox.Text = "";
                Body.Children.Insert(0, main);
            }
            main.IsInFront = model.Navigator.Activity is null;
            if (activity is null && model.Navigator.Activity is { } next) Body.Children.Add(activity = new ActivityView(model, model.Context(content), next));
        }
        else
        {
            Body.Children.Add(library.Phase switch
            {
                LibraryPhase.Failed failed => new PackFailure(model, failed.Message, ChoosePack),
                LibraryPhase.Choosing => new PackChooser(model, ChoosePack),
                _ => new OpeningView(library.UsesOnlinePack ? L.T("Connecting to question pack…") : L.T("Opening question pack…")),
            });
        }
        AppTitleBar.IsPaneToggleButtonVisible = main is { IsInFront: true };
        // The sidebar has its own item for the settings.
        SettingsButton.Visibility = Controls.Visible(main is not { IsInFront: true });
        ShowSearch();
        ShowTitleBar();
    }

    private void ShowSearch() => SearchBox.Visibility = Controls.Visible(main is { IsInFront: true, CanSearch: true });

    private void Search(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args) => main?.Search(sender.Text);

    // MARK: Question packs

    private async void ChoosePack()
    {
        if (model is not null) await ShowFailureAsync(await model.ChoosePackAsync(AppWindow.Id));
    }

    private async Task OpenPackAsync(string file)
    {
        if (model is not null) await ShowFailureAsync(await model.OpenPackAsync(file));
    }

    private Task ShowFailureAsync(string? message) => message is null ? Task.CompletedTask : Dialogs.NoticeAsync(Root, L.T("Notice"), message);

    private bool CanDropPack => model is { Library.CanChoosePack: true, Navigator.Activity: null };

    private void AcceptPack(object sender, DragEventArgs args) =>
        args.AcceptedOperation = CanDropPack && args.DataView.Contains(StandardDataFormats.StorageItems) ? DataPackageOperation.Copy : DataPackageOperation.None;

    private async void DropPack(object sender, DragEventArgs args)
    {
        if (!CanDropPack || !args.DataView.Contains(StandardDataFormats.StorageItems)) return;
        var file = (await args.DataView.GetStorageItemsAsync()).OfType<StorageFile>().FirstOrDefault(item => item.FileType.Equals(".ieltspack", StringComparison.OrdinalIgnoreCase));
        if (file is not null) await OpenPackAsync(file.Path);
    }

    // MARK: Window

    private void SetMinimumSize()
    {
        if (AppWindow.Presenter is not OverlappedPresenter presenter) return;
        // These are pixels of the screen. On a small one, the window would otherwise reach below the taskbar.
        var (scale, area) = (Root.XamlRoot.RasterizationScale, DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea);
        presenter.PreferredMinimumWidth = Math.Min((int)(MinimumWidth * scale), area.Width);
        presenter.PreferredMinimumHeight = Math.Min((int)(MinimumHeight * scale), area.Height);
    }

    private bool IsFullScreen => AppWindow.Presenter.Kind == AppWindowPresenterKind.FullScreen;

    private void ToggleFullScreen()
    {
        if (IsFullScreen)
        {
            AppWindow.SetPresenter(AppWindowPresenterKind.Overlapped);
            SetMinimumSize();
        }
        else
        {
            settings.WindowPlacement = WindowPlacement.Read(this);
            AppWindow.SetPresenter(AppWindowPresenterKind.FullScreen);
        }
        ShowTitleBar();
    }

    /// <summary>An exercise has the whole screen for itself.</summary>
    private void ShowTitleBar()
    {
        var isShown = !IsFullScreen || activity is null;
        AppTitleBar.Visibility = Controls.Visible(isShown);
        // Its place would still move the window instead of taking clicks.
        if (ExtendsContentIntoTitleBar != isShown) ExtendsContentIntoTitleBar = isShown;
        FullScreenButton.Visibility = Controls.Visible(IsFullScreen);
    }

    private void LeaveFullScreen(object sender, RoutedEventArgs args) => ToggleFullScreen();

    private void TogglePane(TitleBar sender, object args) => ToggleSidebar();

    private void ToggleSidebar() => settings.ShowsSidebar = !settings.ShowsSidebar;

    private void ShowSettings(object sender, RoutedEventArgs args)
    {
        if (model is not null) App.Current.ShowSettings(model);
    }

    private void AddShortcuts(AppModel model)
    {
        Shortcuts.Add(Root, Shortcuts.Comma, VirtualKeyModifiers.Control, () => App.Current.ShowSettings(model));
        Shortcuts.Add(Root, VirtualKey.F11, VirtualKeyModifiers.None, ToggleFullScreen);
        Shortcuts.Add(Root, VirtualKey.F, VirtualKeyModifiers.Control, () => main is { IsInFront: true, CanSearch: true } && SearchBox.Focus(FocusState.Keyboard));
        Shortcuts.Add(Root, VirtualKey.S, VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift, () =>
        {
            if (main is not { IsInFront: true }) return false;
            ToggleSidebar();
            return true;
        });
        Shortcuts.Add(Root, VirtualKey.O, VirtualKeyModifiers.Control, () =>
        {
            if (!CanDropPack) return false;
            ChoosePack();
            return true;
        });
    }
}
