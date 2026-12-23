using IELTSExpert.Core.Settings;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace IELTSExpert.Shared;

internal static class Shortcuts
{
    /// <summary>These keys are at the same place on most keyboards and have no names.</summary>
    public const VirtualKey Comma = (VirtualKey)188, Plus = (VirtualKey)187, Minus = (VirtualKey)189, LeftBracket = (VirtualKey)219, RightBracket = (VirtualKey)221;

    /// <summary>Works in the whole window while the view is in it.</summary>
    /// <param name="perform">Returns false when the shortcut has no meaning now.</param>
    public static void Add(UIElement view, VirtualKey key, VirtualKeyModifiers modifiers, Func<bool> perform)
    {
        var shortcut = new KeyboardAccelerator { Key = key, Modifiers = modifiers };
        shortcut.Invoked += (_, args) => args.Handled = perform();
        view.KeyboardAccelerators.Add(shortcut);
    }

    public static void Add(UIElement view, VirtualKey key, VirtualKeyModifiers modifiers, Action perform) => Add(view, key, modifiers, () =>
    {
        perform();
        return true;
    });

    /// <summary>Ctrl with plus, minus and 0 change the size of the text.</summary>
    /// <param name="step">1 for bigger, -1 for smaller and 0 for the standard size.</param>
    public static void AddTextSizes(UIElement view, Action<int> step)
    {
        foreach (var (key, offset) in new[] { (Plus, 1), (VirtualKey.Add, 1), (Minus, -1), (VirtualKey.Subtract, -1), (VirtualKey.Number0, 0), (VirtualKey.NumberPad0, 0) })
        {
            Add(view, key, VirtualKeyModifiers.Control, () => step(offset));
        }
        // On an American keyboard, plus is above the equals sign.
        Add(view, Plus, VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift, () => step(1));
    }

    /// <summary>The size of the text in the native screens.</summary>
    public static void StepTextSize(this AppSettings settings, int offset) => settings.TextSize = offset == 0 ? AppSettings.StandardTextSize : settings.TextSize + offset;
}
