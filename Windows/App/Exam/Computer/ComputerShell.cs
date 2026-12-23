using IELTSExpert.Core.Practice;
using IELTSExpert.Core.Settings;
using IELTSExpert.Shared;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace IELTSExpert.Exam.Computer;

/// <summary>The frame of the exam style: header, bottom navigation, arrows, submission page, options and notes panel.</summary>
/// <remarks>Its text is English in every language, like the exam. Another contrast or text size builds everything again.</remarks>
internal abstract partial class ComputerShell : UserControl, IDisposable
{
    private const double HeaderHeight = 56, FooterHeight = 54;
    /// <summary>A narrower header with playback controls has no room for the name of the app.</summary>
    private const double WideHeader = 1080;

    private readonly AppSettings settings;
    private readonly Grid root = new();
    private readonly Grid layers = new();
    /// <summary>Everything below the options. It keeps its state while it is hidden.</summary>
    private Grid page = new();
    private readonly ContentControl host = new() { IsTabStop = false, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
    private Border body = new();
    private Border submission = new();
    private Border footer = new();
    private Button previous = new(), next = new();
    private Border submit = new();
    private FontIcon check = new();
    private Button notesButton = new(), optionsButton = new();
    private NotesPanel? notesPanel;
    private OptionsPage? options;
    private Action? restoreFocus;
    private bool isShowingMessages;
    private bool isDisposed;

    protected ComputerShell(AppSettings settings, ExamNotes notes)
    {
        this.settings = settings;
        Notes = notes;
        IsTabStop = false;
        Theme = new ExamTheme(settings.ExamContrast, settings.ExamTextSize);
        host.Content = root;
        Content = new Grid { Children = { host, layers } };
        settings.PropertyChanged += OnSettingsChanged;
        notes.PropertyChanged += OnNotesChanged;
    }

    protected ExamTheme Theme { get; private set; }
    protected ExamNotes Notes { get; }

    /// <summary>The submission page is showing.</summary>
    protected bool IsSubmitting { get; private set; }

    // MARK: What an exercise provides

    /// <summary>Below the test taker ID.</summary>
    protected abstract FrameworkElement CreateStatus();
    protected virtual FrameworkElement? CreateAccessory() => null;
    protected abstract FrameworkElement CreateBody();
    protected abstract FrameworkElement CreateNavigation();

    /// <summary>The progress shown on the submission page.</summary>
    protected abstract string Summary { get; }
    protected abstract bool CanStep(int offset);
    protected abstract void Step(int offset);
    protected abstract void Submit();

    /// <summary>Saves and closes the exercise.</summary>
    protected abstract void Leave();

    /// <summary>Remembers the field with the cursor. The result puts the cursor back, also into a new field for the same question.</summary>
    protected virtual Action? RememberFocus() => null;

    /// <summary>Called before everything is built again, to remember what the user sees.</summary>
    protected virtual void Prepare() { }

    // MARK: State

    /// <summary>Whether the keyboard shortcuts of the exercise may act now.</summary>
    public bool IsCovered => options is not null || !host.IsEnabled;

    public virtual void Dispose()
    {
        isDisposed = true;
        settings.PropertyChanged -= OnSettingsChanged;
        Notes.PropertyChanged -= OnNotesChanged;
        notesPanel?.Dispose();
        Notes.Dispose();
    }

    protected void ShowSubmissionPage(bool isShown)
    {
        if (IsSubmitting == isShown) return;
        IsSubmitting = isShown;
        UpdateSubmission();
        footer.Child = CreateNavigation();
    }

    /// <summary>Shows a notice over everything, such as the one before a listening test. Null removes it.</summary>
    protected void Cover(FrameworkElement? notice)
    {
        // The questions stay visible, but neither the pointer nor the keyboard reaches them.
        host.IsEnabled = notice is null;
        layers.Children.Clear();
        if (notice is not null) layers.Children.Add(notice);
        else ShowLayers();
    }

    protected void ShowBody()
    {
        body.Child = CreateBody();
        UpdateArrows();
    }

    protected void ShowNavigation() => footer.Child = CreateNavigation();

    protected void UpdateArrows()
    {
        Show(previous, IsSubmitting || CanStep(-1), color => color.PreviousButton);
        Show(next, !IsSubmitting && CanStep(1), color => color.Button);
    }

    /// <summary>Creates all controls, at the start and in new colours.</summary>
    protected void Build()
    {
        Theme = new ExamTheme(settings.ExamContrast, settings.ExamTextSize);
        RequestedTheme = Theme.ElementTheme;
        root.Background = Theme[color => color.Background];
        notesPanel?.Dispose();
        notesPanel = null;
        body = new Border();
        submission = new Border();
        footer = new Border();
        previous = Arrow("\uE72B", "Previous", "previous", () => { if (IsSubmitting) ShowSubmissionPage(false); else Step(-1); });
        next = Arrow("\uE72A", "Next", "next", () => Step(1));
        var arrows = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, Margin = new Thickness(0, 0, 32, 34), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Children = { previous, next } };
        var middle = new Grid { Children = { body, submission, arrows } };
        var bottom = Footer();
        Grid.SetRow(middle, 1);
        Grid.SetRow(bottom, 2);
        var main = new Grid { RowDefinitions = { new() { Height = new GridLength(HeaderHeight) }, new(), new() { Height = new GridLength(FooterHeight) } }, Children = { Header(), middle, bottom } };
        page = new Grid { ColumnDefinitions = { new(), new() { Width = GridLength.Auto } }, Children = { main } };
        root.Children.Clear();
        root.Children.Add(page);
        UpdateSubmission();
        ShowBody();
        footer.Child = CreateNavigation();
        ShowNotes();
        if (host.IsEnabled) ShowLayers();
    }

