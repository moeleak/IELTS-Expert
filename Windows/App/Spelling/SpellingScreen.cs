using System.ComponentModel;
using IELTSExpert.Core.Format;
using IELTSExpert.Core.Library;
using IELTSExpert.Core.Localization;
using IELTSExpert.Core.Model;
using IELTSExpert.Core.Practice;
using IELTSExpert.Core.Text;
using IELTSExpert.Questions;
using IELTSExpert.Shared;
using IELTSExpert.Text;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Windows.System;

namespace IELTSExpert.Spelling;

/// <summary>A spelling drill: listen to a sentence and write the missing word.</summary>
internal sealed partial class SpellingScreen : UserControl, IDisposable
{
    private const double TextSize = 20;

    private readonly SpellingRun run;
    private readonly Action close;
    private readonly ScreenHeader header;
    private readonly ProgressBar progress = new() { Margin = new Thickness(24, 12, 24, 0) };
    private readonly Grid place = new();
    private readonly CancellationTokenSource closing = new();
    /// <summary>The card of the current word. It stays while the result is shown.</summary>
    private Card? card;

    public SpellingScreen(SpellingRun run, LibraryModel library, Action close)
    {
        this.run = run;
        this.close = close;
        IsTabStop = false;
        header = new ScreenHeader(run.Title, close);
        progress.Maximum = Math.Max(1, run.Drill.Total);
        AutomationProperties.SetName(progress, L.T("Progress"));
        Grid.SetRow(progress, 1);
        Grid.SetRow(place, 2);
        Content = new Grid { RowDefinitions = { new() { Height = GridLength.Auto }, new() { Height = GridLength.Auto }, new() }, Children = { header, progress, place } };
        Update();
        run.PropertyChanged += OnRunChanged;
        Shortcuts.Add(this, VirtualKey.R, VirtualKeyModifiers.Control, () => Play(run.Drill.Current?.Item.SentenceAudio));
        Shortcuts.Add(this, VirtualKey.R, VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift, () => Play(run.Drill.Current?.Item.WordAudio));
        LoadAudioAsync(library);
    }

    public void Dispose()
    {
        closing.Cancel();
        run.PropertyChanged -= OnRunChanged;
        run.Dispose();
    }

    private async void LoadAudioAsync(LibraryModel library)
    {
        try { await library.PrepareAsync(run.AudioPaths, cancellation: closing.Token); }
        // Playing a sound tries again, and then tells what is wrong.
        catch (Exception error) when (error is PackException or OperationCanceledException) { }
    }

