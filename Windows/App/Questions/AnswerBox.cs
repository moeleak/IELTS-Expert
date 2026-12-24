using IELTSExpert.Shared;
using IELTSExpert.Text;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.Foundation;
using Windows.System;
using Windows.UI.Core;

namespace IELTSExpert.Questions;

/// <summary>A text field for answers. Windows neither corrects nor suggests anything in it.</summary>
public sealed partial class AnswerBox : TextBox, IGrowingField
{
    /// <summary>The padding, the border, the button that deletes the text, and the cursor.</summary>
    private const double Frame = 60;

    private bool isComposing;

    public AnswerBox()
    {
        IsSpellCheckEnabled = false;
        IsTextPredictionEnabled = false;
        TextCompositionStarted += (_, _) => isComposing = true;
        TextCompositionEnded += (_, _) => isComposing = false;
        TextChanged += (_, _) => NeededWidthChanged?.Invoke();
    }

    /// <summary>A field for a text with several lines. It has to accept them first: a field for one line drops everything after the first one, and what is typed then replaces the whole text.</summary>
    public AnswerBox(string lines) : this()
    {
        AcceptsReturn = true;
        TextWrapping = TextWrapping.Wrap;
        Answer = lines;
    }

    public event Action? NeededWidthChanged;

    /// <summary>Return was pressed, but not to choose a candidate of an input method. A field with several lines needs Ctrl, too.</summary>
    public event Action? Submitted;

    /// <summary>The text with the line breaks that are stored. Windows uses others in its fields.</summary>
    public string Answer
    {
        get => Text.ReplaceLineEndings("\n");
        set { if (Answer != value) Text = value; }
    }

    private static bool IsControlDown => InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(CoreVirtualKeyStates.Down);

    public bool HasCursor => FocusState != FocusState.Unfocused;

    /// <summary>The width of a blank between the words. It becomes smaller when a table cell has less room, instead of being cut off.</summary>
    public double IdealWidth { get; init; } = double.NaN;

    /// <summary>The width that a long answer needs. Otherwise it would be cut off.</summary>
    public double NeededWidth => Math.Max(double.IsNaN(IdealWidth) ? 0 : IdealWidth, TextWidth + Frame);

    /// <summary>Of the text alone.</summary>
    public double TextWidth
    {
        get
        {
            var text = new TextBlock { Text = Text, FontFamily = FontFamily, FontSize = FontSize };
            text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return Math.Ceiling(text.DesiredSize.Width);
        }
    }

    /// <summary>Puts the cursor behind the text.</summary>
    public void TakeCursor() => this.WhenReady(() =>
    {
        Focus(FocusState.Programmatic);
        SelectionStart = Text.Length;
    });

    /// <summary>Remembers the cursor. The result puts it into this field again, or into the one that has replaced it.</summary>
    public Action<AnswerBox> RememberCursor()
    {
        var (start, length) = (SelectionStart, SelectionLength);
        return field => field.WhenReady(() =>
        {
            field.Focus(FocusState.Programmatic);
            field.Select(start, length);
        });
    }

    /// <summary>WinUI shows the cursor for text also above the scroll bar.</summary>
    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        if (GetTemplateChild("ContentElement") is ScrollViewer view) view.Loaded += (_, _) =>
        {
            foreach (var bar in view.ScrollBars()) bar.ShowCursor(Cursors.Arrow);
        };
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (double.IsNaN(IdealWidth)) return base.MeasureOverride(availableSize);
        var width = Math.Min(NeededWidth, availableSize.Width);
        return new Size(width, base.MeasureOverride(new Size(width, availableSize.Height)).Height);
    }

    protected override void OnPreviewKeyDown(KeyRoutedEventArgs args)
    {
        base.OnPreviewKeyDown(args);
        // Before the field makes a new line of it.
        if (args.Key != VirtualKey.Enter || !AcceptsReturn || !IsControlDown) return;
        args.Handled = true;
        if (!isComposing) Submitted?.Invoke();
    }

    protected override void OnKeyDown(KeyRoutedEventArgs args)
    {
        // With Ctrl, it is a shortcut of the screen.
        if (args.Key == VirtualKey.Enter && !AcceptsReturn && !IsControlDown)
        {
            args.Handled = true;
            if (!isComposing) Submitted?.Invoke();
            return;
        }
        base.OnKeyDown(args);
    }
}