    private void OnSettingsChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (args.PropertyName is not (nameof(AppSettings.ExamContrast) or nameof(AppSettings.ExamTextSize)) || isDisposed) return;
        Prepare();
        var restore = options is null ? RememberCursor() : null;
        Build();
        restore?.Invoke();
    }

    private void OnNotesChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(ExamNotes.IsPresented)) ShowNotes();
    }

    private void ShowNotes()
    {
        AutomationProperties.SetName(notesButton, Notes.IsPresented ? "Hide notes" : "Show notes");
        ToolTipService.SetToolTip(notesButton, Notes.IsPresented ? "Hide notes" : "Show notes");
        if (Notes.IsPresented == notesPanel is not null) return;
        if (notesPanel is not null)
        {
            page.Children.Remove(notesPanel);
            notesPanel.Dispose();
            notesPanel = null;
            return;
        }
        notesPanel = new NotesPanel(Theme, Notes);
        Grid.SetColumn(notesPanel, 1);
        page.Children.Add(notesPanel);
    }

    private void UpdateSubmission()
    {
        body.Visibility = Controls.Visible(!IsSubmitting);
        submission.Child = IsSubmitting ? SubmissionPage() : null;
        submit.Background = Theme[color => IsSubmitting ? color.Button : color.Submit];
        check.Foreground = Theme[color => IsSubmitting ? color.ButtonText : color.Control];
        notesButton.Visibility = Controls.Visible(!IsSubmitting);
        UpdateArrows();
    }

    // MARK: Layers

    private void ShowOptions(OptionsPage? shown)
    {
        var wasOpen = options is not null;
        options = shown;
        if (shown is not null && !wasOpen) restoreFocus = RememberCursor();
        ShowLayers();
        if (shown is not null || !wasOpen) return;
        var restore = restoreFocus;
        restoreFocus = null;
        if (restore is not null) restore();
        // Otherwise the keyboard goes on where the options were opened.
        else if (!IsSubmitting) optionsButton.WhenReady(() => optionsButton.Focus(FocusState.Programmatic));
    }

    /// <summary>The cursor can be in an answer or in a note.</summary>
    private Action? RememberCursor() => notesPanel?.RememberFocus() is { } restore ? () => { if (notesPanel is not null) restore(notesPanel); } : RememberFocus();

    private void ShowLayers()
    {
        layers.Children.Clear();
        page.Visibility = Controls.Visible(options is null);
        if (options is { } shown)
        {
            layers.Children.Add(new ExamOptions(Theme, settings, shown, new ExamOptions.Actions(
                next => ShowOptions(next),
                () => ShowOptions(null),
                () =>
                {
                    restoreFocus = null;
                    ShowSubmissionPage(true);
                    ShowOptions(null);
                },
                Leave)));
        }
        else if (isShowingMessages)
        {
            layers.Children.Add(Messages());
        }
    }

    /// <summary>Below the bell. A click anywhere closes it.</summary>
    private Grid Messages()
    {
        var box = new Border
        {
            Child = Theme.FixedLabel("You have no messages.", 14),
            Padding = new Thickness(16),
            Margin = new Thickness(0, 60, 16 + (Notes.IsPresented ? NotesPanel.PanelWidth : 0), 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Background = Theme[color => color.Background],
            BorderBrush = Theme[color => color.PopoverFrame],
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
        };
        var layer = new Grid { Background = ExamTheme.Transparent, Children = { box } };
        layer.PointerPressed += (_, _) => ToggleMessages();
        return layer;
    }

    private void ToggleMessages()
    {
        isShowingMessages = !isShowingMessages;
        ShowLayers();
    }

    // MARK: Header

    private Grid Header()
    {
        var brand = new TextBlock { Text = "IELTS Expert", FontSize = 21, FontWeight = FontWeights.ExtraBold, Foreground = Theme[color => color.Brand], VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 30, 0) };
        var candidate = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0), Children = { Theme.FixedLabel("Test taker ID", 16, isBold: true), CreateStatus() } };
        var wifi = Theme.Icon("\uE701", 18);
        wifi.Width = 54;
        AutomationProperties.SetName(wifi, "Connected");
        notesButton = HeaderButton("\uE70B", "Show notes", () => Notes.IsPresented = !Notes.IsPresented, "exam-notes");
        optionsButton = HeaderButton("\uE700", "Options", () => ShowOptions(OptionsPage.Options), "exam-options");
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children = { wifi, HeaderButton("\uEA8F", "Messages", ToggleMessages, "exam-messages"), optionsButton, notesButton },
        };
        var header = new Grid
        {
            Padding = new Thickness(16, 0, 10, 0),
            BorderBrush = Theme[color => color.Hairline],
            BorderThickness = new Thickness(0, 0, 0, 1),
            ColumnDefinitions = { new() { Width = GridLength.Auto }, new() { Width = GridLength.Auto }, new(), new() { Width = GridLength.Auto } },
            Children = { brand, candidate, buttons },
        };
        Grid.SetColumn(candidate, 1);
        Grid.SetColumn(buttons, 3);
        if (CreateAccessory() is { } accessory)
        {
            // It takes all of the space up to its largest width, at the right.
            header.ColumnDefinitions.Insert(3, new ColumnDefinition { Width = new GridLength(1000, GridUnitType.Star), MaxWidth = accessory.MaxWidth });
            Grid.SetColumn(accessory, 3);
            Grid.SetColumn(buttons, 4);
            header.Children.Add(accessory);
            header.SizeChanged += (_, args) => brand.Visibility = Controls.Visible(args.NewSize.Width >= WideHeader);
        }
        return header;
    }

    private Button HeaderButton(string glyph, string title, Action clicked, string id)
    {
        var area = new Grid { Width = 54, Children = { Theme.Icon(glyph, 20) } };
        Theme.Hover(area, color => color.Submit, brush => area.Background = brush);
        var button = ExamTheme.Button(area, title, clicked, id);
        button.VerticalAlignment = VerticalAlignment.Stretch;
        ToolTipService.SetToolTip(button, title);
        return button;
    }

    // MARK: Footer

    private Grid Footer()
    {
        check = Theme.Icon("\uE73E", 18);
        submit = new Border { Child = check, Width = 77 };
        var button = ExamTheme.Button(submit, "Review your answers", () => ShowSubmissionPage(!IsSubmitting), "submit");
        button.VerticalAlignment = VerticalAlignment.Stretch;
        ToolTipService.SetToolTip(button, "Review your answers");
        Grid.SetColumn(button, 1);
        return new Grid { ColumnDefinitions = { new(), new() { Width = GridLength.Auto } }, Children = { footer, button } };
    }

    private Button Arrow(string glyph, string title, string id, Action clicked)
    {
        var button = ExamTheme.Button(new Border { Child = Theme.Icon(glyph, 24, color => color.ButtonText), CornerRadius = new CornerRadius(3) }, title, clicked, id);
        (button.Width, button.Height) = (56, 56);
        ToolTipService.SetToolTip(button, title);
        return button;
    }

    private void Show(Button arrow, bool isEnabled, Func<ExamTheme.Palette, uint> color)
    {
        arrow.IsEnabled = isEnabled;
        ((Border)arrow.Content).Background = Theme[isEnabled ? color : palette => palette.DisabledButton];
    }

    private Grid SubmissionPage()
    {
        var progress = Theme.Label(Summary, color: color => color.Faint);
        AutomationProperties.SetAutomationId(progress, "submission-summary");
        var texts = new StackPanel { Spacing = 8, VerticalAlignment = VerticalAlignment.Center, Children = { Theme.Label("Click next to continue"), progress } };
        var label = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Padding = new Thickness(26, 0, 26, 0), Height = 42, CornerRadius = new CornerRadius(3), Background = Theme[color => color.Button], Children = { Theme.Icon("\uE724", 16, color => color.ButtonText), Theme.Label("Next", color: color => color.ButtonText) } };
        var confirm = ExamTheme.Button(label, "Next", Submit, "confirm-submit");
        // Return submits, too.
        confirm.FocusWhenLoaded();
        Grid.SetColumn(confirm, 1);
        var row = new Grid { ColumnSpacing = 24, MaxWidth = 800, ColumnDefinitions = { new(), new() { Width = GridLength.Auto } }, Children = { texts, confirm } };
        return new Grid
        {
            Padding = new Thickness(32, 40, 32, 40),
            VerticalAlignment = VerticalAlignment.Top,
            BorderBrush = Theme[color => color.Hairline],
            BorderThickness = new Thickness(0, 0, 0, 1),
            Children = { row },
        };
    }
}
