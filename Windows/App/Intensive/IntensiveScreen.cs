using System.ComponentModel;
using IELTSExpert.Core.Localization;
using IELTSExpert.Core.Practice;
using IELTSExpert.Core.Settings;
using IELTSExpert.Listening;
using IELTSExpert.Shared;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace IELTSExpert.Intensive;

/// <summary>Listening sentence by sentence.</summary>
internal sealed partial class IntensiveScreen : UserControl, IDisposable
{
    private readonly IntensiveRun run;
    private readonly AppSettings settings;
    private readonly StackPanel list = new() { Spacing = 6, Padding = new Thickness(24), MaxWidth = 860 };
    private readonly List<SentenceRow> rows = [];
    private readonly ToggleButton loop, dictation;
    private SentenceRow? current;

    public IntensiveScreen(IntensiveRun run, AppSettings settings, Action leave)
    {
        this.run = run;
        this.settings = settings;
        IsTabStop = false;
        var header = new ScreenHeader(run.Unit.Title, leave) { Subtitle = run.Unit.TitleZh ?? L.T("Intensive Listening") };
        header.Show(new TextSizeButton(settings));

        foreach (var sentence in run.Sentences) rows.Add(new SentenceRow(run, sentence));
        foreach (var row in rows) list.Children.Add(row);
        list.KeyDown += OnListKeyDown;
        var page = Scrolling.Page(list, "sentences", L.T("Transcript"));
        var pane = new Grid { Style = Styles.Find("PaneStyle"), Children = { page } };

        loop = Switch("\uE8ED", L.T("Loop Sentence"), "loop", isOn => run.IsLooping = isOn);
        dictation = Switch("\uE765", L.T("Dictation"), "dictation", isOn => run.IsDictating = isOn);
        var previous = Action("\uE892", L.T("Previous Sentence"), "Alt+↑", "previous-sentence", () => run.Move(-1));
        var repeat = Action("\uE72C", L.T("Repeat Sentence"), "Ctrl+R", "repeat-sentence", run.Repeat);
        var next = Action("\uE893", L.T("Next Sentence"), "Alt+↓", "next-sentence", () => run.Move(1));
        var sentences = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { previous, repeat, next } };
        var switches = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { loop, dictation } };
        Grid.SetColumn(switches, 1);
        var controls = new Grid { Padding = new Thickness(16, 10, 16, 0), ColumnSpacing = 16, ColumnDefinitions = { new() { Width = GridLength.Auto }, new() }, Children = { sentences, switches } };

        var divider = new Border { Style = Styles.Find("HorizontalDividerStyle") };
        var audio = new AudioBar(run.Audio, toggle: run.Toggle);
        FrameworkElement[] parts = [header, pane, divider, controls, audio];
        var content = new Grid();
        foreach (var (index, part) in parts.Index())
        {
            content.RowDefinitions.Add(new RowDefinition { Height = part == pane ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
            Grid.SetRow(part, index);
            content.Children.Add(part);
        }
        Content = content;

        Update();
        run.PropertyChanged += OnRunChanged;
        run.Audio.PropertyChanged += OnAudioChanged;
        settings.PropertyChanged += OnSettingsChanged;
        AddShortcuts();
    }

    public void Dispose()
    {
        run.PropertyChanged -= OnRunChanged;
        run.Audio.PropertyChanged -= OnAudioChanged;
        settings.PropertyChanged -= OnSettingsChanged;
        run.Dispose();
    }

    // MARK: Updates

    private void OnRunChanged(object? sender, PropertyChangedEventArgs args)
    {
        // The current sentence is reported twice, by its index and by itself.
        if (args.PropertyName != nameof(IntensiveRun.CurrentSentence)) Update();
    }

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(AppSettings.TextSize)) Update();
    }

    private void OnAudioChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(AudioPlayer.CurrentTime)) ShowWord();
    }

    private void Update()
    {
        loop.IsChecked = run.IsLooping;
        loop.IsEnabled = !run.IsDictating;
        dictation.IsChecked = run.IsDictating;
        foreach (var row in rows) row.Show(settings.TextSize);

        var previous = current;
        current = rows.FirstOrDefault(row => row.Sentence.Index == run.Current);
        if (previous != current) previous?.ShowWord(null);
        ShowWord();
        if (current is null || !IsLoaded) return;
        // Other rows may have changed their height at the same time.
        list.UpdateLayout();
        current.StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0.5, AnimationDesired = previous != current });
    }

    private void ShowWord() => current?.ShowWord(run.IsDictating ? null : run.Audio.CurrentTime);

    // MARK: Controls

    private static Button Action(string icon, string title, string shortcut, string id, Action perform)
    {
        var button = new Button { Content = Label(icon, title), Height = 32, AllowFocusOnInteraction = false };
        button.Click += (_, _) => perform();
        AutomationProperties.SetAutomationId(button, id);
        AutomationProperties.SetName(button, title);
        ToolTipService.SetToolTip(button, L.T("%@ (%@)", title, shortcut));
        return button;
    }

    private static ToggleButton Switch(string icon, string title, string id, Action<bool> perform)
    {
        var button = new ToggleButton { Content = Label(icon, title), Height = 32, AllowFocusOnInteraction = false };
        button.Click += (_, _) => perform(button.IsChecked == true);
        AutomationProperties.SetAutomationId(button, id);
        AutomationProperties.SetName(button, title);
        return button;
    }

    private static StackPanel Label(string icon, string title) => new() { Orientation = Orientation.Horizontal, Spacing = 8, Children = { new FontIcon { Glyph = icon, FontSize = 14 }, new TextBlock { Text = title } } };

    /// <summary>The arrow keys go from sentence to sentence, without playing them.</summary>
    private void OnListKeyDown(object sender, KeyRoutedEventArgs args)
    {
        if (args.KeyStatus.IsMenuKeyDown || args.Key is not (VirtualKey.Up or VirtualKey.Down)) return;
        var position = rows.FindIndex(row => row.HasFocus);
        if (position < 0) return;
        args.Handled = true;
        var next = position + (args.Key == VirtualKey.Up ? -1 : 1);
        if (next >= 0 && next < rows.Count) rows[next].TakeFocus(FocusState.Keyboard);
    }

    private void AddShortcuts()
    {
        const VirtualKeyModifiers control = VirtualKeyModifiers.Control, alt = VirtualKeyModifiers.Menu;
        void Add(VirtualKey key, VirtualKeyModifiers modifiers, Action perform) => Shortcuts.Add(this, key, modifiers, () => { if (!Dialogs.IsOpen(XamlRoot)) perform(); });
        Add(VirtualKey.Up, alt, () => run.Move(-1));
        Add(VirtualKey.Down, alt, () => run.Move(1));
        Add(VirtualKey.R, control, run.Repeat);
        Add(VirtualKey.P, control, run.Toggle);
        Add(VirtualKey.Left, alt, () => run.Audio.Skip(-5));
        Add(VirtualKey.Right, alt, () => run.Audio.Skip(5));
        Shortcuts.AddTextSizes(this, offset => { if (!Dialogs.IsOpen(XamlRoot)) settings.StepTextSize(offset); });
    }
}
