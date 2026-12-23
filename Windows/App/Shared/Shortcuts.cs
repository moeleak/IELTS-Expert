using IELTSExpert.Core.Settings;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Windows.Foundation;
using Windows.System;
using Windows.UI.Core;

namespace IELTSExpert.Shared;

internal static class Shortcuts
{
    /// <summary>These keys are at the same place on most keyboards and have no names.</summary>
    public const VirtualKey Comma = (VirtualKey)188, Plus = (VirtualKey)187, Minus = (VirtualKey)189, LeftBracket = (VirtualKey)219, RightBracket = (VirtualKey)221;

    /// <summary>Works in the whole window while the view is in it.</summary>
    /// <param name="perform">Returns false when the shortcut has no meaning now.</param>
    public static void Add(FrameworkElement view, VirtualKey key, VirtualKeyModifiers modifiers, Func<bool> perform)
    {
        // The brackets have no accelerators. The arrow keys have, but sliders, lists and fields use them first, also with Alt.
        if (key is LeftBracket or RightBracket or VirtualKey.Up or VirtualKey.Down or VirtualKey.Left or VirtualKey.Right)
        {
            AddKey(view, args => args.Key == key && Modifiers == modifiers && perform());
            return;
        }
        var shortcut = new KeyboardAccelerator { Key = key, Modifiers = modifiers };
        shortcut.Invoked += (_, args) => args.Handled = perform();
        view.KeyboardAccelerators.Add(shortcut);
    }

    /// <summary>Adds the space bar.</summary>
    /// <param name="isMeant">Whether the key is for the view and not for the control with the focus. The second value says whether that control needs the key itself: to write, to choose from a menu, or as a click after someone went to it with the keyboard.</param>
    public static void AddSpace(FrameworkElement view, Func<object?, bool, bool> isMeant, Action perform)
    {
        // FocusState doesn't tell this. WinUI also counts a control as reached with the keyboard when it gets the focus by itself after any key was pressed, for example because the last one disappeared.
        var isChosen = false;
        void OnFocus(UIElement sender, GettingFocusEventArgs args) => isChosen = new[] { VirtualKey.Tab, VirtualKey.Up, VirtualKey.Down, VirtualKey.Left, VirtualKey.Right, VirtualKey.Home, VirtualKey.End }.Any(IsDown);
        AddKey(view, args =>
        {
            if (args.Key != VirtualKey.Space || Modifiers != VirtualKeyModifiers.None) return false;
            var focused = FocusManager.GetFocusedElement(view.XamlRoot);
            var isNeeded = focused is TextBox or MenuFlyoutItemBase or ComboBoxItem || (isChosen && focused is Control { FocusState: FocusState.Keyboard } and (ButtonBase or ComboBox));
            if (!isMeant(focused, isNeeded)) return false;
            // Holding the key down counts once.
            if (!args.KeyStatus.WasKeyDown) perform();
            return true;
        }, OnFocus);
    }

    /// <summary>Looks at the keys before they reach a control.</summary>
    /// <param name="onFocus">Called before any control of the window gets the focus.</param>
    private static void AddKey(FrameworkElement view, Func<KeyRoutedEventArgs, bool> perform, TypedEventHandler<UIElement, GettingFocusEventArgs>? onFocus = null)
    {
        var handler = new KeyEventHandler((_, args) =>
        {
            if (perform(args)) args.Handled = true;
        });
        UIElement? window = null;
        view.Loaded += (_, _) =>
        {
            if (window is not null) return;
            window = view.XamlRoot.Content;
            window.AddHandler(UIElement.PreviewKeyDownEvent, handler, false);
            if (onFocus is not null) window.GettingFocus += onFocus;
        };
        view.Unloaded += (_, _) =>
        {
            // Moving a view reports this after it is loaded again.
            if (view.IsLoaded) return;
            if (window is null) return;
            window.RemoveHandler(UIElement.PreviewKeyDownEvent, handler);
            if (onFocus is not null) window.GettingFocus -= onFocus;
            window = null;
        };
    }

    /// <summary>The modifiers that are down. AltGr counts as Ctrl and Alt.</summary>
    private static VirtualKeyModifiers Modifiers
    {
        get
        {
            var modifiers = VirtualKeyModifiers.None;
            foreach (var (key, modifier) in new[] { (VirtualKey.Control, VirtualKeyModifiers.Control), (VirtualKey.Menu, VirtualKeyModifiers.Menu), (VirtualKey.Shift, VirtualKeyModifiers.Shift) })
            {
                if (IsDown(key)) modifiers |= modifier;
            }
            return modifiers;
        }
    }

    private static bool IsDown(VirtualKey key) => InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(CoreVirtualKeyStates.Down);

    public static void Add(FrameworkElement view, VirtualKey key, VirtualKeyModifiers modifiers, Action perform) => Add(view, key, modifiers, () =>
    {
        perform();
        return true;
    });

    /// <summary>Ctrl with plus, minus and 0 change the size of the text.</summary>
    /// <param name="step">1 for bigger, -1 for smaller and 0 for the standard size.</param>
    public static void AddTextSizes(FrameworkElement view, Action<int> step)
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