    private void OnRunChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(SpellingRun.Drill)) Update();
        else if (args.PropertyName == nameof(SpellingRun.AudioError)) card?.ShowError(run.AudioError);
    }

    private void Update()
    {
        var drill = run.Drill;
        header.Subtitle = $"{drill.FinishedCount} / {drill.Total}";
        progress.Value = drill.FinishedCount;
        if (drill.Current is not { } entry)
        {
            card = null;
            var back = Controls.Button(L.T("Back"), close, isProminent: true, id: "finish-spelling");
            back.Loaded += (_, _) => back.Focus(FocusState.Programmatic);
            Show(new MessageView("\uE73E", drill.Total == 0 ? L.T("No Words to Practise") : L.T("All Words Spelled Correctly"), drill.Total == 0 ? "" : L.T("%lld words, %lld right the first time.", drill.Total, drill.FirstTryCount), back));
            return;
        }
        if (drill.Feedback is not null)
        {
            card?.ShowFeedback();
            return;
        }
        // A new word, or the only one that is left once more.
        card = new Card(run, entry.Item, Play);
        Show(new ScrollViewer { Content = card, IsTabStop = false, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Play(entry.Item.SentenceAudio);
    }

    private void Show(FrameworkElement view)
    {
        place.Children.Clear();
        place.Children.Add(view);
    }

    private async void Play(string? path)
    {
        if (path is not null) await run.PlayAsync(path);
    }

    private sealed partial class Card : UserControl
    {
        private readonly SpellingRun run;
        private readonly SpellingItem item;
        private readonly AnswerBox field = new();
        private readonly Border line = new() { Height = 2, VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false };
        private readonly StackPanel feedback = new() { Spacing = 12, MinHeight = 140 };
        private readonly TextBlock failure = new() { Style = Styles.Find("WrongTextStyle"), FontSize = 12, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Center, Visibility = Visibility.Collapsed };

        public Card(SpellingRun run, SpellingItem item, Action<string?> play)
        {
            this.run = run;
            this.item = item;
            IsTabStop = false;
            var look = new TextLook(Theme: null, TextSize, IsCentered: true);
            field.Style = Styles.Find("SpellingFieldStyle");
            field.FontSize = TextSize;
            field.TextAlignment = TextAlignment.Center;
            field.TextChanged += (_, _) => run.Input = field.Answer;
            field.Submitted += Confirm;
            field.Loaded += (_, _) => field.Focus(FocusState.Programmatic);
            AutomationProperties.SetAutomationId(field, "spelling-field");
            AutomationProperties.SetName(field, L.T("Type the word"));
            var blank = new Grid { Width = 220, Children = { field, line } };
            look.PutInLine(blank, 40);

            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 12,
                HorizontalAlignment = HorizontalAlignment.Center,
                Children = { Sound("\uE995", L.T("Play Sentence"), "Ctrl+R", item.SentenceAudio, "play-sentence", play), Sound("\uE8D2", L.T("Play Word"), "Ctrl+Shift+R", item.WordAudio, "play-word", play) },
            };
            var sentence = new AnnotatedText(new TextContent([new Inline.Text(item.Prefix), new Inline.Blank(0), new Inline.Text(item.Suffix)]), look, blank: _ => blank) { Identifier = "spelling-sentence" };
            var column = new StackPanel { Spacing = 24, Padding = new Thickness(32), MaxWidth = 744, Children = { buttons, sentence } };
            if (item.Translation is { } translation) column.Children.Add(Text(translation, "SecondaryTextStyle"));
            column.Children.Add(feedback);
            column.Children.Add(failure);
            AutomationProperties.SetAutomationId(failure, "spelling-audio-failure");
            // The result changes below the field that keeps the focus.
            AutomationProperties.SetLiveSetting(feedback, AutomationLiveSetting.Polite);
            Content = column;
            ShowFeedback();
            ShowError(run.AudioError);
        }

        public void ShowFeedback()
        {
            var isCorrect = run.Drill.Feedback;
            line.Style = Styles.Find(isCorrect switch { null => "AccentLineStyle", true => "CorrectLineStyle", false => "WrongLineStyle" });
            feedback.Children.Clear();
            if (isCorrect is null)
            {
                feedback.Children.Add(new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Children = { Button(L.T("Show Answer"), run.Reveal, isProminent: false, "show-answer"), Button(L.T("Check"), Confirm, isProminent: true, "check-spelling") },
                });
                return;
            }
            var title = isCorrect == true ? Text($"✓  {L.T("Correct")}", "CorrectTextStyle") : Text(string.Join(" / ", item.Answers), "CorrectTextStyle");
            title.FontSize = isCorrect == true ? 18 : 22;
            title.FontWeight = FontWeights.SemiBold;
            title.IsTextSelectionEnabled = isCorrect == false;
            AutomationProperties.SetAutomationId(title, "spelling-result");
            if (isCorrect == true) AutomationProperties.SetName(title, L.T("Correct"));
            feedback.Children.Add(title);
            if (item.Meaning is { } meaning) feedback.Children.Add(Text(meaning, "SecondaryTextStyle"));
            if (isCorrect == false)
            {
                var again = Text(L.T("It will come up again later"), "SecondaryTextStyle");
                again.FontSize = 12;
                feedback.Children.Add(again);
            }
            var next = Button(L.T("Continue"), Confirm, isProminent: true, "continue-spelling");
            next.HorizontalAlignment = HorizontalAlignment.Center;
            feedback.Children.Add(next);
            FrameworkElementAutomationPeer.FromElement(feedback)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }

        public void ShowError(string? error)
        {
            failure.Text = error ?? "";
            failure.Visibility = Controls.Visible(error is not null);
        }

        private void Confirm()
        {
            // The field reports its text a moment after typing.
            run.Input = field.Answer;
            run.Confirm();
        }

        /// <summary>The cursor stays in the field, so that Enter goes on.</summary>
        private static Button Button(string title, Action clicked, bool isProminent, string id)
        {
            var button = Controls.Button(title, clicked, isProminent, id);
            button.AllowFocusOnInteraction = false;
            return button;
        }

        private static Button Sound(string glyph, string title, string shortcut, string? path, string id, Action<string?> play)
        {
            var button = Button(title, () => play(path), isProminent: false, id);
            button.Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { new FontIcon { Glyph = glyph, FontSize = 14 }, new TextBlock { Text = title } } };
            button.IsEnabled = path is not null;
            AutomationProperties.SetName(button, title);
            ToolTipService.SetToolTip(button, L.T("%@ (%@)", title, shortcut));
            return button;
        }

        private static TextBlock Text(string text, string style) => new() { Text = text, Style = Styles.Find(style), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
    }
}
