using IELTSExpert.Shared;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.Foundation;
using Windows.System;
using Windows.UI.Core;

namespace IELTSExpert.Questions;

/// <summary>A text field for answers. Windows neither corrects nor suggests anything in it.</summary>
public sealed partial class AnswerBox : TextBox
{
    private bool isComposing;

    public AnswerBox()
    {
        IsSpellCheckEnabled = false;
        IsTextPredictionEnabled = false;
        TextCompositionStarted += (_, _) => isComposing = true;
        TextCompositionEnded += (_, _) => isComposing = false;
    }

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
        var width = Math.Min(IdealWidth, availableSize.Width);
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
