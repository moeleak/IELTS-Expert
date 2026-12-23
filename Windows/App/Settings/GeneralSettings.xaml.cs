using System.Diagnostics;
using IELTSExpert.Core;
using IELTSExpert.Core.Localization;
using IELTSExpert.Shared;
using IELTSExpert.Update;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace IELTSExpert.Settings;

public sealed partial class GeneralSettings : UserControl
{
    /// <summary>The setting when the app was started. The language only changes with the next start.</summary>
    private static string? launched;
    private static bool hasLaunched;

    private static readonly string?[] Languages = [null, L.English, L.Chinese];

    private readonly AppModel model;
    private readonly bool isReady;

    public GeneralSettings(AppModel model)
    {
        this.model = model;
        if (!hasLaunched) (launched, hasLaunched) = (model.Settings.Language, true);
        InitializeComponent();
        // Languages are shown under their own names.
        LanguageBox.ItemsSource = new[] { L.T("Match System"), "English", "简体中文" };
        LanguageBox.SelectedIndex = Math.Max(0, Array.IndexOf(Languages, model.Settings.Language));
        UpdateSwitch.IsOn = model.Settings.ChecksForUpdates;
        VersionText.Text = model.Paths.BundledPack is null ? BuildInfo.Version : L.T("%@ (Offline)", BuildInfo.Version);
        UpdateCard.Child = new UpdateDetails(model, close: null);
        isReady = true;
        this.Follow(model.Navigator, _ =>
        {
            ShowRestart();
            ShowUpdates();
        });
        this.Follow(model.Updates, _ => ShowUpdates());
    }

    private void ChooseLanguage(object sender, SelectionChangedEventArgs args)
    {
        if (!isReady) return;
        model.Settings.Language = Languages[LanguageBox.SelectedIndex];
        ShowRestart();
    }

    private void ShowRestart()
    {
        var isBusy = model.Navigator.Activity is not null;
        RestartRow.Visibility = Controls.Visible(model.Settings.Language != launched);
        RestartRow.Description = isBusy ? L.T("Finish the current practice first.") : "";
        RestartButton.IsEnabled = !isBusy;
    }

    private void ShowUpdates()
    {
        var updates = model.Updates;
        var isBusy = model.Navigator.Activity is not null;
        CheckRing.IsActive = updates.IsChecking;
        CheckButton.IsEnabled = !updates.IsChecking && !isBusy;
        UpdateCard.Visibility = Controls.Visible(!isBusy && (updates.AppUpdate is not null || updates.PackUpdate is not null));
    }

    private async void CheckAsync(object sender, RoutedEventArgs args)
    {
        VersionRow.Description = "";
        var updates = model.Updates;
        // What was found is shown below, also when one of the two checks failed.
        VersionRow.Description = await updates.CheckManuallyAsync(() => model.Library.OnlinePackVersion)
            ?? (updates.AppUpdate is null && updates.PackUpdate is null ? L.T("You’re Up to Date") : L.T("An Update Is Available"));
    }

    private void Restart(object sender, RoutedEventArgs args) => App.Current.Relaunch();

    private void ChangeUpdateChecks(object sender, RoutedEventArgs args)
    {
        if (isReady) model.Settings.ChecksForUpdates = UpdateSwitch.IsOn;
    }

    private void ShowRecords(object sender, RoutedEventArgs args)
    {
        using var _ = Process.Start(new ProcessStartInfo(model.Paths.Support) { UseShellExecute = true });
    }
}
