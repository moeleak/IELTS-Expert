using Microsoft.UI.Input;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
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

    /// <summary>Return was pressed, but not to choose a candidate of an input method.</summary>
    public event Action? Submitted;

    /// <summary>The text with the line breaks that are stored. Windows uses others in its fields.</summary>
    public string Answer
    {
        get => Text.ReplaceLineEndings("\n");
        set { if (Answer != value) Text = value; }
    }

    public bool HasCursor => FocusState != Microsoft.UI.Xaml.FocusState.Unfocused;

    protected override void OnKeyDown(KeyRoutedEventArgs args)
    {
        // With Ctrl, it is a shortcut of the screen.
        var isShortcut = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(CoreVirtualKeyStates.Down);
        if (args.Key == VirtualKey.Enter && !AcceptsReturn && !isShortcut)
        {
            args.Handled = true;
            if (!isComposing) Submitted?.Invoke();
            return;
        }
        base.OnKeyDown(args);
    }
}
