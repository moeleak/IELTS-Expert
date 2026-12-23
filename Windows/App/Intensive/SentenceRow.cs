using IELTSExpert.Core.Localization;
using IELTSExpert.Core.Model;
using IELTSExpert.Core.Practice;
using IELTSExpert.Shared;
using IELTSExpert.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace IELTSExpert.Intensive;

/// <summary>One sentence: when it begins, and its text. During a dictation the text is hidden, written or compared.</summary>
internal sealed partial class SentenceRow : UserControl
{
    private const double SmallestLine = 28;

    private enum Mode
    {
        Text,
        Hidden,
        Field,
        Result,
    }

    private readonly IntensiveRun run;
    private readonly Border frame = new();
    private readonly Button time;
    private readonly SentenceText text;
    private readonly Border place = new();
    private double size;
    private Mode? mode;

    public SentenceRow(IntensiveRun run, TranscriptSentence sentence)
    {
        this.run = run;
        Sentence = sentence;
        IsTabStop = false;
        var start = Clock.Text(sentence.Start / 1000.0);
        time = new Button { Content = start, FontSize = 12, Padding = new Thickness(6, 0, 6, 0), MinWidth = 48, HorizontalContentAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Style = Styles.Find("SentenceTimeStyle") };
        time.Click += (_, _) =>
        {
            // A click doesn't give the focus to something that the Tab key skips. The arrow keys go on from here.
            if (!HasFocus) TakeFocus(FocusState.Pointer);
            run.Play(sentence);
        };
        AutomationProperties.SetAutomationId(time, $"play-{sentence.Index}");
        AutomationProperties.SetName(time, start);
        AutomationProperties.SetHelpText(time, L.T("Play from this sentence"));
        ToolTipService.SetToolTip(time, L.T("Play from this sentence"));
        // Only the current sentence is on the way of the Tab key. The arrow keys go to the others.
        time.LostFocus += (_, _) => time.IsTabStop = IsCurrent;
        text = new SentenceText(sentence, word => run.Play(sentence, IsCurrent && word is { } index ? sentence.Words[index].Start : null));

        Grid.SetColumn(place, 1);
        frame.Child = new Grid { ColumnSpacing = 8, ColumnDefinitions = { new() { Width = GridLength.Auto }, new() }, Children = { time, place } };
        Content = frame;
    }

    public TranscriptSentence Sentence { get; }

    public bool HasFocus => time.FocusState != FocusState.Unfocused;

    private bool IsCurrent => run.Current == Sentence.Index;

    public void TakeFocus(FocusState reason)
    {
        time.IsTabStop = true;
        time.Focus(reason);
    }

    /// <summary>Marks the word that is spoken at a time in seconds.</summary>
    public void ShowWord(double? seconds) => text.Spoken = seconds is { } now ? SentenceTracker.WordAt(now, Sentence) : null;

    /// <summary>Shows the state of the exercise.</summary>
    /// <param name="textSize">The size of the text in the settings.</param>
    public void Show(double textSize)
    {
        var isCurrent = IsCurrent;
        frame.Style = Styles.Find(isCurrent ? "CurrentSentenceRowStyle" : "SentenceRowStyle");
        AutomationProperties.SetItemStatus(time, isCurrent ? L.T("Current sentence") : "");
        if (!HasFocus) time.IsTabStop = isCurrent;
        // Assistive apps can read the sentence from the button, but not during a dictation.
        AutomationProperties.SetFullDescription(time, run.IsDictating ? "" : Sentence.Text);

        var result = run.Results.GetValueOrDefault(Sentence.Index);
        var next = !run.IsDictating ? Mode.Text : result is not null ? Mode.Result : isCurrent ? Mode.Field : Mode.Hidden;
        if (next == mode && textSize == size) return;
        var isSameField = next == Mode.Field && mode == Mode.Field;
        // Something that was typed or read has to give the focus to something else.
        var hadFocus = place.XamlRoot is { } root && Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(root) is DependencyObject focused && IsInside(focused);
        (mode, size) = (next, textSize);
        var line = Math.Max(SmallestLine, Math.Ceiling(new TextLook(Theme: null, size).Line.Height));
        time.Height = line;
        text.TextSize = size;
        if (isSameField && place.Child is DictationField field)
        {
            // Another one would take the cursor, and forget what can be undone.
            field.TextSize = size;
            return;
        }
        FrameworkElement view = next switch
        {
            Mode.Text => text,
            Mode.Field => new DictationField(run.Inputs.TryGetValue(Sentence.Index, out var input) ? input : "", size, typed => run.Inputs[Sentence.Index] = typed, () => run.Check(Sentence)),
            Mode.Result => new DictationResult(result!, size, () => run.Retry(Sentence)),
            _ => Hidden(),
        };
        // The first line is level with the time.
        view.Margin = next == Mode.Field ? default : new Thickness(0, (line - new TextLook(Theme: null, size).Line.Height) / 2, 0, 2);
        place.Child = view;
        // The result is there to be compared with the sentence, so Enter plays it again.
        if (hadFocus && next == Mode.Result) TakeFocus(FocusState.Programmatic);
    }

    private TapText Hidden()
    {
        var dashes = new TextBlock { Text = "— — —", FontSize = size, Style = Styles.Find("TertiaryTextStyle") };
        AutomationProperties.SetAccessibilityView(dashes, AccessibilityView.Raw);
        return new TapText(dashes, () => run.Play(Sentence));
    }

    private bool IsInside(DependencyObject? element)
    {
        while (element is not null && element != place) element = VisualTreeHelper.GetParent(element);
        return element is not null;
    }

    /// <summary>A place that can be clicked over its whole width.</summary>
    private sealed partial class TapText : UserControl
    {
        public TapText(TextBlock text, Action tapped)
        {
            IsTabStop = false;
            Content = new Grid { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), Children = { text } };
            ProtectedCursor = Microsoft.UI.Input.InputSystemCursor.Create(Microsoft.UI.Input.InputSystemCursorShape.Hand);
            Tapped += (_, _) => tapped();
        }
    }
}
